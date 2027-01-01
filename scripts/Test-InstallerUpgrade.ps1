<#
.SYNOPSIS
    Verifies that installing a newer CyberPDF over an older installation leaves
    no obsolete files behind, especially the version-stamped .NET runtime files
    that change name between servicing bands.

.DESCRIPTION
    Runs two silent installs into a temporary directory:

    1. A previous version (either supplied with -PreviousInstallerPath or
       compiled into a temp folder from the current publish output with an
       older /DAppVersion), then injects an obsolete
       mscordaccore_amd64_amd64_*.dll left by an older runtime.
    2. The installer under test, over the previous installation.

    The upgraded install must match the published file set exactly (ignoring
    the Inno Setup uninstaller files), the obsolete runtime file must be gone,
    the uninstall entry must report the new version, and the installed
    executable must run --diag. The temporary install is then uninstalled.

    The installer writes per-user registry entries and shortcuts, so the script
    snapshots and restores the affected HKCU keys and shortcut files in a
    finally block. It refuses to run while CyberPDF is open.

.PARAMETER InstallerPath
    Installer under test. Defaults to CyberPDF-Setup-<Version>.exe in the
    repository root, using Directory.Build.props.

.PARAMETER PublishDirectory
    Published folder the installer was built from. Defaults to publish-win64.

.PARAMETER PreviousInstallerPath
    Optional older installer to upgrade from. When omitted, a previous-version
    installer is compiled into a temp directory from CyberPDF.iss using the
    current publish folder and /DAppVersion=0.0.0.

.PARAMETER IssCompiler
    Path to ISCC.exe used to compile the simulated previous installer.

.EXAMPLE
    pwsh ./scripts/Test-InstallerUpgrade.ps1
    pwsh ./scripts/Test-InstallerUpgrade.ps1 -PreviousInstallerPath ./CyberPDF-Setup-0.4.0.exe
#>
[CmdletBinding()]
param(
    [string]$InstallerPath = '',
    [string]$PublishDirectory = '',
    [string]$PreviousInstallerPath = '',
    [string]$IssCompiler = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$propsPath = Join-Path $repoRoot 'Directory.Build.props'
$issPath = Join-Path $repoRoot 'CyberPDF.iss'
[xml]$props = Get-Content -LiteralPath $propsPath
$currentVersion = [string]$props.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($currentVersion)) {
    throw "Directory.Build.props has no Version."
}

if ([string]::IsNullOrWhiteSpace($InstallerPath)) {
    $InstallerPath = Join-Path $repoRoot "CyberPDF-Setup-$currentVersion.exe"
}
$InstallerPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallerPath)
if ([string]::IsNullOrWhiteSpace($PublishDirectory)) {
    $PublishDirectory = Join-Path $repoRoot 'publish-win64'
}
$PublishDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PublishDirectory)
if (-not (Test-Path -LiteralPath $InstallerPath)) {
    throw "Installer not found: $InstallerPath. Compile it before running the upgrade check."
}
if (-not (Test-Path -LiteralPath $PublishDirectory)) {
    throw "Publish folder not found: $PublishDirectory. Run scripts/Publish-CyberPDF.ps1 first."
}

if ($PreviousInstallerPath -ne '') {
    $PreviousInstallerPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PreviousInstallerPath)
    if (-not (Test-Path -LiteralPath $PreviousInstallerPath)) {
        throw "Previous installer not found: $PreviousInstallerPath"
    }
}

$running = @(Get-Process -Name CyberPDF -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    throw "CyberPDF is running. Close it before running the installer upgrade check."
}

$issText = Get-Content -LiteralPath $issPath -Raw
$appIdMatch = [regex]::Match($issText, '#define\s+AppId\s+"\{\{([^}]+)\}"')
if (-not $appIdMatch.Success) {
    throw "Could not read AppId from CyberPDF.iss."
}
$appId = '{' + $appIdMatch.Groups[1].Value + '}'

$machineInno = Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Inno Setup 6\ISCC.exe'
if ([string]::IsNullOrWhiteSpace($IssCompiler)) {
    $IssCompiler = $machineInno
}
if ($PreviousInstallerPath -eq '' -and -not (Test-Path -LiteralPath $IssCompiler)) {
    throw "ISCC.exe not found at $IssCompiler. Install Inno Setup 6, pass -IssCompiler, or pass -PreviousInstallerPath."
}

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ("cyberpdf-installer-upgrade-" + [Guid]::NewGuid().ToString('N'))
$installDir = Join-Path $tempRoot 'install'
$backupDir = Join-Path $tempRoot 'host-backup'
$profileDir = Join-Path $tempRoot 'profile'
$oldOutputDir = Join-Path $tempRoot 'previous-build'
$uninstallKeySuffix = "${appId}_is1"

New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
New-Item -ItemType Directory -Path $backupDir -Force | Out-Null

$registryKeys = @(
    'Software\Classes\CyberPDF.Document',
    'Software\Classes\Applications\CyberPDF.exe',
    'Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open',
    'Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge',
    'Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.Merge',
    'Software\Classes\.pdf',
    'Software\CyberGems\CyberPDF',
    "Software\Microsoft\Windows\CurrentVersion\Uninstall\$uninstallKeySuffix"
)

function Backup-RegistryKey {
    param([string]$RelativeKey, [int]$Index)
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($RelativeKey)
    $existed = $null -ne $key
    if ($null -ne $key) {
        $key.Dispose()
    }
    $file = Join-Path $backupDir ("key-{0:D2}.reg" -f $Index)
    if ($existed) {
        & reg.exe export "HKCU\$RelativeKey" $file /y *> $null
        if ($LASTEXITCODE -ne 0) {
            throw "Could not back up registry key HKCU\$RelativeKey (reg exit code $LASTEXITCODE)."
        }
    }
    return [pscustomobject]@{ Key = $RelativeKey; Existed = $existed; File = $file }
}

function Restore-RegistryKey {
    param([pscustomobject]$Snapshot)
    $providerPath = "Registry::HKEY_CURRENT_USER\$($Snapshot.Key)"
    if (Test-Path -LiteralPath $providerPath) {
        Remove-Item -LiteralPath $providerPath -Recurse -Force
    }
    if ($Snapshot.Existed) {
        & reg.exe import $Snapshot.File *> $null
        if ($LASTEXITCODE -ne 0) {
            throw "Could not restore registry key HKCU\$($Snapshot.Key) (reg exit code $LASTEXITCODE)."
        }
    }
}

function Backup-RegistryValue {
    param([string]$RelativeKey, [string]$ValueName)
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($RelativeKey)
    if ($null -eq $key) {
        return [pscustomobject]@{ Key = $RelativeKey; Name = $ValueName; Existed = $false; Value = $null; Kind = 'None' }
    }
    try {
        $names = @($key.GetValueNames())
        if ($names -notcontains $ValueName) {
            return [pscustomobject]@{ Key = $RelativeKey; Name = $ValueName; Existed = $false; Value = $null; Kind = 'None' }
        }
        $kind = $key.GetValueKind($ValueName)
        $value = $key.GetValue($ValueName, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        return [pscustomobject]@{ Key = $RelativeKey; Name = $ValueName; Existed = $true; Value = $value; Kind = $kind }
    }
    finally {
        $key.Dispose()
    }
}

function Restore-RegistryValue {
    param([pscustomobject]$Snapshot)
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($Snapshot.Key, $true)
    if ($null -eq $key) {
        if (-not $Snapshot.Existed) {
            return
        }
        $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Snapshot.Key)
    }
    try {
        if ($Snapshot.Existed) {
            switch ([string]$Snapshot.Kind) {
                'String' { $key.SetValue($Snapshot.Name, [string]$Snapshot.Value, [Microsoft.Win32.RegistryValueKind]::String) }
                'ExpandString' { $key.SetValue($Snapshot.Name, [string]$Snapshot.Value, [Microsoft.Win32.RegistryValueKind]::ExpandString) }
                default { throw "Unsupported registry value kind for $($Snapshot.Key)\$($Snapshot.Name): $($Snapshot.Kind)" }
            }
        }
        else {
            $key.DeleteValue($Snapshot.Name, $false)
        }
    }
    finally {
        $key.Dispose()
    }
}

function Backup-File {
    param([string]$Path)
    $existed = Test-Path -LiteralPath $Path
    $bytes = $null
    if ($existed) {
        $bytes = [IO.File]::ReadAllBytes($Path)
    }
    return [pscustomobject]@{ Path = $Path; Existed = $existed; Bytes = $bytes }
}

function Restore-File {
    param([pscustomobject]$Snapshot)
    if (Test-Path -LiteralPath $Snapshot.Path) {
        Remove-Item -LiteralPath $Snapshot.Path -Force
    }
    if ($Snapshot.Existed) {
        $parent = Split-Path -Parent $Snapshot.Path
        if (-not (Test-Path -LiteralPath $parent)) {
            New-Item -ItemType Directory -Path $parent -Force | Out-Null
        }
        [IO.File]::WriteAllBytes($Snapshot.Path, $Snapshot.Bytes)
    }
}

function Invoke-Setup {
    param([string]$Path, [string]$TargetDirectory, [string]$Label)
    $argumentLine = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR=`"$TargetDirectory`" /TASKS="
    $process = Start-Process -FilePath $Path -ArgumentList $argumentLine -PassThru -Wait
    if ($process.ExitCode -ne 0) {
        throw "$Label exited with code $($process.ExitCode)."
    }
}

function Write-MinimalPdf {
    param([string]$Path)
    $content = 'BT /F1 24 Tf 20 100 Td (upgrade check) Tj ET'
    $stream = "<</Length $($content.Length)>>stream`n$content`nendstream"
    $objects = @(
        '<</Type/Catalog/Pages 2 0 R>>',
        '<</Type/Pages/Kids[3 0 R]/Count 1>>',
        '<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]/Resources<</Font<</F1 4 0 R>>>>/Contents 5 0 R>>',
        '<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>',
        $stream
    )
    $body = "%PDF-1.4`n"
    $offsets = @()
    for ($index = 0; $index -lt $objects.Count; $index++) {
        $offsets += [Text.Encoding]::ASCII.GetByteCount($body)
        $body += "$($index + 1) 0 obj`n$($objects[$index])`nendobj`n"
    }
    $xrefStart = [Text.Encoding]::ASCII.GetByteCount($body)
    $body += "xref`n0 $($objects.Count + 1)`n0000000000 65535 f `n"
    foreach ($offset in $offsets) {
        $body += ("{0:D10} 00000 n `n" -f $offset)
    }
    $body += "trailer`n<</Size $($objects.Count + 1)/Root 1 0 R>>`nstartxref`n$xrefStart`n%%EOF`n"
    [IO.File]::WriteAllText($Path, $body, [Text.Encoding]::ASCII)
}

function Get-FileHashMap {
    param([string]$Root, [string]$IgnorePattern = '')
    $map = @{}
    foreach ($file in @(Get-ChildItem -LiteralPath $Root -Recurse -File -Force)) {
        $relative = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\', '/')
        if ($IgnorePattern -ne '' -and $relative -match $IgnorePattern) {
            continue
        }
        $map[$relative] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $map
}

$registryBackups = @()
$registeredAppBackup = $null
$shortcutBackups = @()
$hostStateCaptured = $false
$failure = $null

try {
    Write-Host "Snapshotting per-user installer state..."
    for ($index = 0; $index -lt $registryKeys.Count; $index++) {
        $registryBackups += Backup-RegistryKey -RelativeKey $registryKeys[$index] -Index $index
    }
    $registeredAppBackup = Backup-RegistryValue -RelativeKey 'Software\RegisteredApplications' -ValueName 'CyberPDF'
    $shortcutBackups += Backup-File -Path (Join-Path ([Environment]::GetFolderPath('Programs')) 'CyberPDF.lnk')
    $shortcutBackups += Backup-File -Path (Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'CyberPDF.lnk')
    $hostStateCaptured = $true

    # Hide the host's uninstall entry while the test installs into its own
    # directory, so Inno Setup never resolves the previous install to the real
    # per-user copy. The snapshot restores it in the finally block.
    $hostUninstallPath = "Registry::HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\$uninstallKeySuffix"
    if (Test-Path -LiteralPath $hostUninstallPath) {
        Remove-Item -LiteralPath $hostUninstallPath -Recurse -Force
    }

    if ($PreviousInstallerPath -eq '') {
        New-Item -ItemType Directory -Path $oldOutputDir -Force | Out-Null
        Write-Host "Compiling simulated previous installer (version 0.0.0)..."
        & $IssCompiler /Q '/DAppVersion=0.0.0' "/O$oldOutputDir" '/FCyberPDF-Setup-Previous' $issPath
        if ($LASTEXITCODE -ne 0) {
            throw "ISCC exited with code $LASTEXITCODE while compiling the simulated previous installer."
        }
        $PreviousInstallerPath = Join-Path $oldOutputDir 'CyberPDF-Setup-Previous.exe'
        if (-not (Test-Path -LiteralPath $PreviousInstallerPath)) {
            throw "Simulated previous installer was not produced at $PreviousInstallerPath."
        }
    }

    Write-Host "Installing previous version into $installDir..."
    Invoke-Setup -Path $PreviousInstallerPath -TargetDirectory $installDir -Label 'Previous installer'
    if (-not (Test-Path -LiteralPath (Join-Path $installDir 'CyberPDF.exe'))) {
        throw "Previous installer did not produce CyberPDF.exe."
    }
    $existingRuntime = @(Get-ChildItem -LiteralPath $installDir -Filter 'mscordaccore_amd64_amd64_*.dll' -File)
    if ($existingRuntime.Count -eq 0) {
        throw "Previous install has no version-stamped mscordaccore file to simulate."
    }
    $staleRuntime = Join-Path $installDir 'mscordaccore_amd64_amd64_0.0.0.0.dll'
    if (Test-Path -LiteralPath $staleRuntime) {
        throw "Stale runtime fixture name unexpectedly exists: $staleRuntime"
    }
    Set-Content -LiteralPath $staleRuntime -Value 'obsolete runtime fixture' -Encoding Ascii

    Write-Host "Installing $currentVersion over the previous version..."
    Invoke-Setup -Path $InstallerPath -TargetDirectory $installDir -Label 'Current installer'

    if (Test-Path -LiteralPath $staleRuntime) {
        throw "Upgrade left an obsolete runtime file behind: $(Split-Path -Leaf $staleRuntime)."
    }
    if (Test-Path -LiteralPath (Join-Path $installDir 'portable.marker')) {
        throw "Installed build contains portable.marker."
    }

    $expected = Get-FileHashMap -Root $PublishDirectory
    if ($expected.ContainsKey('portable.marker')) {
        $expected.Remove('portable.marker')
    }
    $actual = Get-FileHashMap -Root $installDir -IgnorePattern '^unins\d+\.(exe|dat|msg)$'
    $missing = @($expected.Keys | Where-Object { -not $actual.ContainsKey($_) } | Sort-Object)
    $obsolete = @($actual.Keys | Where-Object { -not $expected.ContainsKey($_) } | Sort-Object)
    $changed = @($expected.Keys | Where-Object { $actual.ContainsKey($_) -and $actual[$_] -ne $expected[$_] } | Sort-Object)
    if ($missing.Count -gt 0 -or $obsolete.Count -gt 0 -or $changed.Count -gt 0) {
        $details = @()
        if ($missing.Count -gt 0) { $details += "missing: $($missing -join ', ')" }
        if ($obsolete.Count -gt 0) { $details += "obsolete: $($obsolete -join ', ')" }
        if ($changed.Count -gt 0) { $details += "changed: $($changed -join ', ')" }
        throw "Upgraded install does not match the published file set ($($details -join '; '))."
    }

    $uninstallPath = "Registry::HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\$uninstallKeySuffix"
    $uninstallEntry = Get-ItemProperty -LiteralPath $uninstallPath -ErrorAction Stop
    $installedVersion = [string]$uninstallEntry.DisplayVersion
    if ($installedVersion -ne $currentVersion) {
        throw "Uninstall entry reports version '$installedVersion', expected '$currentVersion'."
    }

    Write-Host "Running --diag from the upgraded install..."
    $pdfPath = Join-Path $tempRoot 'upgrade-check.pdf'
    $reportPath = Join-Path $tempRoot 'diag.txt'
    Write-MinimalPdf -Path $pdfPath
    $previousDataDir = $env:CYBERPDF_USER_DATA_DIR
    $env:CYBERPDF_USER_DATA_DIR = $profileDir
    try {
        $installedExe = Join-Path $installDir 'CyberPDF.exe'
        $diagArgs = "--diag `"$pdfPath`" --diag-out `"$reportPath`""
        $diagProcess = Start-Process -FilePath $installedExe -ArgumentList $diagArgs -WorkingDirectory $installDir -PassThru -Wait
        if ($diagProcess.ExitCode -ne 0) {
            throw "Installed CyberPDF --diag exited with code $($diagProcess.ExitCode)."
        }
    }
    finally {
        if ($null -eq $previousDataDir) {
            Remove-Item Env:CYBERPDF_USER_DATA_DIR -ErrorAction SilentlyContinue
        }
        else {
            $env:CYBERPDF_USER_DATA_DIR = $previousDataDir
        }
    }
    $report = if (Test-Path -LiteralPath $reportPath) { Get-Content -LiteralPath $reportPath -Raw } else { '' }
    if ($report -notmatch '1 page\(s\)') {
        throw "Installed CyberPDF --diag report is missing the expected one-page document."
    }

    Write-Host "Uninstalling the temporary install..."
    $uninstaller = Join-Path $installDir 'unins000.exe'
    if (-not (Test-Path -LiteralPath $uninstaller)) {
        throw "Uninstaller not found in $installDir."
    }
    $uninstallProcess = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
    if ($uninstallProcess.ExitCode -ne 0) {
        throw "Uninstaller exited with code $($uninstallProcess.ExitCode)."
    }
    $deadline = (Get-Date).AddSeconds(60)
    while ((Test-Path -LiteralPath $installDir) -and ((Get-Date) -lt $deadline)) {
        Start-Sleep -Milliseconds 250
    }
    if (Test-Path -LiteralPath $installDir) {
        throw "Uninstaller did not remove $installDir."
    }

    $fileCount = $expected.Count
    Write-Host "Installer upgrade check passed: $fileCount files match the publish, obsolete runtime files were removed, and uninstall cleaned up."
}
catch {
    $failure = $_
}
finally {
    $restoreFailure = $null
    if ($hostStateCaptured) {
        try {
            foreach ($snapshot in $registryBackups) {
                Restore-RegistryKey -Snapshot $snapshot
            }
            Restore-RegistryValue -Snapshot $registeredAppBackup
            foreach ($snapshot in $shortcutBackups) {
                Restore-File -Snapshot $snapshot
            }
        }
        catch {
            $restoreFailure = $_
        }
    }
    try {
        if (Test-Path -LiteralPath $tempRoot) {
            Remove-Item -LiteralPath $tempRoot -Recurse -Force
        }
    }
    catch {
        Write-Warning "Could not remove temporary folder $tempRoot`: $($_.Exception.Message)"
    }
}

if ($null -ne $restoreFailure) {
    throw "Could not restore host installer state: $($restoreFailure.Exception.Message)"
}
if ($null -ne $failure) {
    throw $failure
}

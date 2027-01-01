<#
.SYNOPSIS
    Localization guard for CyberPDF.

.DESCRIPTION
    Fails when the six shipped languages drift apart. The checks are:

      1. Every language in src/CyberPDF.Common/I18n/Languages.cs has a catalog
         under src/CyberPDF.Common/I18n/Locales and no extra catalog exists.
      2. Every catalog has exactly the reference key set.
      3. No catalog value is empty or whitespace.
      4. Placeholders ({0}, {1}, ...) appear in the same order in every catalog.
      5. No localized value is left identical to English; a short per-key /
         per-language allowlist covers brand names, URLs, product words and
         color names that are legitimately the same in both languages.
      6. No catalog contains duplicate JSON keys (JsonDocument reports them
         before ConvertFrom-Json can collapse them).
      7. CyberPDF.iss declares the same languages as the registry, each with a
         [CustomMessages] block containing all seven messages, and the language
         dialog is not suppressed.

    The language list is read from Languages.cs, never duplicated here, so the
    guard and the runtime cannot disagree. CyberPDF.iss AppDescription and
    LicenseFile stay English on purpose: Windows shell metadata shares one
    string across UI languages and LICENSE is the GPL text.

    Output follows the suite contract shared with CyberPaste's check-i18n.cjs:
    one final block "Localization: N problem(s) found:" followed by
    "  <category padded to 32> <count>", most frequent first.

.PARAMETER Root
    Repository root. Defaults to the parent of the scripts folder. Used by the
    guard's own fault-injection check.

.EXAMPLE
    powershell -NoProfile -File scripts/check-i18n.ps1
#>
[CmdletBinding()]
param(
    [string]$Root
)

$ErrorActionPreference = 'Stop'

if (-not $Root) {
    $Root = Split-Path -Parent $PSScriptRoot
}
$Root = [System.IO.Path]::GetFullPath($Root)

$registryPath = Join-Path $Root 'src\CyberPDF.Common\I18n\Languages.cs'
$localesDir = Join-Path $Root 'src\CyberPDF.Common\I18n\Locales'
$installerPath = Join-Path $Root 'CyberPDF.iss'

$script:Failures = [ordered]@{}
$script:Checked = [ordered]@{
    Languages = 0
    Catalogs = 0
    Keys = 0
    InstallerLanguages = 0
    InstallerMessages = 0
}

# Values identical to English are normally an untranslated placeholder. These
# exceptions are words that are genuinely the same in the listed language(s):
# brand names, URLs, format tokens, color names and common loanwords.
$script:EnglishIdenticalAllowedAll = @(
    'AppTitle', 'DocsUrl', 'FaqUrl', 'TrayFaq', 'ThemeDefault',
    'CacheMbFormat', 'ZoomPercent', 'VersionLabel', 'MergePagesShort'
)
$script:EnglishIdenticalAllowedByCode = @{
    de = @('SettingsNavSystem', 'ShortcutsGroupNavigation', 'AccentTintPink', 'AccentIntensityMax')
    es = @('SettingsNavGeneral', 'ShortcutsGroupGeneral', 'AccentTintCoral', 'AccentIntensityMax')
    fr = @('SettingsNavPerformance', 'ShortcutsGroupNavigation', 'AccentTintCyan',
           'AccentTintRose', 'AccentTintViolet', 'BookmarkPageLabel', 'PageNumber',
           'PageReorderedHud', 'PropPages', 'Thumbnails', 'AccentIntensityMax')
    it = @('Password', 'PropFile')
    'pt-BR' = @('AccentTintCoral', 'AccentIntensityMax')
}

function Test-EnglishIdenticalAllowed {
    param(
        [string]$Key,
        [string]$Code
    )
    if ($script:EnglishIdenticalAllowedAll -contains $Key) {
        return $true
    }
    $allowed = $script:EnglishIdenticalAllowedByCode[$Code]
    return $null -ne $allowed -and $allowed -contains $Key
}

function Add-Failure {
    param(
        [string]$Category,
        [int]$Count = 1
    )
    if ($Count -le 0) {
        return
    }
    if ($script:Failures.Contains($Category)) {
        $script:Failures[$Category] = $script:Failures[$Category] + $Count
    }
    else {
        $script:Failures[$Category] = $Count
    }
}

function Write-Detail {
    param([string]$Message)
    Write-Host "i18n:check: $Message"
}

function Read-Utf8Text {
    param([string]$Path)
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Get-SectionBody {
    param(
        [string]$Text,
        [string]$Name
    )
    $pattern = '(?ms)^[ \t]*\[' + [regex]::Escape($Name) + '\]\s*$(?<body>.*?)(?=^[ \t]*\[|\z)'
    $match = [regex]::Match($Text, $pattern)
    if ($match.Success) {
        return $match.Groups['body'].Value
    }
    return ''
}

function Get-NewLangField {
    param(
        [string]$Body,
        [string]$Name
    )
    $pattern = '\b' + [regex]::Escape($Name) + '\s*:\s*@?"(?<value>[^"]*)"'
    $match = [regex]::Match($Body, $pattern)
    if ($match.Success) {
        return $match.Groups['value'].Value
    }
    return $null
}

<#
    Reads the registry. Returns objects with Name (the C# property), Code,
    EnglishName, NativeName, InnoName and InnoMessagesFile, in file order.
#>
function Get-RegistryLanguages {
    param([string]$Path)

    $text = Read-Utf8Text $Path
    # The body runs to the closing `);` of the constructor. It cannot stop at the
    # first `)`: a native name such as "Português (Brasil)" contains one.
    $pattern = '(?s)public\s+static\s+Lang\s+(?<name>\w+)\s*\{\s*get;\s*\}\s*=\s*new\((?<body>.*?)\)\s*;'
    $languages = @()
    foreach ($match in [regex]::Matches($text, $pattern)) {
        $body = $match.Groups['body'].Value
        $languages += [pscustomobject]@{
            Name             = $match.Groups['name'].Value
            Code             = Get-NewLangField $body 'code'
            EnglishName      = Get-NewLangField $body 'englishName'
            NativeName       = Get-NewLangField $body 'nativeName'
            InnoName         = Get-NewLangField $body 'innoName'
            InnoMessagesFile = Get-NewLangField $body 'innoMessagesFile'
        }
    }

    # The All list is what the app actually offers; a definition missing from it
    # would be a language the installer and catalogs know and the UI does not.
    $allMatch = [regex]::Match($text, '(?s)All\s*\{\s*get;\s*\}\s*=\s*\[(?<list>[^\]]*)\]')
    if ($allMatch.Success) {
        $listed = @($allMatch.Groups['list'].Value -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        $defined = @($languages | ForEach-Object { $_.Name })
        foreach ($name in $listed) {
            if ($defined -notcontains $name) {
                Write-Detail "Languages.All lists '$name', which is not defined in the registry."
                Add-Failure 'Registry inconsistencies'
            }
        }
        foreach ($name in $defined) {
            if ($listed -notcontains $name) {
                Write-Detail "Registry defines '$name' but Languages.All does not list it."
                Add-Failure 'Registry inconsistencies'
            }
        }
    }

    $defaultMatch = [regex]::Match($text, 'Default\s*=>\s*(?<name>\w+)')
    $defaultName = $null
    if ($defaultMatch.Success) {
        $defaultName = $defaultMatch.Groups['name'].Value
    }

    return [pscustomobject]@{
        Languages = $languages
        Default   = $defaultName
    }
}

<#
    Reads one catalog into an ordinal dictionary. Returns $null when the file
    does not exist and throws a descriptive message when it is not valid JSON.
#>
function Read-Catalog {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path)) {
        return $null
    }

    $text = Read-Utf8Text $Path
    $doc = $null
    try {
        $doc = [System.Text.Json.JsonDocument]::Parse($text)
    }
    catch {
        throw "cannot parse JSON: $($_.Exception.Message)"
    }
    try {
        if ($doc.RootElement.ValueKind -ne [System.Text.Json.JsonValueKind]::Object) {
            throw 'root is not a JSON object'
        }
        # ConvertFrom-Json silently replaces an earlier duplicate, so the
        # duplicate check must walk the raw property list before parsing.
        $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
        foreach ($property in $doc.RootElement.EnumerateObject()) {
            if (-not $seen.Add($property.Name)) {
                throw "duplicate key '$($property.Name)'"
            }
        }
    }
    finally {
        $doc.Dispose()
    }

    $parsed = $null
    try {
        $parsed = ConvertFrom-Json -InputObject $text
    }
    catch {
        throw "cannot parse JSON: $($_.Exception.Message)"
    }

    $map = [System.Collections.Generic.Dictionary[string, string]]::new([System.StringComparer]::Ordinal)
    foreach ($property in $parsed.PSObject.Properties) {
        if ($property.Value -isnot [string]) {
            throw "key '$($property.Name)' is not a string"
        }
        if ($map.ContainsKey($property.Name)) {
            throw "duplicate key '$($property.Name)'"
        }
        $map[$property.Name] = $property.Value
    }
    return , $map
}

function Get-PlaceholderSignature {
    param([string]$Text)
    $values = @()
    foreach ($match in [regex]::Matches($Text, '\{\d+\}')) {
        $values += $match.Value
    }
    return ($values -join ',')
}

function Format-Sample {
    param([string[]]$Items, [int]$Limit = 8)
    $shown = @($Items | Select-Object -First $Limit)
    $text = $shown -join ', '
    if ($Items.Count -gt $Limit) {
        $text += " (+$($Items.Count - $Limit) more)"
    }
    return $text
}

function Print-Summary {
    if ($script:Failures.Count -eq 0) {
        return
    }

    $total = 0
    $entries = @()
    $order = 0
    foreach ($category in $script:Failures.Keys) {
        $count = $script:Failures[$category]
        $total += $count
        $entries += [pscustomobject]@{ Name = $category; Count = $count; Order = $order }
        $order++
    }

    Write-Host ''
    Write-Host "Localization: $total problem(s) found:"
    $sorted = $entries |
        Sort-Object -Property @{ Expression = { $_.Count }; Descending = $true },
                              @{ Expression = { $_.Order }; Descending = $false }
    foreach ($entry in $sorted) {
        Write-Host ('  {0,-32} {1}' -f $entry.Name, $entry.Count)
    }
}

# ---------------------------------------------------------------------------
# Inputs. Missing files are reported as coverage failures: the guard refuses to
# call an empty scan clean.
# ---------------------------------------------------------------------------

if (-not (Test-Path -LiteralPath $registryPath)) {
    Write-Host "i18n:check: registry not found at $registryPath"
    Add-Failure 'Guard coverage'
}
if (-not (Test-Path -LiteralPath $localesDir)) {
    Write-Host "i18n:check: locales folder not found at $localesDir"
    Add-Failure 'Guard coverage'
}
if (-not (Test-Path -LiteralPath $installerPath)) {
    Write-Host "i18n:check: installer script not found at $installerPath"
    Add-Failure 'Guard coverage'
}
if ($script:Failures.Count -gt 0) {
    Print-Summary
    exit 1
}

$registry = Get-RegistryLanguages $registryPath
$languages = @($registry.Languages)
$script:Checked.Languages = $languages.Count

if ($languages.Count -eq 0) {
    Write-Host "i18n:check: the registry declares no language; the catalog walk would be vacuous."
    Add-Failure 'Guard coverage'
}
if (-not $registry.Default) {
    Write-Host "i18n:check: the registry does not declare Default."
    Add-Failure 'Guard coverage'
}
if ($registry.Default) {
    $defaultNames = @($languages | ForEach-Object { $_.Name })
    if ($defaultNames -notcontains $registry.Default) {
        Write-Host "i18n:check: Default points at '$($registry.Default)', which is not a registry language."
        Add-Failure 'Guard coverage'
    }
}
if ($script:Failures.Count -gt 0) {
    Print-Summary
    exit 1
}

foreach ($language in $languages) {
    if (-not $language.Code -or -not $language.InnoName -or -not $language.InnoMessagesFile) {
        Write-Detail "registry entry '$($language.Name)' is missing code, innoName or innoMessagesFile."
        Add-Failure 'Registry inconsistencies'
    }
}

# ---------------------------------------------------------------------------
# Catalogs.
# ---------------------------------------------------------------------------

$catalogs = [ordered]@{}
$expectedFiles = @()
foreach ($language in $languages) {
    if (-not $language.Code) {
        continue
    }
    $fileName = $language.Code + '.json'
    $expectedFiles += $fileName
    $path = Join-Path $localesDir $fileName
    try {
        $catalog = Read-Catalog $path
    }
    catch {
        Write-Detail "$fileName is invalid: $($_.Exception.Message)"
        Add-Failure 'Invalid catalogs'
        continue
    }
    if ($null -eq $catalog) {
        Write-Detail "$fileName is missing for language '$($language.Code)'."
        Add-Failure 'Missing catalogs'
        continue
    }
    $catalogs[$language.Code] = $catalog
}

foreach ($file in Get-ChildItem -LiteralPath $localesDir -Filter '*.json' -File) {
    if ($expectedFiles -notcontains $file.Name) {
        Write-Detail "$($file.Name) does not belong to any registry language."
        Add-Failure 'Unexpected catalogs'
    }
}

$defaultCode = $null
foreach ($language in $languages) {
    if ($language.Name -eq $registry.Default) {
        $defaultCode = $language.Code
    }
}

$reference = $null
if ($defaultCode -and $catalogs.Contains($defaultCode)) {
    $reference = $catalogs[$defaultCode]
}
elseif ($catalogs.Count -gt 0) {
    foreach ($code in $catalogs.Keys) {
        $reference = $catalogs[$code]
        break
    }
}

if ($null -eq $reference) {
    Write-Host "i18n:check: no catalog could be read; the key and placeholder checks cannot run."
    Add-Failure 'Guard coverage'
    Print-Summary
    exit 1
}

$referenceKeys = @($reference.Keys)
$script:Checked.Keys = $referenceKeys.Count
$script:Checked.Catalogs = $catalogs.Count

foreach ($code in $catalogs.Keys) {
    $catalog = $catalogs[$code]

    $missing = @($referenceKeys | Where-Object { -not $catalog.ContainsKey($_) })
    if ($missing.Count -gt 0) {
        Write-Detail "$code.json is missing $($missing.Count) key(s): $(Format-Sample $missing)"
        Add-Failure 'Key set mismatch' $missing.Count
    }

    $extra = @($catalog.Keys | Where-Object { -not $reference.ContainsKey($_) })
    if ($extra.Count -gt 0) {
        Write-Detail "$code.json has $($extra.Count) key(s) the reference does not: $(Format-Sample $extra)"
        Add-Failure 'Key set mismatch' $extra.Count
    }

    $empty = @()
    $badPlaceholders = @()
    $identicalToEnglish = @()
    foreach ($key in $catalog.Keys) {
        $value = $catalog[$key]
        if ([string]::IsNullOrWhiteSpace($value)) {
            $empty += $key
            continue
        }
        if ($catalog.ContainsKey($key) -and $reference.ContainsKey($key)) {
            $expected = Get-PlaceholderSignature $reference[$key]
            $actual = Get-PlaceholderSignature $value
            if ($expected -cne $actual) {
                $badPlaceholders += $key
            }
            if ($code -cne $defaultCode -and $value -ceq $reference[$key] -and -not (Test-EnglishIdenticalAllowed $key $code)) {
                $identicalToEnglish += $key
            }
        }
    }

    if ($empty.Count -gt 0) {
        Write-Detail "$code.json has $($empty.Count) empty value(s): $(Format-Sample $empty)"
        Add-Failure 'Empty translations' $empty.Count
    }
    if ($badPlaceholders.Count -gt 0) {
        Write-Detail "$code.json has $($badPlaceholders.Count) placeholder mismatch(es): $(Format-Sample $badPlaceholders)"
        Add-Failure 'Placeholder mismatch' $badPlaceholders.Count
    }
    if ($identicalToEnglish.Count -gt 0) {
        Write-Detail "$code.json has $($identicalToEnglish.Count) value(s) identical to English: $(Format-Sample $identicalToEnglish)"
        Add-Failure 'Untranslated values' $identicalToEnglish.Count
    }
}

# ---------------------------------------------------------------------------
# Dead keys.
# ---------------------------------------------------------------------------

# A catalog entry nothing reads is dead weight: it keeps translating a feature
# that no longer exists and hides renames, because a stale key and a missing one
# look the same in the UI. The match is intentionally broad (the name as a
# quoted token anywhere under src) so a key held in an array or chosen by a
# ternary still counts as used; this only reports keys with no reference at all.
$srcDir = Join-Path $Root 'src'
if (Test-Path -LiteralPath $srcDir) {
    $sources = Get-ChildItem -LiteralPath $srcDir -Recurse -File -Include '*.cs' |
        Where-Object { $_.FullName -notmatch '[\\/]Locales[\\/]' }
    if ($sources.Count -gt 0) {
        $corpus = ($sources | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }) -join "`n"
        # SuiteCatalog.PitchKeyFor derives Suite<Name> keys from suite.json at runtime.
        $manifestKeys = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
        $suiteManifestPath = Join-Path $Root 'src\CyberPDF.UI\Assets\Suite\suite.json'
        if (Test-Path -LiteralPath $suiteManifestPath) {
            $manifest = ConvertFrom-Json -InputObject (Read-Utf8Text $suiteManifestPath)
            foreach ($app in @($manifest.apps)) {
                $slug = if ($app -and $app.slug) { [string]$app.slug } else { '' }
                if ([string]::IsNullOrWhiteSpace($slug)) {
                    continue
                }
                $stem = if ($slug.StartsWith('cyber', [System.StringComparison]::OrdinalIgnoreCase) -and $slug.Length -gt 5) {
                    $slug.Substring(5)
                }
                else {
                    $slug
                }
                $pitchKey = 'Suite' + $(if ($stem.Length -gt 0) { [char]::ToUpperInvariant($stem[0]) + $stem.Substring(1) } else { '' })
                [void]$manifestKeys.Add($pitchKey)
            }
        }
        $dead = @($referenceKeys | Where-Object {
            -not $manifestKeys.Contains($_) -and $corpus -notmatch ('"' + [regex]::Escape($_) + '"')
        })
        if ($dead.Count -gt 0) {
            Write-Detail "$($dead.Count) catalog key(s) are not referenced by any source: $(Format-Sample $dead)"
            Add-Failure 'Dead keys' $dead.Count
        }
        $script:Checked.DeadKeyScan = $true
    }
    else {
        Write-Host "i18n:check: no .cs file under src; the dead-key check would be vacuous."
        Add-Failure 'Guard coverage'
    }
}

# ---------------------------------------------------------------------------
# Installer.
# ---------------------------------------------------------------------------

$installerText = Read-Utf8Text $installerPath
$languageBody = Get-SectionBody $installerText 'Languages'
$messageBody = Get-SectionBody $installerText 'CustomMessages'
$setupBody = Get-SectionBody $installerText 'Setup'

$installerLanguages = @()
foreach ($match in [regex]::Matches($languageBody, '(?m)^[ \t]*Name:\s*"(?<name>[^"]+)"\s*;\s*MessagesFile:\s*"(?<file>[^"]+)"')) {
    $installerLanguages += [pscustomobject]@{
        Name = $match.Groups['name'].Value
        File = $match.Groups['file'].Value
    }
}
$script:Checked.InstallerLanguages = $installerLanguages.Count

if ($installerLanguages.Count -eq 0) {
    Write-Host "i18n:check: CyberPDF.iss declares no [Languages] entry; the installer check would be vacuous."
    Add-Failure 'Guard coverage'
}

$messages = @{}
foreach ($match in [regex]::Matches($messageBody, '(?m)^[ \t]*(?<lang>[A-Za-z0-9_]+)\.(?<key>[A-Za-z0-9_]+)[ \t]*=[ \t]*(?<value>.*)$')) {
    $languageName = $match.Groups['lang'].Value.ToLowerInvariant()
    $key = $match.Groups['key'].Value
    if (-not $messages.ContainsKey($languageName)) {
        $messages[$languageName] = @{}
    }
    $messages[$languageName][$key] = $match.Groups['value'].Value.Trim()
    $script:Checked.InstallerMessages = $script:Checked.InstallerMessages + 1
}

# Every registry language must be declared exactly once, with the same isl file.
foreach ($language in $languages) {
    if (-not $language.InnoName) {
        continue
    }
    $declared = @($installerLanguages | Where-Object { $_.Name -eq $language.InnoName })
    if ($declared.Count -eq 0) {
        Write-Detail "CyberPDF.iss has no [Languages] entry named '$($language.InnoName)' ($($language.Code))."
        Add-Failure 'Installer language mismatch'
        continue
    }
    if ($declared.Count -gt 1) {
        Write-Detail "CyberPDF.iss declares '$($language.InnoName)' $($declared.Count) times."
        Add-Failure 'Installer language mismatch' ($declared.Count - 1)
    }
    if ($declared[0].File -ne $language.InnoMessagesFile) {
        Write-Detail "'$($language.InnoName)' uses '$($declared[0].File)' instead of '$($language.InnoMessagesFile)'."
        Add-Failure 'Installer language mismatch'
    }

    $required = @('AssocGroup', 'AssocPdf', 'AssocHint', 'DesktopShortcut', 'CloseBeforeUninstall', 'ExplorerOpenPdf', 'ExplorerMergePdf')
    $available = @()
    if ($messages.ContainsKey($language.InnoName)) {
        $available = $messages[$language.InnoName]
    }
    foreach ($key in $required) {
        if (-not $available.ContainsKey($key) -or [string]::IsNullOrWhiteSpace($available[$key])) {
            Write-Detail "CyberPDF.iss has no $($language.InnoName).$key message."
            Add-Failure 'Missing installer messages'
        }
    }
}

# A message can reach the user two ways: `{cm:Name}` in a section, or
# CustomMessage('Name') from the Pascal Script. Checking only the first form
# would report CloseBeforeUninstall and AssocHint as unused; it would also miss
# a message that is translated but never wired into the wizard.
$installerScript = Read-Utf8Text $installerPath
$messageReferences = @()
foreach ($match in [regex]::Matches($installerScript, '\{cm:([A-Za-z0-9_]+)')) {
    $messageReferences += $match.Groups[1].Value
}
foreach ($match in [regex]::Matches($installerScript, "CustomMessage\(\s*'([A-Za-z0-9_]+)'")) {
    $messageReferences += $match.Groups[1].Value
}
$messageReferences = @($messageReferences | Sort-Object -Unique)
foreach ($key in @('AssocGroup', 'AssocPdf', 'AssocHint', 'DesktopShortcut', 'CloseBeforeUninstall', 'ExplorerOpenPdf', 'ExplorerMergePdf')) {
    if ($messageReferences -notcontains $key) {
        Write-Detail "CyberPDF.iss translates '$key' but never shows it: no {cm:$key} and no CustomMessage('$key')."
        Add-Failure 'Unreferenced installer messages'
    }
}

# No language outside the registry, and no message block for one.
foreach ($declared in $installerLanguages) {
    $known = @($languages | Where-Object { $_.InnoName -eq $declared.Name })
    if ($known.Count -eq 0) {
        Write-Detail "CyberPDF.iss declares '$($declared.Name)', which the registry does not know."
        Add-Failure 'Installer language mismatch'
    }
}
foreach ($languageName in $messages.Keys) {
    $known = @($languages | Where-Object { $_.InnoName -eq $languageName })
    if ($known.Count -eq 0) {
        Write-Detail "CyberPDF.iss has [CustomMessages] for '$languageName', which is not a declared language."
        Add-Failure 'Installer language mismatch'
    }
}

$dialogMatch = [regex]::Match($setupBody, '(?m)^[ \t]*ShowLanguageDialog[ \t]*=[ \t]*(?<value>\S+)')
if ($dialogMatch.Success -and $dialogMatch.Groups['value'].Value.Trim().ToLowerInvariant() -eq 'no') {
    Write-Detail 'ShowLanguageDialog=no hides the language selector on every install.'
    Add-Failure 'Language dialog suppressed'
}

# ---------------------------------------------------------------------------
# Result.
# ---------------------------------------------------------------------------

if ($script:Failures.Count -gt 0) {
    Print-Summary
    exit 1
}

Write-Host ("Localization: {0} languages, {1} catalogs, {2} keys, {3} installer languages, {4} installer messages; no problems found." -f `
    $script:Checked.Languages, $script:Checked.Catalogs, $script:Checked.Keys, `
    $script:Checked.InstallerLanguages, $script:Checked.InstallerMessages)
exit 0

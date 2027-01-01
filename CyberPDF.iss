; Inno Setup script for CyberPDF.
; The version comes from CI via /DAppVersion from the git tag; never hardcode it.
; Build locally with:
;   & "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" /DAppVersion=0.1.0 CyberPDF.iss

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

#define AppName "CyberPDF"
#define AppPublisher "CyberGems"
#define AppURL "https://cybergems.org"
; AppDescription sets Windows shell metadata and the uninstall entry; it stays
; English by design (the same surface check-i18n documents as an installer
; exception). All wizard strings live in [CustomMessages] in six languages.
#define AppDescription "A fast, lightweight PDF reader for Windows."
#define AppExeName "CyberPDF.exe"
#define AppId "{{7B2F4A61-9C3E-4D58-8F1A-2E6D5C4B9A70}"

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
AppUpdatesURL={#AppURL}
AppComments={#AppDescription}
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
; One shortcut at the root of Programs, with no folder around it. See
; DisableProgramGroupPage below.
OutputDir=.
OutputBaseFilename=CyberPDF-Setup-{#AppVersion}
SetupIconFile=src\CyberPDF.UI\Assets\CyberPDF.ico
UninstallDisplayIcon={app}\{#AppExeName},0
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The six languages are offered on every interactive install, including
; updates. Only silent installs skip the dialog, as Inno Setup requires.
ShowLanguageDialog=yes
; Per-user install: no administrator prompt for a document reader.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes
; The app gets one shortcut at the root of Programs. The page stays disabled so
; a future {group} entry cannot reintroduce the folder silently; DefaultGroupName
; and AllowNoIcons are gone with it, since they only ever configured that page.
DisableProgramGroupPage=yes
; LICENSE is the single GPL-3.0 text shipped with every install; it is legal
; text and deliberately not localized per language.
LicenseFile=LICENSE

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[CustomMessages]
english.AssocGroup=Default reader and file association:
english.AssocPdf=Set CyberPDF as the default PDF reader
english.AssocHint=.pdf files will be registered to CyberPDF. If another reader is currently pinned, Windows Default Apps opens at the end so you can confirm in one click.
english.DesktopShortcut=Create a desktop shortcut
english.CloseBeforeUninstall=CyberPDF is still running. Close it and click Retry.
english.ExplorerOpenPdf=Open with CyberPDF
english.ExplorerMergePdf=Merge with CyberPDF

spanish.AssocGroup=Lector predeterminado y asociación de archivos:
spanish.AssocPdf=Establecer CyberPDF como lector de PDF predeterminado
spanish.AssocHint=Los archivos .pdf se asociarán a CyberPDF. Si Windows tiene fijado otro lector, se abrirá Aplicaciones predeterminadas al finalizar para confirmarlo en un clic.
spanish.DesktopShortcut=Crear un acceso directo en el escritorio
spanish.CloseBeforeUninstall=CyberPDF sigue abierto. Ciérralo y haz clic en Reintentar.
spanish.ExplorerOpenPdf=Abrir con CyberPDF
spanish.ExplorerMergePdf=Combinar con CyberPDF

german.AssocGroup=Standard-Reader und Dateizuordnung:
german.AssocPdf=CyberPDF als Standard-PDF-Reader festlegen
german.AssocHint=.pdf-Dateien werden CyberPDF zugeordnet. Ist bereits ein anderer Reader festgelegt, öffnet sich am Ende die Windows-Standardapps, damit du es mit einem Klick bestätigen kannst.
german.DesktopShortcut=Verknüpfung auf dem Desktop erstellen
german.CloseBeforeUninstall=CyberPDF läuft noch. Schließe es und klicke auf Wiederholen.
german.ExplorerOpenPdf=Mit CyberPDF öffnen
german.ExplorerMergePdf=Mit CyberPDF zusammenführen

french.AssocGroup=Lecteur par défaut et association de fichiers :
french.AssocPdf=Définir CyberPDF comme lecteur PDF par défaut
french.AssocHint=Les fichiers .pdf seront associés à CyberPDF. Si un autre lecteur est épinglé, les applications par défaut de Windows s'ouvrent à la fin pour vous laisser confirmer en un clic.
french.DesktopShortcut=Créer un raccourci sur le bureau
french.CloseBeforeUninstall=CyberPDF est toujours en cours d'exécution. Fermez-le puis cliquez sur Réessayer.
french.ExplorerOpenPdf=Ouvrir avec CyberPDF
french.ExplorerMergePdf=Fusionner avec CyberPDF

italian.AssocGroup=Lettore predefinito e associazione file:
italian.AssocPdf=Imposta CyberPDF come lettore PDF predefinito
italian.AssocHint=I file .pdf verranno associati a CyberPDF. Se un altro lettore è già impostato, al termine si apriranno le app predefinite di Windows per confermare con un clic.
italian.DesktopShortcut=Crea un collegamento sul desktop
italian.CloseBeforeUninstall=CyberPDF è ancora in esecuzione. Chiudilo e fai clic su Riprova.
italian.ExplorerOpenPdf=Apri con CyberPDF
italian.ExplorerMergePdf=Unisci con CyberPDF

brazilianportuguese.AssocGroup=Leitor padrão e associação de arquivos:
brazilianportuguese.AssocPdf=Definir o CyberPDF como leitor de PDF padrão
brazilianportuguese.AssocHint=Os arquivos .pdf serão associados ao CyberPDF. Se outro leitor estiver fixado no momento, os Aplicativos padrão do Windows serão abertos ao final para você confirmar com um clique.
brazilianportuguese.DesktopShortcut=Criar um atalho na área de trabalho
brazilianportuguese.CloseBeforeUninstall=O CyberPDF ainda está em execução. Feche-o e clique em Tentar novamente.
brazilianportuguese.ExplorerOpenPdf=Abrir com o CyberPDF
brazilianportuguese.ExplorerMergePdf=Combinar com CyberPDF

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "assocpdf"; Description: "{cm:AssocPdf}"; GroupDescription: "{cm:AssocGroup}"; Flags: checkedonce

[Files]
; The publish folder carries the self-contained runtime plus pdfium.dll and its
; licenses. The installer compresses it, so the downloaded size is far smaller
; than the ~122 MB on disk. The portable marker ships in the portable ZIP from
; the same folder but must never reach an installed build: its presence flips
; the app to portable mode and writes settings beside the executable.
Source: "publish-win64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "portable.marker"

[InstallDelete]
; Builds up to 0.3.1 created a CyberPDF folder holding the app link and a
; localized uninstall link. The folder name is ours, so it goes whole; leaving
; it behind duplicates the entry after the upgrade.
Type: filesandordirs; Name: "{commonprograms}\{#AppName}"
Type: filesandordirs; Name: "{userprograms}\{#AppName}"
; The self-contained runtime carries a version-stamped mscordaccore file whose
; name changes between .NET servicing bands. Inno only overwrites files with the
; same name, so without this wildcard an upgrade leaves the old runtime file
; behind even though the host now loads the new one.
Type: files; Name: "{app}\mscordaccore_amd64_amd64_*.dll"

[Icons]
; A single entry at the root of Programs, named exactly the product name. No
; uninstall link: removal lives in Settings > Apps.
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
; Per-user registration under HKCU: no administrator prompt required and the
; user retains control in Windows Default Apps.
Root: HKCU; Subkey: "Software\Classes\CyberPDF.Document"; ValueType: string; ValueData: "PDF document"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\CyberPDF.Document"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "PDF document"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\CyberPDF.Document\DefaultIcon"; ValueType: string; ValueData: """{app}\{#AppExeName}"",0"
Root: HKCU; Subkey: "Software\Classes\CyberPDF.Document\Application"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#AppName}"
Root: HKCU; Subkey: "Software\Classes\CyberPDF.Document\Application"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "{#AppDescription}"
Root: HKCU; Subkey: "Software\Classes\CyberPDF.Document\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".pdf"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "CyberPDF.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assocpdf
Root: HKCU; Subkey: "Software\Classes\.pdf"; ValueType: string; ValueName: ""; ValueData: "CyberPDF.Document"; Flags: uninsdeletevalue; Tasks: assocpdf
Root: HKCU; Subkey: "Software\CyberGems\CyberPDF\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\CyberGems\CyberPDF\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "{#AppDescription}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\CyberGems\CyberPDF\Capabilities\FileAssociations"; ValueType: string; ValueName: ".pdf"; ValueData: "CyberPDF.Document"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#AppName}"; ValueData: "Software\CyberGems\CyberPDF\Capabilities"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.Merge"; Flags: dontcreatekey deletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open"; ValueType: string; ValueData: "{cm:ExplorerOpenPdf}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open"; ValueType: string; ValueName: "MUIVerb"; ValueData: "{cm:ExplorerOpenPdf}"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#AppExeName}"",0"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open"; ValueType: string; ValueName: "SeparatorBefore"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open"; ValueType: dword; ValueName: "CommandFlags"; ValueData: "32"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge"; ValueType: string; ValueData: "{cm:ExplorerMergePdf}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge"; ValueType: string; ValueName: "MUIVerb"; ValueData: "{cm:ExplorerMergePdf}"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#AppExeName}"",0"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge"; ValueType: string; ValueName: "SeparatorAfter"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge"; ValueType: dword; ValueName: "CommandFlags"; ValueData: "64"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" --merge ""%1"""

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\licenses"
; Removes a folder left by an older build that was uninstalled before this
; layout existed, or by a version whose own uninstaller did not know about it.
Type: filesandordirs; Name: "{commonprograms}\{#AppName}"
Type: filesandordirs; Name: "{userprograms}\{#AppName}"

[Code]
// Remove the file association only if it still points at this install, so
// uninstalling never steals the .pdf handler from another reader the user chose.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Current: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;

  if RegQueryStringValue(HKCU, 'Software\Classes\.pdf', '', Current) and
     (CompareText(Current, 'CyberPDF.Document') = 0) then
  begin
    RegDeleteValue(HKCU, 'Software\Classes\.pdf', '');
    Log('Removed the .pdf association because it pointed at CyberPDF.');
  end;

  // Make sure no running copy holds the files being removed.
  while CheckForMutexes('CyberPDF_SingleInstance') do
  begin
    if UninstallSilent then
      Abort;
    if MsgBox(CustomMessage('CloseBeforeUninstall'), mbInformation, MB_RETRYCANCEL) <> IDRETRY then
      Abort;
  end;
end;

// Show the association note up front, so choosing the task is informed.
procedure InitializeWizard;
begin
  WizardForm.TasksList.Hint := CustomMessage('AssocHint');
end;

// If Windows already locks .pdf to another reader via UserChoice, open Windows
// Default Apps directly after install so the user can confirm in one click.
procedure CurStepChanged(CurStep: TSetupStep);
var
  CurrentProgId: String;
  ErrorCode: Integer;
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('assocpdf') and (not WizardSilent) then
  begin
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf\UserChoice', 'ProgId', CurrentProgId) then
    begin
      if (CurrentProgId <> '') and (CompareText(CurrentProgId, 'CyberPDF.Document') <> 0) then
      begin
        if not ShellExec('open', 'ms-settings:defaultapps?registeredAppUser=CyberPDF', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode) then
          ShellExec('open', 'ms-settings:defaultapps', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
      end;
    end;
  end;
end;

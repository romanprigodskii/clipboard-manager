; Inno Setup script for Clipwell.
;
; Built by scripts/make-installer.ps1, which publishes a self-contained build
; first and passes its folder in as SourceDir. Installs per-user, so it never
; asks for administrator rights — a clipboard manager has no business being
; elevated (and an elevated app cannot read the clipboard of normal apps).
;
; Manual build:
;   ISCC.exe /DSourceDir=..\dist\win-x64-selfcontained /DOutputDir=..\dist Clipwell.iss

#define AppName "Clipwell"
#define AppVersion "2.0.0"
#define AppPublisher "Clipwell"
#define AppUrl "https://romanprigodskii.github.io/clipwell/"
#define AppExe "Clipwell.exe"

#ifndef SourceDir
  #define SourceDir "..\dist\win-x64-selfcontained"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
; Keep this GUID stable: it is how Windows recognises an upgrade.
AppId={{B4F1C6E2-9D3A-4C1B-8E77-2A5F6C0D91A4}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
VersionInfoVersion={#AppVersion}

DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}

; lowest => installs into %LOCALAPPDATA%\Programs\Clipwell with no UAC prompt.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

OutputDir={#OutputDir}
OutputBaseFilename=Clipwell-Setup
SetupIconFile=..\src\Clipwell\Resources\Clipwell.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible arm64

; Clipwell is usually running while it is being updated.
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "startup"; Description: "{cm:StartAtLogon}"; GroupDescription: "{cm:AdditionalOptions}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalOptions}"; Flags: unchecked

[CustomMessages]
en.StartAtLogon=Start Clipwell when I sign in
en.AdditionalOptions=Options:
en.CreateDesktopIcon=Create a desktop shortcut
en.LaunchApp=Start Clipwell (Ctrl+Shift+V opens the clipboard bar)
ru.StartAtLogon=Запускать Clipwell при входе в систему
ru.AdditionalOptions=Дополнительно:
ru.CreateDesktopIcon=Создать ярлык на рабочем столе
ru.LaunchApp=Запустить Clipwell (панель буфера обмена — Ctrl+Shift+V)

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The app manages this key itself from Settings; the installer just seeds it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; \
    ValueName: "Clipwell"; ValueData: """{app}\{#AppExe}"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[Code]
// Ask a running instance to flush its history and exit before we replace or
// remove its files. Killing it outright could lose the last few copies.
procedure StopClipwell();
var
  ResultCode: Integer;
  Exe: String;
begin
  Exe := ExpandConstant('{app}\{#AppExe}');
  if FileExists(Exe) then
  begin
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(700);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#AppExe} /F', '', SW_HIDE,
       ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopClipwell();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopClipwell();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // The user may have switched "launch at login" on inside the app, in which
    // case the installer's own uninsdeletevalue never sees the value.
    RegDeleteValue(HKEY_CURRENT_USER,
                   'Software\Microsoft\Windows\CurrentVersion\Run', 'Clipwell');
    // Settings are tiny and harmless, but leaving them behind after an
    // uninstall is not our call. The clipboard history in %APPDATA%\Clipwell is
    // user data and is deliberately kept.
    RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, 'Software\Clipwell');
  end;
end;

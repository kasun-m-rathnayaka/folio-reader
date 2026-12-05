; Folio for Windows: a per-user installer (no administrator rights) built with Inno Setup 6.
;   iscc /DAppVersion=1.2.3 /DSourceDir=<publish folder> installer\folio.iss
; Everything goes on the user's own profile on the system drive:
;   program   %LocalAppData%\Programs\Folio
;   library   %LocalAppData%\Folio            (kept on uninstall unless the user asks to remove it)
;   cache     %LocalAppData%\Folio\WebView2   (removed on uninstall)

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\.artifacts\release"
#endif
#define AppExe "Folio.Desktop.exe"

[Setup]
AppId={{6B2F1A8E-3C47-4E59-9D0A-7F1C2B8E4A63}
AppName=Folio
AppVersion={#AppVersion}
AppVerName=Folio {#AppVersion}
AppPublisher=Folio
DefaultDirName={localappdata}\Programs\Folio
DisableDirPage=auto
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\.artifacts\installer
OutputBaseFilename=Folio-{#AppVersion}-setup
SetupIconFile=..\src\Folio.Desktop\Assets\folio.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName=Folio
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "openwith"; Description: "Add Folio to ""Open with"" for PDF files"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Folio"; Filename: "{app}\{#AppExe}"
Name: "{userdesktop}\Folio"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; "Open with" only: Folio never takes over the default PDF app. Opening a PDF with Folio adds it to the library.
Root: HKCU; Subkey: "Software\Classes\Folio.PDF"; ValueType: string; ValueData: "PDF document"; Flags: uninsdeletekey; Tasks: openwith
Root: HKCU; Subkey: "Software\Classes\Folio.PDF\DefaultIcon"; ValueType: string; ValueData: "{app}\{#AppExe},0"; Tasks: openwith
Root: HKCU; Subkey: "Software\Classes\Folio.PDF\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: openwith
Root: HKCU; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "Folio.PDF"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Folio"; Flags: uninsdeletekey; Tasks: openwith
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}\SupportedTypes"; ValueType: string; ValueName: ".pdf"; ValueData: ""; Tasks: openwith

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start Folio"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Folio\WebView2"

[Code]
const
  DotNetDownload = 'https://dotnet.microsoft.com/download/dotnet/10.0';
  WebView2Download = 'https://developer.microsoft.com/microsoft-edge/webview2/';
  WebView2Client = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasDesktopRuntime10: Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 3) = '10.' then
        Result := True;
end;

function HasWebView2: Boolean;
var
  Version: String;
begin
  Result :=
    (RegQueryStringValue(HKLM32, 'SOFTWARE\' + WebView2Client, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0')) or
    (RegQueryStringValue(HKCU, WebView2Client, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0'));
end;

function AskToContinue(const Missing, Url: String): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if WizardSilent then
    Exit;
  case MsgBox(Missing + ' is not installed. Folio needs it to start.' + #13#10#13#10 +
              'Yes: open the download page, then continue setup.' + #13#10 +
              'No: continue setup without it.' + #13#10 +
              'Cancel: stop setup.', mbConfirmation, MB_YESNOCANCEL) of
    IDYES: ShellExecAsOriginalUser('open', Url, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    IDCANCEL: Result := False;
  end;
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if not HasDesktopRuntime10 then
    Result := AskToContinue('The .NET 10 Desktop Runtime (x64)', DotNetDownload);
  if Result and not HasWebView2 then
    Result := AskToContinue('The Microsoft Edge WebView2 Runtime', WebView2Download);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  LibraryDir: String;
begin
  if (CurUninstallStep <> usPostUninstall) or UninstallSilent then
    Exit;
  LibraryDir := ExpandConstant('{localappdata}\Folio');
  if DirExists(LibraryDir) and
     (MsgBox('Also delete your Folio library?' + #13#10#13#10 +
             'This removes the books Folio stores, your highlights, bookmarks, shelves and reading positions from ' + LibraryDir + '.' + #13#10 +
             'Choose No to keep them for a later installation.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    DelTree(LibraryDir, True, True, True);
end;

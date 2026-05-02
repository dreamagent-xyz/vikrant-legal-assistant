; Inno Setup script for Vikrant Legal Assistant
; Produces VikrantLegal-Setup.exe. The installer copies the app plus the
; gguf model (if it sits next to the installer) into the install dir.

#define AppName       "Vikrant Legal Assistant"
#define AppShortName  "VikrantLegal"
#define AppPublisher  "Vikrant Legal"
#define AppVersion    "1.0.0"
#define AppExe        "VikrantLegal.exe"
#define ModelFile     "vikrant-legal-assistant.gguf"

[Setup]
AppId={{6B2B0D1F-7D2B-4F7A-9F6C-77E1B9A1D2E3}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppShortName}
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=dist
OutputBaseFilename=VikrantLegal-Setup
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
PrivilegesRequired=admin
WizardStyle=modern
DisableDirPage=no
DisableProgramGroupPage=yes
SetupIconFile=Assets\icon.ico
UsePreviousAppDir=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; Published app tree
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Model file is expected to sit next to the installer. onlyifdoesntexist so a
; reinstall won't overwrite a valid model. skipifsourcedoesntexist so the
; installer still compiles on the build box (where the model is absent).
Source: "{#ModelFile}"; DestDir: "{app}"; Flags: external skipifsourcedoesntexist ignoreversion; Check: ModelBesideInstaller

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Tasks]
Name: desktopicon; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: checkedonce

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent

[Code]
function ModelBesideInstaller(): Boolean;
begin
  Result := FileExists(ExpandConstant('{src}\{#ModelFile}'));
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  SrcModel, DstModel: String;
begin
  if CurStep = ssPostInstall then
  begin
    SrcModel := ExpandConstant('{src}\{#ModelFile}');
    DstModel := ExpandConstant('{app}\{#ModelFile}');
    if FileExists(SrcModel) and (not FileExists(DstModel)) then
    begin
      FileCopy(SrcModel, DstModel, False);
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpReady then
  begin
    if not FileExists(ExpandConstant('{src}\{#ModelFile}')) then
    begin
      if MsgBox(
        'The model file ' + ExpandConstant('{#ModelFile}') + ' is NOT in the same folder as this installer.' + #13#10 + #13#10 +
        'You can still install the app, but it will not run until you download the model and place it next to VikrantLegal.exe in the install folder.' + #13#10 + #13#10 +
        'Continue anyway?', mbConfirmation, MB_YESNO) = IDNO then
      begin
        Result := False;
      end;
    end;
  end;
end;

; Gamyncs installer (Inno Setup 6)
; Build: ISCC installer\Gamyncs.iss   (after publishing to artifacts\publish)

#define AppName "Gamyncs"
#define AppVersion "1.1.3"
#define AppPublisher "Tasin"
#define AppExe "Gamyncs.exe"
#define RepoUrl "https://github.com/tasin-py/Gamyncs"
#define RuntimeUrl "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
AppId={{B6E3C1A4-5D2F-4C8E-9A7B-6F1D2E3C4B5A}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}
AppUpdatesURL={#RepoUrl}
; Per-user install by default (no admin prompt; one-click updates work silently).
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
DefaultDirName={autopf}\{#AppName}
DisableDirPage=no
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\builds\v{#AppVersion}
OutputBaseFilename=Gamyncs-Setup-{#AppVersion}
SetupIconFile=..\src\Gamyncs\Assets\gamyncs.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
; Light, flat XP-blue look to match the app (dark text on light pages).
WizardStyle=modern
WizardImageFile=wizard-100.bmp,wizard-200.bmp
WizardSmallImageFile=small-100.bmp,small-200.bmp
WizardImageStretch=no
WizardImageBackColor=$D85B0A
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Messages]
FinishedLabel=Setup has finished installing [name] on your computer.

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Sync your game saves across PCs"

[Run]
; Finish-page options: all ticked by default, each one really does what it says.
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: postinstall nowait skipifsilent
Filename: "{app}\{#AppExe}"; Parameters: "--add-desktop-shortcut"; Description: "Add {#AppName} to Desktop"; Flags: postinstall skipifsilent runhidden waituntilterminated
Filename: "{#RepoUrl}"; Description: "Open Project's GitHub Page"; Flags: postinstall shellexec skipifsilent nowait
; One-click updates run setup silently: start the app again afterwards.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WizardSilent

[UninstallRun]
; Remove game shortcuts, Gamyncs' desktop shortcut and Start with Windows (saves are kept).
Filename: "{app}\{#AppExe}"; Parameters: "--uninstall-cleanup"; Flags: runhidden waituntilterminated; RunOnceId: "GamyncsCleanup"

[UninstallDelete]
Type: files; Name: "{userdesktop}\Gamyncs.lnk"

[Code]
var
  DownloadPage: TDownloadWizardPage;

function RuntimeInstalled: Boolean;
var
  F: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), F) then
  begin
    Result := True;
    FindClose(F);
  end;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage('Getting .NET 10 Desktop Runtime',
    'Gamyncs needs Microsoft''s .NET 10 Desktop Runtime. This is a one-time download (about 55 MB).', nil);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo;
  if not RuntimeInstalled then
    Result := Result + NewLine + NewLine + 'Also needed (one-time):' + NewLine + Space +
      'Microsoft .NET 10 Desktop Runtime (downloaded from Microsoft, about 55 MB)';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Code: Integer;
  F: String;
begin
  Result := True;
  if (CurPageID <> wpReady) or RuntimeInstalled then Exit;

  DownloadPage.Clear;
  DownloadPage.Add('{#RuntimeUrl}', 'windowsdesktop-runtime-10-x64.exe', '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
    except
      if not DownloadPage.AbortedByUser then
        MsgBox('Could not download the .NET 10 Desktop Runtime:' + #13#10 + GetExceptionMessage + #13#10#13#10 +
          'Check your internet connection and try again.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  finally
    DownloadPage.Hide;
  end;

  F := ExpandConstant('{tmp}\windowsdesktop-runtime-10-x64.exe');
  WizardForm.StatusLabel.Caption := 'Installing .NET 10 Desktop Runtime...';
  // Microsoft's installer asks Windows for permission (UAC) on its own.
  if not ShellExec('', F, '/install /passive /norestart', '', SW_SHOW, ewWaitUntilTerminated, Code) then
    Code := -1;
  if not RuntimeInstalled then
  begin
    MsgBox('The .NET 10 Desktop Runtime was not installed (code ' + IntToStr(Code) + ').' + #13#10#13#10 +
      'Gamyncs cannot run without it. You can install it from' + #13#10 +
      'https://dotnet.microsoft.com/download/dotnet/10.0' + #13#10 + 'and run this setup again.', mbError, MB_OK);
    Result := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Data := ExpandConstant('{localappdata}\Gamyncs');
  if UninstallSilent or not DirExists(Data) then Exit;
  if MsgBox('Also delete Gamyncs'' data on this PC?' + #13#10#13#10 +
      'This removes the local copies of your autosaves and manual saves, and your settings.' + #13#10 +
      'Saves already synced to Google Drive stay there. Your game''s own save folder is not touched.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    DelTree(Data, True, True, True);
end;



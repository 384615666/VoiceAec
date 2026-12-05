; VoiceAec installer (per-user, no elevation required).
; Build:
;   ISCC.exe /DAppVersion=0.4.0 ^
;            "/DSourceDir=E:\obs-localvqe-windows\artifacts\VoiceAec-with-OBS-win-x64" ^
;            "/DOutputDir=E:\obs-localvqe-windows\artifacts\release" VoiceAec.iss

#ifndef AppVersion
  #define AppVersion "0.4.0"
#endif
#ifndef SourceDir
  #define SourceDir "E:\obs-localvqe-windows\artifacts\VoiceAec-with-OBS-win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif

#define AppName "VoiceAec"
#define AppPublisher "VoiceAec"
#define AppUrl "https://github.com/384615666/VoiceAec"

[Setup]
AppId={{8F3C1A7E-5B24-4D6B-9E2A-7C1D4B0F6A93}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} 安装程序
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}.0
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UsePreviousAppDir=yes
UsePreviousLanguage=yes
UsePreviousTasks=no
OutputDir={#OutputDir}
OutputBaseFilename=VoiceAec-v{#AppVersion}-setup-x64
SetupIconFile=..\assets\VoiceAec.ico
UninstallDisplayIcon={app}\VoiceAec.exe
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
WizardImageFile=installer\wizard-side-100.bmp,installer\wizard-side-125.bmp,installer\wizard-side-150.bmp,installer\wizard-side-200.bmp
WizardSmallImageFile=installer\wizard-small-100.bmp,installer\wizard-small-125.bmp,installer\wizard-small-150.bmp,installer\wizard-small-200.bmp
MinVersion=10.0
ArchitecturesAllowed=x64compatible
CloseApplications=no
RestartApplications=no
AllowNoIcons=yes
DisableWelcomePage=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "vbcable"; Description: "安装 VB-CABLE 虚拟声卡（必装，装完需重启）"; GroupDescription: "必需组件:"; Check: VbCableAvailable
Name: "lanaccess"; Description: "允许局域网访问控制面板（可选，默认关闭以避免防火墙拦截）"; GroupDescription: "可选功能:"; Flags: unchecked

[Files]
; Runtime, models, panel and the OBS plugin payload. A machine-specific
; voiceaec.json is never shipped: the app resolves devices on first launch.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "voiceaec.json,*.pdb,*.log,FIXES.md,OBS-INTEGRATION.md,RELEASE-*.md"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\VoiceAec.exe"; Parameters: "{code:LanLaunchParams}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\VoiceAec.exe"; Parameters: "{code:LanLaunchParams}"; Tasks: desktopicon

[Run]
Filename: "{app}\VoiceAec.exe"; Parameters: "{code:LanLaunchParams}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Files created at runtime inside the install directory.
Type: files; Name: "{app}\voiceaec.json"
Type: files; Name: "{app}\*.log"

[Code]
var
  VbCableRan: Boolean;
  VbCableFailed: Boolean;
  VbCableExitCode: Integer;
  VbCableNote: TNewStaticText;

procedure InitializeWizard;
begin
  VbCableNote := TNewStaticText.Create(WizardForm);
  VbCableNote.Parent := WizardForm.TasksList.Parent;
  VbCableNote.Left := WizardForm.TasksList.Left;
  VbCableNote.Width := VbCableNote.Parent.ClientWidth - VbCableNote.Left - ScaleX(12);
  VbCableNote.Height := ScaleY(66);
  VbCableNote.Top := WizardForm.TasksList.Top + WizardForm.TasksList.Height - ScaleY(82);
  VbCableNote.WordWrap := True;
  VbCableNote.Font.Color := $00746B7E;
  VbCableNote.Caption :=
    'VB-CABLE 由 VB-Audio 免费提供（donationware，欢迎赞助）。' + #13#10 +
    '来源 www.vb-cable.com；VoiceAec 仅分发未经修改的官方安装包，' + #13#10 +
    '卸载 VoiceAec 不会移除该驱动。';
end;

function VbCableAvailable: Boolean;
begin
#if FileExists(SourceDir + "\vendor\VBCABLE\VBCABLE_Setup_x64.exe")
  Result := True;
#else
  Result := False;
#endif
end;

function LanLaunchParams(Param: string): string;
begin
  if WizardIsTaskSelected('lanaccess') then
    Result := '--lan'
  else
    Result := '';
end;

function NeedRestart(): Boolean;
begin
  Result := VbCableRan;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
  begin
    if VbCableFailed then
      WizardForm.FinishedLabel.Caption :=
        'VoiceAec 已安装完成，但虚拟声卡没有安装成功（退出码 ' + IntToStr(VbCableExitCode) + '）。' + #13#10#13#10 +
        '请打开 VoiceAec，在面板顶部点「一键安装虚拟声卡」重试；仍失败可从 www.vb-cable.com 手动安装。' + #13#10#13#10 +
        '卸载：开始菜单 → VoiceAec → 卸载 VoiceAec，或 Windows「设置 → 应用」。'
    else if VbCableRan then
      WizardForm.FinishedLabel.Caption :=
        'VoiceAec 已安装完成。' + #13#10#13#10 +
        '虚拟声卡已安装，请重启电脑；重启后才能在外放的同时消除回声，并在语音软件里选中 CABLE Output。' + #13#10#13#10 +
        '卸载：开始菜单 → VoiceAec → 卸载 VoiceAec，或 Windows「设置 → 应用」。'
    else
      WizardForm.FinishedLabel.Caption :=
        'VoiceAec 已安装完成。' + #13#10#13#10 +
        '未安装虚拟声卡也能启动，但语音软件里选不到 CABLE Output；可稍后在面板顶部点「一键安装虚拟声卡」。' + #13#10#13#10 +
        '卸载：开始菜单 → VoiceAec → 卸载 VoiceAec，或 Windows「设置 → 应用」。';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  WantCable: Boolean;
  WantLan: Boolean;
  HelperPath: string;
  Helper: string;
begin
  if CurStep <> ssPostInstall then exit;

  WantCable := WizardIsTaskSelected('vbcable') and VbCableAvailable;
  WantLan := WizardIsTaskSelected('lanaccess');

  // By default VoiceAec listens on loopback only (127.0.0.1), so no elevation,
  // URL ACL, or Windows Firewall rule is needed unless the user explicitly
  // opts into VB-CABLE or LAN access.
  if (not WantCable) and (not WantLan) then exit;

  if WantCable and (not WantLan) then
  begin
    if not ShellExec('runas', ExpandConstant('{app}\vendor\VBCABLE\VBCABLE_Setup_x64.exe'),
      '-i -h', ExpandConstant('{app}\vendor\VBCABLE'),
      SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      VbCableFailed := True;
      VbCableExitCode := -1;
      if not WizardSilent then
        MsgBox('未获得管理员授权，虚拟声卡未安装。' + #13#10 +
          '可以稍后在 VoiceAec 面板点「一键安装虚拟声卡」。',
          mbInformation, MB_OK);
      exit;
    end;
    VbCableExitCode := ResultCode;
    if (ResultCode = 0) or (ResultCode = 3010) then
      VbCableRan := True
    else
    begin
      VbCableFailed := True;
      if not WizardSilent then
        MsgBox('VB-CABLE 安装程序返回代码 ' + IntToStr(ResultCode) +
          '。可以稍后在 VoiceAec 面板点「一键安装虚拟声卡」重试。', mbInformation, MB_OK);
    end;
    exit;
  end;

  // Opt-in LAN access (with optional VB-CABLE): LocalHttpServer uses a direct
  // TcpListener (not HTTP.sys), so no urlacl is needed; only add a private
  // inbound firewall rule for VoiceAec.exe.
  HelperPath := ExpandConstant('{tmp}\voiceaec-postinstall.cmd');
  Helper :=
    '@echo off' + #13#10 +
    'netsh advfirewall firewall delete rule name="VoiceAec Panel" >nul 2>&1' + #13#10 +
    'netsh advfirewall firewall add rule name="VoiceAec Panel" dir=in action=allow program="' +
      ExpandConstant('{app}\VoiceAec.exe') + '" protocol=TCP localport=8765-8774 profile=private >nul 2>&1' + #13#10;
  if WantCable then
    Helper := Helper +
      '"' + ExpandConstant('{app}\vendor\VBCABLE\VBCABLE_Setup_x64.exe') + '" -i -h' + #13#10 +
      'exit /b %errorlevel%' + #13#10
  else
    Helper := Helper + 'exit /b 0' + #13#10;

  if SaveStringToFile(HelperPath, Helper, False) then
    Log('voiceaec: helper written to ' + HelperPath)
  else
    Log('voiceaec: helper write FAILED ' + HelperPath);

  if not ShellExec('runas', ExpandConstant('{cmd}'),
    '/c "' + HelperPath + '"', ExpandConstant('{tmp}'),
    SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    if WantCable then
    begin
      VbCableFailed := True;
      VbCableExitCode := -1;
    end;
    if not WizardSilent then
      MsgBox('未获得管理员授权：局域网访问未开启。' + #13#10 +
        '如需安装虚拟声卡，可稍后在 VoiceAec 面板点「一键安装虚拟声卡」。',
        mbInformation, MB_OK);
    Log('voiceaec: ShellExec(runas) failed');
    exit;
  end;
  Log('voiceaec: helper exit code ' + IntToStr(ResultCode));
  if WantCable then
  begin
    VbCableExitCode := ResultCode;
    if (ResultCode = 0) or (ResultCode = 3010) then
      VbCableRan := True
    else
    begin
      VbCableFailed := True;
      if not WizardSilent then
        MsgBox('VB-CABLE 安装程序返回代码 ' + IntToStr(ResultCode) +
          '。可以稍后在 VoiceAec 面板点「一键安装虚拟声卡」重试。', mbInformation, MB_OK);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  // An update must not fail on a running instance; closing it is safe because
  // all settings are flushed when they change and audio is stateless.
  Exec(ExpandConstant('{cmd}'), '/c taskkill /IM VoiceAec.exe /T /F >nul 2>&1', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

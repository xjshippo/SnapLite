[Setup]
AppId=SnapLite.xjshippo
AppName=轻截 SnapLite
AppVersion=1.1.2
AppPublisher=xjshippo
AppPublisherURL=https://github.com/xjshippo/SnapLite
DefaultDirName={localappdata}\Programs\SnapLite
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
WizardStyle=modern
AppMutex=Local\SnapLite.Tray.83B7BC2A
SetupIconFile=obj\SnapLite.ico
UninstallDisplayIcon={app}\SnapLite.exe
OutputDir=obj\packages
OutputBaseFilename=SnapLite-1.1.2-win-x64-Setup
SolidCompression=yes
[Files]
Source: "obj\release\SnapLite.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "obj\release\SnapLite.Editor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"
[Tasks]
Name: desktop; Description: "创建桌面快捷方式"; Flags: unchecked
[Icons]
Name: "{userprograms}\轻截 SnapLite"; Filename: "{app}\SnapLite.exe"
Name: "{userdesktop}\轻截 SnapLite"; Filename: "{app}\SnapLite.exe"; Tasks: desktop
[Run]
Filename: "{app}\SnapLite.exe"; Description: "启动轻截 SnapLite"; Flags: nowait postinstall skipifsilent
[Messages]
SetupWindowTitle=安装 %1
ButtonInstall=安装(&I)
ButtonCancel=取消
ButtonFinish=完成(&F)
WizardSelectTasks=安装选项
SelectTasksDesc=将为当前用户安装轻截，并创建开始菜单快捷方式。
SelectTasksLabel2=点击「安装」继续。
WizardInstalling=正在安装
InstallingLabel=正在安装 [name]，请稍候。
StatusExtractFiles=正在解压文件…
FinishedHeadingLabel=轻截 SnapLite 安装完成
FinishedLabel=启动后按 Alt+A 截图。可在系统托盘中更改快捷键。
ClickFinish=点击「完成」退出安装程序。
SetupAppRunningError=请先从系统托盘退出 %1，然后继续安装。
UninstallAppRunningError=请先从系统托盘退出 %1，然后继续卸载。
ConfirmUninstall=确定卸载 %1 吗？截图和个人设置将保留。
UninstalledAll=已卸载 %1。
[Code]
function InitializeSetup(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM32, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 528040);
  if not Result then
    SuppressibleMsgBox('请先安装 .NET Framework 4.8 或更高版本。', mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Value: String;
  Key: String;
begin
  Key := 'Software\Microsoft\Windows\CurrentVersion\Run';
  if Step = usPostUninstall then
    if RegQueryStringValue(HKCU, Key, 'SnapLite', Value) then
      if CompareText(Value, ExpandConstant('"{app}\SnapLite.exe"')) = 0 then
        RegDeleteValue(HKCU, Key, 'SnapLite');
end;

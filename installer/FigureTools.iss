#define Product "指尖工具"
[Setup]
AppId=FigureTools.Desktop
AppName={#Product}
AppVersion={#AppVersionNumber}
AppPublisher=NnCoder
AppSupportURL=https://github.com/NnCoder/figure-tools/issues
DefaultDirName={localappdata}\Programs\FigureTools
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Installation checks the mutex separately so uninstall can request a graceful exit.
CloseApplications=no
UninstallDisplayIcon={app}\FigureTools.exe
SetupIconFile=..\Assets\FigureTools.ico
OutputDir=..\releases
OutputBaseFilename=FigureTools-{#AppVersionNumber}-win-x64-setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
DisableDirPage=no

[Languages]
Name: "zhcn"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=安装 %1
WizardSelectDir=选择安装位置
SelectDirDesc=你希望将 [name] 安装在哪里？
SelectDirLabel3=程序将安装到以下文件夹。
SelectDirBrowseLabel=点击“下一步”继续，或点击“浏览”选择其他目录。
ButtonBrowse=浏览(&B)...
ButtonNext=下一步(&N) >
ButtonBack=< 上一步(&B)
ButtonCancel=取消
ButtonInstall=安装(&I)
ButtonFinish=完成(&F)
WizardSelectTasks=选择附加任务
SelectTasksDesc=选择安装时需要执行的操作。
SelectTasksLabel2=选择附加任务，然后点击“下一步”。
WizardReady=准备安装
ReadyLabel1=现在可以安装 [name]。
ReadyLabel2a=点击“安装”继续，或点击“上一步”更改设置。
ReadyMemoDir=安装位置
ReadyMemoTasks=附加任务
WizardInstalling=正在安装
InstallingLabel=正在安装 [name]，请稍候。
FinishedHeadingLabel=[name] 安装完成
FinishedLabelNoIcons=已在此电脑上安装 [name]。
FinishedLabel=[name] 已安装完成，可以通过开始菜单启动。
ClickFinish=点击“完成”退出安装向导。
SetupAppRunningError=请先从系统托盘退出指尖工具，再继续安装。
ConfirmUninstall=确认卸载 %1 吗？卸载将自动退出当前安装目录中的程序，请先保存工具中的输入。

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\{#Product}"; Filename: "{app}\FigureTools.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\{#Product}"; Filename: "{app}\FigureTools.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\FigureTools.exe"; Description: "启动指尖工具"; Flags: nowait postinstall skipifsilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := not CheckForMutexes('FigureTools.Desktop');
  if not Result then
    SuppressibleMsgBox('请先从系统托盘退出指尖工具，再继续安装。', mbError, MB_OK, IDOK);
end;

procedure CloseInstalledApp;
var
  Exe: String;
  ResultCode: Integer;
begin
  Exe := ExpandConstant('{app}\FigureTools.exe');
  if not FileExists(Exe) then Exit;
  repeat
    if Exec(Exe, '--exit-for-uninstall', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      if ResultCode = 0 then Exit;
    if SuppressibleMsgBox('未能自动退出指尖工具，请从托盘退出后重试。', mbError, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then
      Abort;
  until False;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Link: String;
  Shell, Shortcut: Variant;
begin
  if CurUninstallStep = usUninstall then begin
    CloseInstalledApp;
    Link := ExpandConstant('{userstartup}\FigureTools.lnk');
    if FileExists(Link) then begin
      try
        Shell := CreateOleObject('WScript.Shell');
        Shortcut := Shell.CreateShortcut(Link);
        if CompareText(Shortcut.TargetPath, ExpandConstant('{app}\FigureTools.exe')) = 0 then
          DeleteFile(Link);
      except
        Log(GetExceptionMessage);
      end;
    end;
  end;
end;


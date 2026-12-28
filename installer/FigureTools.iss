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
AppMutex=FigureTools.Desktop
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
UninstallAppRunningError=请先从系统托盘退出指尖工具，再继续卸载。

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
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Link: String;
  Shell, Shortcut: Variant;
begin
  if CurUninstallStep = usUninstall then begin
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


; 产品资源管理安装脚本，打包当前 Release 输出并按需安装 .NET 运行时。
#define MyAppName "产品资源管理"
#define MyAppVersion "1.0.0"
#define ClientExeName "ProductResource.Client.exe"
#define ServerExeName "ProductResource.Server.exe"
#define RuntimeInstallerDir "D:\工作文件\04-开发与程序\开发资源\依赖"
#define DesktopRuntimeInstaller "windowsdesktop-runtime-10.0.10-win-x64.exe"
#define AspNetRuntimeInstaller "aspnetcore-runtime-10.0.10-win-x64.exe"

[Setup]
AppId={{7583A20C-1A3A-48E9-9B02-1742555EECaf}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
DefaultDirName={autopf}\ProductResourceManagement
DefaultGroupName={#MyAppName}
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\Client\{#ClientExeName}
SetupIconFile=ProductResource.Client\Assets\ProductResource.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
OutputDir=artifacts\installer
OutputBaseFilename=ProductResourceManagement-Setup-{#MyAppVersion}-win-x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建客户端桌面快捷方式"; GroupDescription: "附加快捷方式:"; Flags: unchecked
Name: "launchserver"; Description: "安装完成后启动服务端配置"; GroupDescription: "安装完成后:"; Flags: unchecked

[Files]
Source: "ProductResource.Client\bin\Release\net10.0-windows\*"; DestDir: "{app}\Client"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
Source: "ProductResource.Server\bin\Release\net10.0-windows\*"; DestDir: "{app}\Server"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
Source: "{#RuntimeInstallerDir}\{#DesktopRuntimeInstaller}"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "{#RuntimeInstallerDir}\{#AspNetRuntimeInstaller}"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\{#MyAppName}\产品客户端"; Filename: "{app}\Client\{#ClientExeName}"
Name: "{autoprograms}\{#MyAppName}\服务端配置"; Filename: "{app}\Server\{#ServerExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\Client\{#ClientExeName}"; Tasks: desktopicon

[Run]
Filename: "{tmp}\{#DesktopRuntimeInstaller}"; Parameters: "/install /quiet /norestart"; StatusMsg: "正在安装 .NET Windows Desktop Runtime..."; Flags: waituntilterminated runhidden; Check: NeedWindowsDesktopRuntime
Filename: "{tmp}\{#AspNetRuntimeInstaller}"; Parameters: "/install /quiet /norestart"; StatusMsg: "正在安装 ASP.NET Core Runtime..."; Flags: waituntilterminated runhidden; Check: NeedAspNetCoreRuntime
Filename: "{app}\Server\{#ServerExeName}"; Description: "安装完成后启动服务端配置"; Flags: postinstall nowait skipifsilent; Tasks: launchserver

[Code]
function IsDotNetRuntimeInstalled(const FrameworkName: String): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{autopf}\dotnet\shared\' + FrameworkName + '\10.0.*'), FindRec) then
  begin
    try
      Result := (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0;
    finally
      FindClose(FindRec);
    end;
  end;
end;

function NeedWindowsDesktopRuntime(): Boolean;
begin
  Result := not IsDotNetRuntimeInstalled('Microsoft.WindowsDesktop.App');
end;

function NeedAspNetCoreRuntime(): Boolean;
begin
  Result := not IsDotNetRuntimeInstalled('Microsoft.AspNetCore.App');
end;

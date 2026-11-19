; 独立服务端更新包。服务端 API 停止后替换服务端文件，再由管理员重新启动。
#define ProductVersion "1.0.0"
#define ProductDir "D:\demo\企业内部产品资源管理"
#define ServerExeName "ProductResource.Server.exe"
[Setup]
AppId={{A60E85F0-62C2-4D30-8A87-9F40D067C202}
AppName=产品资源管理服务端
AppVersion={#ProductVersion}
DefaultDirName={autopf}\ProductResourceManagement\Server
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#ProductDir}\artifacts\updates
OutputBaseFilename=ProductResourceServer-{#ProductVersion}-win-x64
SetupIconFile={#ProductDir}\ProductResource.Server\Assets\ProductResource.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
[Files]
Source: "{#ProductDir}\ProductResource.Server\bin\Release\net10.0-windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

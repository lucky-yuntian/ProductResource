; 独立客户端更新包。发布前设置此版本号，并完成 Client Release 构建。
#define ProductVersion "1.0.0"
#define ProductDir "D:\demo\企业内部产品资源管理"
#define ClientExeName "ProductResource.Client.exe"
[Setup]
AppId={{7F03B88D-57E3-4B1D-9125-4B1DABF1C101}
AppName=产品资源管理客户端
AppVersion={#ProductVersion}
DefaultDirName={autopf}\ProductResourceManagement\Client
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#ProductDir}\artifacts\updates
OutputBaseFilename=ProductResourceClient-{#ProductVersion}-win-x64
SetupIconFile={#ProductDir}\ProductResource.Client\Assets\ProductResource.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
[Files]
Source: "{#ProductDir}\ProductResource.Client\bin\Release\net10.0-windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

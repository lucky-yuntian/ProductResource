# 企业产品资源管理 MVP

内网 Windows 桌面系统，由 WPF 客户端、WPF 服务端/API 和共享 DTO 项目组成。SQL Server 保存产品与查询历史；服务端 Windows 账户通过 SMB 访问图片 NAS。

## 运行

需要 .NET 10 SDK、Windows Desktop Runtime 10 和可访问的 SQL Server。打开 `ProductResourceManagement.slnx` 后构建：

```powershell
dotnet build .\ProductResourceManagement.slnx -c Debug
```

先运行 `ProductResource.Server`。设置 SQL Server 实例、数据库名、数据库账号（留空则使用 Windows 集成认证）、监听地址和 NAS 共享路径，点击“初始化数据库并创建管理员”，再点击“保存配置并启动 API”。首次初始化默认账号为 `admin`，密码为 `admin123456`；已有 `admin` 时保留原密码并确保其管理员身份。数据库需允许该账号创建数据库和表；初始化采用增量方式补建缺失对象，不删除业务数据。

在其他电脑运行 `ProductResource.Client`，登录页填写服务端局域网地址，例如 `http://192.168.1.20:8000`。服务端电脑的防火墙需允许该 TCP 端口。服务端窗口关闭后 API 停止。

## 功能

- 账号密码登录；普通员工默认只有产品搜索权限，管理员可授予产品档案、分类档案模块权限。用户可修改本人密码，管理员可重置其他用户密码；内置 `admin` 不可停用或撤销管理员权限。
- 产品档案维护产品和多张 NAS 图片/图片 URL；产品搜索按名称或 OE 号片段分页，详情区显示大图、多图缩略图及产品信息。
- 分类档案维护品牌、分类和自定义文本/下拉字段；下拉字段可维护选项。
- OE 号统一全角字符、大小写、空格及破折号，保存原始写法并生成紧凑键。产品搜索用紧凑键片段匹配，批量查询用标准化后完整编号精确匹配。
- 批量 OE 查询及产品导入 API、数据库表和历史数据保留，客户端暂不显示入口。

导入表格首行需包含 `SKU` 和 `产品名称` 列，可带 `品牌`、`类别`、`描述`、`OE` 列；一行多个 OE 使用分号分隔。批量查询表格需包含 `OE`、`OE号` 或 `OE号码` 列；如果没有识别到表头则读取第一列。

## 验证

```powershell
dotnet test .\ProductResourceManagement.slnx -c Debug
```

测试覆盖 OE 号规范化和密码哈希校验。完整数据库验收需另行准备 SQL Server 与可写的 NAS 共享。

## 独立更新包

客户端与服务端分别向 `https://update.yuntan.top` 查询更新，ApplicationId 和独立版本号集中定义在 `ProductResource.Contracts/UpdateProtocol.cs`，分别为 `ClientId`/`ClientVersion` 和 `ServerId`/`ServerVersion`。更新中心发布的包类型需为 `windows-setup-exe`，包文件应由更新中心签名。

完成 Release 构建后，分别编译 `ProductResourceClient.Update.iss` 和 `ProductResourceServer.Update.iss`，生成到 `artifacts/updates`。每次发布需将对应端在 `UpdateProtocol.cs` 中的版本及安装脚本中的 `ProductVersion` 保持一致；两个端可独立发布。服务端更新需要先退出服务端程序以停止 API，再运行安装包并重新启动服务端。

# 企业产品资源管理 MVP

内网 Windows 桌面系统，由 WPF 客户端、WPF 服务端/API 和共享 DTO 项目组成。SQL Server 保存产品与查询历史；服务端 Windows 账户通过 SMB 访问图片 NAS。

## 运行

需要 .NET 10 SDK、Windows Desktop Runtime 10 和可访问的 SQL Server。打开 `ProductResourceManagement.slnx` 后构建：

```powershell
dotnet build .\ProductResourceManagement.slnx -c Debug
```

先运行 `ProductResource.Server`。设置 SQL Server 实例、数据库名、数据库账号（留空则使用 Windows 集成认证）、监听地址和 NAS 共享路径，填写首次管理员账号/密码，点击“初始化数据库并创建管理员”，再点击“保存配置并启动 API”。数据库需允许该账号创建数据库和表；初始化采用只补缺失对象的方式。

在其他电脑运行 `ProductResource.Client`，登录页填写服务端局域网地址，例如 `http://192.168.1.20:8000`。服务端电脑的防火墙需允许该 TCP 端口。服务端窗口关闭后 API 停止。

## 功能

- 账号密码登录；管理员可创建普通员工或管理员账号，并维护品牌/类别字典。
- 产品新增、编辑、停用/重新启用，名称或 OE 号片段搜索及分页；产品可关联多个 OE、NAS 图片和外部图片 URL。
- OE 号统一全角字符、大小写、空格及破折号，保存原始写法并生成紧凑键。产品搜索用紧凑键片段匹配，批量查询用标准化后完整编号精确匹配。
- 批量 OE 查询接受 XLSX/CSV，保存历史和候选产品快照，支持导出 XLSX；产品导入接受 XLSX/CSV，新增模式下逐行提交并返回可保存的错误明细 CSV。

导入表格首行需包含 `SKU` 和 `产品名称` 列，可带 `品牌`、`类别`、`描述`、`OE` 列；一行多个 OE 使用分号分隔。批量查询表格需包含 `OE`、`OE号` 或 `OE号码` 列；如果没有识别到表头则读取第一列。

## 验证

```powershell
dotnet test .\ProductResourceManagement.slnx -c Debug
```

测试覆盖 OE 号规范化和密码哈希校验。完整数据库验收需另行准备 SQL Server 与可写的 NAS 共享。

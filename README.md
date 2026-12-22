# JetBrains License Server

JetBrains 系列产品许可证服务器（.NET 10 / ASP.NET Core 10 + Blazor Web App），由原 Java 17 / Spring Boot 版重构为无窗口的 Windows 服务应用。

- 保留原版除 JRebel 外的全部 HTTP 功能、协议与 `external/` 数据兼容，旧激活码与既有密钥可继续使用。
- 默认监听 `http://0.0.0.0:10768`，自带 Web 管理界面（首页、产品、插件）与可控的深浅主题。
- **不包含 JRebel 相关功能**：`/guid`、`/jrebel/*`、`/agent/leases*` 均未实现（返回 404）。

## 功能特性

- 许可证服务器协议：`/rpc` 四个端点返回带 SHA1withRSA 签名的 XML 响应，兼容 JetBrains 客户端激活与续期流程。
- 激活码生成：按产品 / 插件生成 SHA1withRSA 签名激活码（Web 页面与 HTTP 接口均可用）。
- 证书体系：首次启动自动生成 RSA 4096 密钥与证书链（`external/certificate/`），与既有文件格式一致。
- 产品与插件数据：内置 20 条产品、1009 条插件种子；插件列表在启动时后台刷新一次（不再定时刷新）。
- ja-netfilter 工具包：自动生成 `power.conf` / `xbase64.conf` 并重新打包，经 `/ja-netfilter` 下载。
- Web 界面：首页（当前配置、下载、激活方式）、产品页、插件页；本地字体与资源，无任何外部 CDN 引用。
- 部署形态：Windows 服务（`--install` / `--uninstall` 命令）或控制台直接运行；日志默认写入 `logs/`（按天滚动、保留 30 天），可通过 `Logs:Enabled=false` 关闭全部日志输出。

## 环境要求

- Windows win-x64（Windows 10 / 11 或 Windows Server）。
- 构建与测试需要 .NET SDK 10 及以上；发布产物为自包含，运行无需安装 .NET 运行时。

## 构建与测试

```powershell
dotnet build JetBrainsLicenseServer.sln
dotnet test JetBrainsLicenseServer.sln
```

- 构建启用 `TreatWarningsAsErrors`，要求 0 警告、0 错误。
- 测试为 xUnit（单元 + `WebApplicationFactory` 集成测试），要求全绿。

## 发布

```powershell
dotnet publish src/JetBrainsLicenseServer.Web -c Release -r win-x64 --self-contained true -o publish
```

- 产物位于 `publish/`（已列入 `.gitignore`，不提交入库），包含 `JetBrainsLicenseServer.exe`、运行库、`Seed/`、`wwwroot/` 等。
- 发布目录可直接整体复制到目标机器运行。

## 运行

### 控制台模式

```powershell
cd publish
.\JetBrainsLicenseServer.exe
```

- 程序以自身所在目录为内容根目录，可在任意工作目录启动（无需先 `cd publish`；`appsettings.json`、`wwwroot/`、`external/`、`logs/`、`Seed/` 均相对 exe 目录解析）。

临时改端口可追加配置参数：

```powershell
.\JetBrainsLicenseServer.exe --Kestrel:Endpoints:Http:Url=http://127.0.0.1:18082
```

启动后访问 `http://localhost:10768`（或实际配置的地址与端口）。

### Windows 服务

以下命令需以管理员身份打开 PowerShell 或命令提示符，并在 `JetBrainsLicenseServer.exe` 所在目录执行：

```powershell
# 安装服务（创建为自动启动，服务名 JetBrainsLicenseServer）
.\JetBrainsLicenseServer.exe --install

# 启动 / 停止
sc start JetBrainsLicenseServer
sc stop JetBrainsLicenseServer

# 卸载服务（停止并删除）
.\JetBrainsLicenseServer.exe --uninstall
```

- 服务名：`JetBrainsLicenseServer`；显示名：`JetBrains License Server`。
- 服务运行时的内容根目录为 exe 所在目录（与控制台模式一致，`external/`、`logs/`、`Seed/` 均相对 exe 目录解析）。
- `--install` 在服务已存在时给出提示并返回成功（不重复创建）；`--uninstall` 在服务不存在时同样给出提示并返回成功；非管理员执行会给出明确错误提示。

### 日志

- 默认启用日志：输出到控制台，并写入 `exe目录/logs/JetBrainsLicenseServer-*.log`（按天滚动，保留 30 天）。
- 将 `Logs:Enabled` 设为 `false`（或环境变量 `Logs__Enabled=false`、命令行 `--Logs:Enabled=false`）可关闭全部日志输出（控制台、文件与 Windows 服务事件日志），此时不会创建 `logs/` 目录。

## 配置

`appsettings.json` 与 exe 位于同一目录：

```json
{
  "Kestrel": { "Endpoints": { "Http": { "Url": "http://0.0.0.0:10768" } } },
  "XBase64": { "Domain": "BlueSky.cc" },
  "Plugins": { "RefreshEnabled": true, "PageSize": 20, "ThreadCount": 5, "TimeoutMs": 30000 },
  "Storage": { "ExternalRoot": "", "SeedRoot": "" },
  "Logs": { "Enabled": true },
  "AllowedHosts": "*"
}
```

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `Kestrel:Endpoints:Http:Url` | `http://0.0.0.0:10768` | 监听地址与端口；改 `appsettings.json`，或用命令行 `--Kestrel:Endpoints:Http:Url=http://127.0.0.1:18082` 临时覆盖 |
| `XBase64:Domain` | `BlueSky.cc` | 写入 ja-netfilter 的 `xbase64.conf` 的域名；环境变量 `XBASE64_DOMAIN` 优先覆盖 |
| `Plugins:RefreshEnabled` | `true` | 是否启用启动时的后台插件列表刷新（刷新一次，不再定时） |
| `Plugins:PageSize` | `20` | 拉取插件列表的分页大小 |
| `Plugins:ThreadCount` | `5` | 拉取插件详情的并发数 |
| `Plugins:TimeoutMs` | `30000` | 插件接口请求超时（毫秒） |
| `Storage:ExternalRoot` | 空 → `exe目录/external` | 数据与证书目录；可填绝对路径指向已有 `external/` |
| `Storage:SeedRoot` | 空 → `exe目录/Seed` | 内置种子目录（随发布复制） |
| `Logs:Enabled` | `true` | 是否输出日志；`false` 关闭全部日志输出（控制台、文件与 Windows 服务事件日志）且不创建 `logs/` 目录 |
| `AllowedHosts` | `*` | 允许的 Host 头 |

环境变量覆盖示例（`XBASE64_DOMAIN` 优先于 `appsettings.json` 中的 `XBase64:Domain`）：

```powershell
$env:XBASE64_DOMAIN = "example.com"
.\JetBrainsLicenseServer.exe
```

配置优先级遵循 .NET 标准：命令行参数 > 环境变量 > `appsettings.json`。`XBASE64_DOMAIN` 是原版兼容的专用覆盖变量，设置后优先于 `XBase64:Domain`；其余配置项也可用环境变量（层级以 `__` 分隔，如 `Kestrel__Endpoints__Http__Url`）或命令行参数覆盖。

## external/ 目录与迁移

程序运行所需的数据、密钥与工具包都放在 `external/`（默认与 exe 同级）：

```text
external/
├─ data/product.json                       # 产品列表
├─ data/plugin.json                        # 插件列表缓存
├─ certificate/code-root.key               # 根证书（种子）
├─ certificate/server-root.key             # 根证书（种子）
├─ certificate/private.key                 # 运行时生成（RSA 4096）
├─ certificate/public.key                  # 运行时生成
├─ certificate/code-ca.crt                 # 运行时生成
├─ certificate/server-ca.crt               # 运行时生成
├─ certificate/server-child-ca.crt         # 运行时生成
└─ agent/ja-netfilter.zip                  # 打包后的工具包（含运行时改写）
```

- 种子补齐：首次启动时把 `Seed/` 中缺失的文件（`data/product.json`、`data/plugin.json`、`certificate/code-root.key`、`certificate/server-root.key`、`agent/ja-netfilter.zip`）复制到 `external/`；**已存在的文件不覆盖**，不会被种子改写。
- 证书生成：启动时若 `private.key` / `public.key` / `code-ca.crt` / `server-ca.crt` / `server-child-ca.crt` 任一缺失，则整套重新生成（与原 Java 版行为一致）。
- ja-netfilter：启动时若缺少解压目录或配置未初始化，会解压并生成 `config/power.conf`、`config/xbase64.conf`，再重新打包 `agent/ja-netfilter.zip`。
- 日志：默认写入 `exe目录/logs/JetBrainsLicenseServer-*.log`，按天滚动，保留 30 天；`Logs:Enabled=false` 时关闭全部日志输出且不创建 `logs/` 目录。

从原 Java 版迁移：

1. 停止旧服务 / 进程。
2. 将发布产物放到原 Java 版所在目录（`JetBrainsLicenseServer.exe` 与既有 `external/` 同级），不要删除或覆盖 `external/`。
3. 启动服务或直接运行 exe，程序直接复用既有 `external/`（含已生成的证书与密钥，旧激活码继续有效）。
4. 若部署到其他目录，在 `appsettings.json` 设置 `Storage:ExternalRoot` 为原 `external/` 的绝对路径即可。

升级：停止服务，覆盖发布文件（保留 `external/` 与 `logs/`），再启动服务。

## 端点清单

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET / POST | `/rpc/obtainTicket.action` | 获取租约票据；参数 `hostName`、`machineId`、`salt`（query 或表单） |
| GET / POST | `/rpc/ping.action` | 心跳检测；同上参数 |
| GET / POST | `/rpc/prolongTicket.action` | 续期票据；同上参数 |
| GET / POST | `/rpc/releaseTicket.action` | 释放票据；同上参数 |
| GET | `/license-code/generate` | 生成激活码；query `productCode`（可选）、`licenseeName`、`assigneeName`、`expiryDate`（`yyyy-MM-dd`） |
| POST | `/license-code/generate` | 生成激活码；JSON body `{ "licenseName", "assigneeName", "expiryDate", "productCode"? }` |
| GET | `/api/generateLicense` | 同 GET `/license-code/generate` |
| GET | `/api/generatePluginLicense` | 生成插件激活码；query `pluginId`、`licenseeName`、`assigneeName`、`expiryDate` |
| GET | `/api/products` | 产品列表（JSON） |
| GET | `/api/plugins` | 插件列表（JSON） |
| GET | `/api/downloadAgent` | 302 跳转到 `/ja-netfilter` |
| GET | `/ja-netfilter` | 下载 `ja-netfilter.zip`（`Content-Disposition: attachment; filename=ja-netfilter.zip`） |
| GET | `/`、`/products`、`/plugins` | Web 界面页面 |

说明：

- `/rpc/*` 响应为 `text/xml; charset=UTF-8`，正文是带 `<!-- SHA1withRSA-... -->` 签名注释的 XML。
- `/license-code/generate`、`/api/generateLicense`、`/api/generatePluginLicense` 成功响应为 `text/plain; charset=UTF-8` 的激活码文本；必填参数缺失或 `expiryDate` 非 `yyyy-MM-dd` 返回 400 及文本错误说明。
- `productCode` 为空时按全部产品与插件的产品代码合并生成。
- 已移除 JRebel 接口：`/guid`、`/jrebel/leases`、`/jrebel/leases/1`、`/jrebel/validate-connection`、`/agent/leases`、`/agent/leases/1` 均返回 404。
- CORS 全开（任意来源、任意方法、任意请求头）。

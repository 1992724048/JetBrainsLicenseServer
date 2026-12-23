# JetBrains License Server

ReSharper 及其他 IDE 破解工具: [github](https://github.com/1992724048/JetBrainsShellPatch/tree/master) \
如何使用请查看：[blog](https://issuimo.com/2026/10/27/resharper-patch/)

---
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
- 部署形态：单文件自解压发布（脚本一键产出单个 `JetBrainsLicenseServer.exe`，内嵌网页资源、种子与默认配置，首次运行自动解压）；支持 Windows 服务（`--install` / `--uninstall` 命令）或控制台直接运行；日志默认写入 `logs/`（按天滚动、保留 30 天），可通过 `Logs:Enabled=false` 关闭全部日志输出。

## 环境要求

- Windows win-x64（Windows 10 / 11 或 Windows Server）。
- 构建、测试与发布需要 .NET SDK 10 及以上；发布产物为框架依赖单文件 exe，运行机器需安装 .NET 10 运行时（ASP.NET Core Runtime 10，或 .NET SDK 10）。

## 构建与测试

```powershell
dotnet build JetBrainsLicenseServer.sln
dotnet test JetBrainsLicenseServer.sln
```

- 构建启用 `TreatWarningsAsErrors`，要求 0 警告、0 错误。
- 测试为 xUnit（单元 + `WebApplicationFactory` 集成测试），是交付门禁，要求全绿。
- 前端互操作脚本另有 node 测试（环境有 node 时运行，要求全绿）：`node --test tests/js/interop.test.mjs`。

## 发布

在仓库根目录执行一键脚本，产出单个 exe：

```powershell
pwsh -File scripts\publish-singlefile.ps1
```

- 产物为 `publish/JetBrainsLicenseServer.exe`（`publish/` 已列入 `.gitignore`，不提交入库），目录内只有这一个文件；脚本结束前会清理非 exe 残留并断言只含该 exe。
- 脚本采用两段式发布：先做一次框架依赖发布到 `.temp/singlefile-stage/`，把 `wwwroot/**`、静态资源清单 `JetBrainsLicenseServer.staticwebassets.endpoints.json`、`appsettings.json`、`Seed/**` 打包为 `.temp/singlefile-payload.zip`；再以 `PublishSingleFile=true` 并把该 zip 内嵌进程序集重新发布。
- 可选参数 `-OutputDir <目录>` 指定输出目录（默认 `publish`，相对仓库根目录解析）。
- 发布机器需 .NET SDK 10；目标机器只需该 exe 与已安装的 .NET 10 运行时，单文件复制即可运行。

## 运行

### 控制台模式

```powershell
cd publish
.\JetBrainsLicenseServer.exe
```

- 程序以自身所在目录为内容根目录，可在任意工作目录启动（无需先 `cd publish`；`appsettings.json`、`wwwroot/`、`external/`、`logs/`、`Seed/` 均相对 exe 目录解析）。

**首次运行说明（自解压）**：单文件 exe 内嵌了网页资源（`wwwroot/`）、静态资源清单、`Seed/` 与默认 `appsettings.json`。首次运行（或升级换用新版 exe 后的首次运行）会把它们解压到 exe 所在目录，并写入 `payload.stamp`（记录内嵌内容的 SHA-256）。之后每次启动校验 `payload.stamp` 与静态资源清单存在且一致即跳过解压、不重复写盘；升级后内容哈希变化时会清理旧 `wwwroot/` 并重新解压；目录中已存在的 `appsettings.json` 不会被覆盖（保留用户修改）。解压失败时程序在控制台报错并以非零退出码结束。Windows 服务模式首次启动同样会自动解压。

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

`appsettings.json` 与 exe 位于同一目录（首次运行自动解压出默认配置；文件已存在时升级不覆盖）：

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

升级：停止服务，用新版 `JetBrainsLicenseServer.exe` 替换旧 exe（保留既有 `external/`、`logs/`、`appsettings.json`），再启动服务；首次启动会自动清理旧 `wwwroot/` 并重新解压新版内嵌资源。

## 端点清单

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| 任意 HTTP 方法 | `/rpc/obtainTicket.action` | 获取租约票据；参数 `hostName`、`machineId`、`salt`（query 或表单） |
| 任意 HTTP 方法 | `/rpc/ping.action` | 心跳检测；同上参数 |
| 任意 HTTP 方法 | `/rpc/prolongTicket.action` | 续期票据；同上参数 |
| 任意 HTTP 方法 | `/rpc/releaseTicket.action` | 释放票据；同上参数 |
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
- `/rpc/*` 四个端点不限 HTTP 方法（路由未限定方法，GET / POST 等任意 HTTP 方法均可）；参数经 query 或表单提交。
- `/license-code/generate`、`/api/generateLicense`、`/api/generatePluginLicense` 成功响应为 `text/plain; charset=UTF-8` 的激活码文本；必填参数缺失或 `expiryDate` 非 `yyyy-MM-dd` 返回 400 及文本错误说明。
- `/license-code/generate` 的 GET 与 POST 字段命名不同：GET 用 query `licenseeName`，POST 的 JSON 字段为 `licenseName`（两者均指许可证名称；`assigneeName`、`expiryDate`、`productCode` 两者一致）；`/api/generateLicense`、`/api/generatePluginLicense` 等 GET 接口同样使用 `licenseeName`。
- `productCode` 为空时按全部产品与插件的产品代码合并生成。
- 已移除 JRebel 接口：`/guid`、`/jrebel/leases`、`/jrebel/leases/1`、`/jrebel/validate-connection`、`/agent/leases`、`/agent/leases/1` 均返回 404。
- CORS 全开（任意来源、任意方法、任意请求头）。

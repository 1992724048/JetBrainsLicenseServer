# AGENTS.md

本文件是项目的活文档：源码树、构建、测试、架构、约定等变更后须同步更新，并与代码改动用同一个提交。

## Overview

JetBrains License Server 的 C# / ASP.NET Core 重构（原 Java 17 / Spring Boot 4 版本迁移）。目标为无窗口的 Windows 服务应用：

- 保留除 JRebel 外的全部 HTTP 功能、协议与既有 `external/` 数据兼容。
- WebUI 使用 Blazor Web App（Interactive Server），按 Bun 当前线上新版风格重做。
- 默认监听 `0.0.0.0:10768`；不实现 JRebel（`/guid`、`/jrebel/*`、`/agent/leases*`），不做登录 / 数据库 / i18n / Linux / Docker。

## Architecture

- `JetBrainsLicenseServer.Core`：类库（net10.0），领域逻辑（激活码、证书、XML 协议、产品 / 插件数据、ja-netfilter、存储路径），**不依赖 ASP.NET Core**。
- `JetBrainsLicenseServer.Web`：ASP.NET Core 主机 + Blazor 交互式服务端组件 + MVC 控制器。`AssemblyName=JetBrainsLicenseServer`、`RootNamespace=JetBrainsLicenseServer.Web`；`Program` 为 `public partial class Program`（供 `WebApplicationFactory` 集成测试）。
- `JetBrainsLicenseServer.Tests`：xUnit 测试工程（引用 Core 与 Web）。
- Web 宿主（`Program.cs`）：支持 Windows 服务与直接运行（ContentRoot 固定为 `AppContext.BaseDirectory`，任意工作目录启动均可）；支持 `--install` / `--uninstall` 服务安装与卸载命令（`WindowsServiceInstaller`，早于 Web 宿主构建执行并返回退出码：需管理员权限，经 `sc.exe` 创建 / 停止并删除，已存在或不存在时给出幂等提示）；Serilog 写控制台与 `logs/JetBrainsLicenseServer-*.log`（按天滚动、保留 30 天）；配置节 `Kestrel` / `XBase64` / `Plugins` / `Storage`（`StoragePathResolver` 解析 external 与 Seed 根目录），环境变量 `XBASE64_DOMAIN` 覆盖 `XBase64:Domain`；启动时依次种子补齐 → 证书确保 → ja-netfilter 初始化；后台服务 `PluginRefreshWorker` 在 `Plugins:RefreshEnabled=true` 时启动即刷新一次，之后每日本地 12:00 刷新插件缓存。
- MVC 控制器（`Controllers/`）：`LicenseServerController` 提供 `/rpc/{obtainTicket,ping,prolongTicket,releaseTicket}.action` 协议端点（不限 HTTP 方法，响应为带 SHA1withRSA 签名注释的 XML，`text/xml; charset=UTF-8`）；`LicenseCodeController` 与 `DataController` 提供激活码生成（`/license-code/generate` GET/POST、`/api/generateLicense`、`/api/generatePluginLicense`，响应 `text/plain; charset=UTF-8`，必填参数缺失或日期非 `yyyy-MM-dd` 返回 400）与数据接口（`/api/products`、`/api/plugins`、`/api/downloadAgent` 302 → `/ja-netfilter`）；`ZipController` 提供 `/ja-netfilter` 附件下载；`LicenseCodeEndpointHelper` 共用参数校验与响应构造，`GenerateLicenseRequest` 为 POST JSON 请求体模型。
- WebUI 地基（Bun 当前线上新版风格，前端零外链）：设计 token 在 `wwwroot/css/tokens.css`（浅色 `:root` / 深色 `html[data-theme="dark"]`，设计 §8.1 全表）；全局基础样式（@font-face、排版、按钮 / 卡片 / 切角 / 页头页脚）在 `wwwroot/css/app.css`；共享组件样式（弹窗、复制按钮、代码块 / 终端块、搜索框、产品 / 插件卡片）在 `wwwroot/css/components.css`；页面专属样式在独立文件 `wwwroot/css/home.css`（首页与配置弹窗表单）、`wwwroot/css/products.css`（产品页、生成激活码弹窗与结果弹窗；通用 `.form-field`/`.form-label`/`.form-input`/`.form-error` 复用 `home.css` 的全局定义）与 `wwwroot/css/plugins.css`（插件页与加载更多）、`wwwroot/css/sponsor.css`（赞助页与收款码弹窗）；字体为本地 woff2（`wwwroot/fonts/`：Archivo 变量字、Martian Mono 等宽）；`wwwroot/js/interop.js` 暴露 `window.jls`（`copyText`、`getPref`/`setPref`、`initTheme`/`toggleTheme`、`focusSelector`、`openModal`/`closeModal`（弹窗焦点陷阱 + ESC 回调（IME 组合输入期间忽略）+ 关闭后焦点归还））。`App.razor` 在 `<head>` 引 tokens.css / app.css / components.css / home.css / products.css / plugins.css / sponsor.css / interop.js、favicon（`img/favicon.ico`（`sizes="any"`）与 `img/favicon.png`）并内联 `jls.initTheme()` 防主题闪烁；`Routes` / `HeadOutlet` 全局 `InteractiveServer`；`Layout/MainLayout.razor` 为布局壳（「跳到主要内容」skip-link + `main#main-content`；sticky Header：品牌 + 首页 / 产品 / 插件 / 赞助导航 + 主题切换 + 窄屏折叠菜单（≤768px 折叠，展开后聚焦首个导航项，路由变化或点击链接自动收起）；`@Body`；深色 Footer `#0D0A0C`），`Layout/ThemeToggle.razor` 为深浅主题切换按钮（太阳 / 月亮图标按 `html[data-theme]` 由 CSS 切换，`data-theme-toggle` 的 `aria-label`/`title` 由 `jls` 主题函数同步）。主题默认跟随系统，localStorage 键 `theme`。响应式：网格 <720px 单列（产品 / 插件 / 赞助卡片），触控目标 ≥44px（代码块标题栏复制按钮以伪元素扩展热区至 44px），`--section-gap-compact`（2.5rem）用于移动端区块间距与首页亮粉收尾区块的负外边距；`prefers-reduced-motion` 全局关闭动效（app.css 末尾）。
- 首页与用户配置：`Services/UserPreferences`（scoped，经 `jls.getPref`/`setPref` 读写 localStorage 键 `licenseName` / `assigneeName`；`UserConfig` record：`LicenseName`、`AssigneeName`、`IsConfigured`）。`Pages/Home.razor` 为正式首页（Hero、当前配置卡、ja-netfilter 下载卡、激活方式两卡：「激活码激活」→ `/products`、「服务器激活」显示 `NavigationManager.BaseUri` + `CopyButton`；底部亮粉收尾区块 `#FF1F8F` 底黑字）；`OnAfterRenderAsync` 首次渲染后读取配置，不完整时自动打开 `ConfigDialog`（预渲染期不访问 JS）；`/ja-netfilter` 下载链接带 `download` 属性（不被 Blazor 导航拦截）。
- 产品页与激活码生成：`Pages/Products.razor`（`@page "/products"`；注入 `ProductCatalog`、`UserPreferences`；`SearchBar` + `SearchRanking.FilterAndSort(products, q, p => new SearchFields(p.Name, null, p.ProductCode, null))` 实时过滤与加权排序；`ProductCard` 网格（`@key` 稳定身份）；空态「没有匹配的产品」+「清空搜索」按钮；无产品目录数据时显示「暂无产品数据」）。点击卡片：配置已完整（`OnAfterRenderAsync` 首次渲染后经 `UserPreferences.GetAsync` 读取，预渲染不碰 JS）→ 打开 `LicenseDialog`；配置不完整 → 先打开 `ConfigDialog`，保存后自动继续打开 `LicenseDialog`。生成成功 → 关闭 `LicenseDialog`、打开 `ResultDialog`；结果弹窗「再生成」重新打开 `LicenseDialog`。`LicenseDialog` / `ResultDialog` 由父级条件渲染（无 `IsOpen` 参数，每次打开都是新实例、状态自然重置）。
- 插件页：`Pages/Plugins.razor`（`@page "/plugins"`；注入 `PluginCatalog`、`UserPreferences`；`SearchBar` + `SearchRanking.FilterAndSort(plugins, q, p => new SearchFields(p.Name, null, p.ProductCode, p.Id.ToString(CultureInfo.InvariantCulture)))` 实时过滤与加权排序；`PluginCard` 网格按 `BatchSize=100` 分批渲染（首屏只渲染前 100 个，`已显示 N 个，共 M 个`（`aria-live="polite"`）+ 「加载更多」按钮每次追加 100 个；全部加载后容器保留，按钮原地变「已全部加载」并置 `aria-disabled="true"`（保留键盘焦点）；搜索或清空后重置为 100；`@key` 稳定身份）；空态同产品页（「没有匹配的插件」+「清空搜索」、「暂无插件数据」）；弹窗状态机与产品页一致，点击卡片传 `ProductName=plugin.Name`、`ProductCode=plugin.ProductCode`、`PluginId=plugin.Id`，结果弹窗 `SubjectLabel="插件"`）。
- 赞助页与收款码弹窗：`Pages/Sponsor.razor`（`@page "/sponsor"`；6 张金额卡（10/20/30/50/100/自定义，名称与描述文案照旧；`@key` 稳定身份，卡片为按钮）→ 点击打开 `SponsorDialog`（父级条件渲染））；`Shared/SponsorDialog.razor`（`TierName`/`Amount`（`int?`，`null` 表示自定义）/`OnClose`；Modal 包装的「扫码赞助」：金额信息 `{名称} - ¥{金额}` 或「自定义金额支持」，收款码图片 `/img/sponsor/{wx|zfb}/{10|20|30|50|100|zdy}.png`（alt 为「微信支付收款码」/「支付宝支付收款码」，显示固定白底框保证深色主题可扫），提示「长按保存二维码到手机相册」，微信支付 / 支付宝切换按钮（`aria-pressed`，默认微信）；`OnClose` 关闭）。收款码 PNG 为旧版原图复制（`wwwroot/img/sponsor/wx|zfb/` 各 6 张）。
- 共享组件（`Components/Shared/`，已通过 `_Imports.razor` 全局引入）：`Modal`（`Title`/`Eyebrow`/`IsOpen`/`OnClose`/`ChildContent`；`role="dialog"` `aria-modal="true"`，ESC 与遮罩点击关闭；打开时聚焦弹窗内容首个可聚焦元素并注册 `jls.openModal`（文档级 Tab 焦点陷阱 + 文档级 ESC 回调 `[JSInvokable] RequestCloseFromJsAsync`，焦点在弹窗外仍可 ESC 关闭），关闭（`IsOpen=false` 或组件销毁 `IAsyncDisposable`）时 `jls.closeModal` 归还焦点到打开前元素；1.5px 边 + 14px 切角 + `drop-shadow(8px 8px 0 #181818)`）、`ConfigDialog`（`IsOpen`/`Config`/`OnSaved`（传 `UserConfig`）/`OnClose`；Modal 包装的「初始配置」表单：许可证名称 / 被许可人两个必填输入，保存经 `UserPreferences.SaveAsync` 后回调父级，打开时按 `Config` 回填）、`LicenseDialog`（`ProductName`/`ProductCode`/可选 `PluginId`/`Config`/`OnGenerated`（传激活码字符串）/`OnClose`；Modal 包装的「生成激活码」表单：产品（`PluginId` 非空时显示「插件」）与许可信息摘要、到期日 `input type=date` 默认今天 + 1 年、快捷 30天 / 90天 / 6个月 / 1年（`AddDays`/`AddMonths`/`AddYears`）、`DateOnly.TryParseExact("yyyy-MM-dd")` 校验（空/非法日期与配置不完整给 `role="alert"` 可见错误）；注入 `LicenseCodeService`：`PluginId` 非空调 `GenerateForPlugin(PluginId, Config.LicenseName, Config.AssigneeName, expiry)`，否则调 `Generate(ProductCode, Config.LicenseName, Config.AssigneeName, expiry)`；不含原版无效的许可证类型 / 并发数）、`ResultDialog`（`Code`/`ProductName`/可选 `SubjectLabel`（默认「产品」）/`OnClose` + 可选 `OnRegenerate`；只读多行文本框 + `CopyButton` + 「再生成」/「关闭」）、`CopyButton`（`Text`；`jls.copyText`，2 秒内文案变「已复制」/ 失败显示「复制失败」）、`CodeBlock`（`Title` 可选、`Code`；浅灰底 8px 圆角 + 34px 标题栏 + 复制）、`TerminalBlock`（`Title` 可选、`Command`；深色 slab + 粉色 `$` + 复制）、`SearchBar`（`Value`/`ValueChanged`/`Placeholder`/`Label` 可选；`oninput` 实时回传 + 清空按钮）、`ProductCard`（`Product`、`OnSelect`（传 productCode）；按 `IconClass` 生成等宽/展示字粉块字母标记）、`PluginCard`（`Plugin`、`OnSelect`（传 PluginInfo）；`img loading="lazy"` 失败回退 `/img/plugin.svg`）。`wwwroot/img/plugin.svg` 为插件占位图标（复制自旧版静态资源）。
- 依赖方向：Web → Core；Core 不依赖 ASP.NET；Tests → Core（+ 必要的 Web 集成测试）。
- 解决方案文件：`JetBrainsLicenseServer.sln`。

## Source Tree

```text
JetBrainsLicenseServer/
├─ JetBrainsLicenseServer.sln
├─ Directory.Build.props        # Nullable / ImplicitUsings / TreatWarningsAsErrors
├─ NuGet.config                 # 仅启用 nuget.org 包源（隔离机器级源配置）
├─ AGENTS.md
├─ README.md                    # 使用说明（构建 / 发布 / 服务 / 配置 / external 迁移 / 端点清单）
├─ .gitignore
├─ src/
│  ├─ JetBrainsLicenseServer.Core/       # 领域逻辑类库
│  │  ├─ Agent/                           # JaNetfilterPackager
│  │  ├─ Certificates/                    # CertificateService、CertificateSnapshot、CertificateBuilder
│  │  ├─ Data/                            # ProductInfo、PluginInfo、ProductCatalog、PluginCatalog、PluginApiClient、PluginRefreshService、PluginRefreshOptions
│  │  ├─ Licensing/                       # LicenseCodeGenerator、LicenseCodeService、LicensePart、LicenseProduct
│  │  ├─ Protocol/                       # LicenseServerConstants、LicenseServerResponses、LicenseServerSignatures、LicenseServerXml
│  │  ├─ Search/                         # SearchFields、SearchRanking
│  │  └─ Storage/                        # ExternalPaths.cs、SeedBootstrapper.cs
│  └─ JetBrainsLicenseServer.Web/        # ASP.NET Core 主机 + Blazor Web App
│     ├─ Program.cs                      # 宿主装配：DI、Serilog、配置、启动初始化
│     ├─ Components/                     # App.razor、Routes.razor、_Imports.razor
│     │  ├─ Layout/                      # MainLayout.razor（布局壳）、ThemeToggle.razor（主题切换）
│     │  ├─ Shared/                      # 共享组件：Modal、ConfigDialog、LicenseDialog、ResultDialog、SponsorDialog、CopyButton、CodeBlock、TerminalBlock、SearchBar、ProductCard、PluginCard
│     │  └─ Pages/                       # Home.razor（首页）、Products.razor（产品页）、Plugins.razor（插件页）、Sponsor.razor（赞助页）
│     ├─ Controllers/                    # LicenseServerController（/rpc 协议端点）、LicenseCodeController、DataController、ZipController、LicenseCodeEndpointHelper、GenerateLicenseRequest
│     ├─ Properties/launchSettings.json
│     ├─ Seed/                           # external 初始种子（随构建/发布复制到输出 Seed/）
│     │  ├─ data/                        # product.json（20 条）、plugin.json（1009 条）
│     │  ├─ certificate/                 # code-root.key、server-root.key
│     │  └─ agent/                       # ja-netfilter.zip
│     ├─ Services/                       # UserPreferences.cs（localStorage 用户配置）、StoragePathResolver.cs、PluginRefreshWorker.cs（后台插件刷新）、WindowsServiceInstaller.cs（服务安装 / 卸载命令）
│     ├─ appsettings.json
│     └─ wwwroot/
│        ├─ css/                         # tokens.css（设计 token 浅 / 深全表）、app.css（全局基础样式）、components.css（共享组件样式）、home.css（首页与配置弹窗）、products.css（产品页与激活码 / 结果弹窗）、plugins.css（插件页与加载更多）、sponsor.css（赞助页与收款码弹窗）
│        ├─ fonts/                       # archivo-latin.woff2、martian-mono-latin.woff2（本地字体，无外链）
│        ├─ img/                         # plugin.svg（插件占位图标）、favicon.ico / favicon.png（站点图标，复制自旧版静态资源）、sponsor/（微信 / 支付宝收款码 PNG 各 6 张）
│        └─ js/                          # interop.js（window.jls 互操作 API）
└─ tests/
   └─ JetBrainsLicenseServer.Tests/      # xUnit 测试
      ├─ Agent/                           # JaNetfilterPackagerTests
      ├─ Certificates/                    # CertificateServiceTests
      ├─ Data/                            # CatalogTests、PluginApiClientTests、PluginRefreshServiceTests
      ├─ Licensing/                       # LicenseCodeGeneratorTests、LicenseCodeServiceTests
      ├─ Protocol/                        # LicenseServerProtocolTests
      ├─ Search/                          # SearchRankingTests
      ├─ Storage/                        # SeedBootstrapperTests、SeedAssetsTests
      ├─ TestSupport/                    # TempExternal（Seed 链接输出到 TestSeed/）、TestWebAppFactory（集成测试宿主）、CertTestUtil、FakePluginApiClient、RecordingLogger
      └─ Web/                            # StoragePathResolverTests、LicenseServerControllerTests（/rpc 集成测试）、LicenseEndpointsTests（激活码 / 数据 / 下载集成测试）、ProductsPageTests（/products 页面渲染集成测试）、PluginsPageTests（/plugins 页面渲染与首屏分批集成测试）、SponsorPageTests（/sponsor 页面渲染与 12 张收款码静态资源集成测试）、UiShellTests（4 页壳层冒烟：200 + 零外链、首页列表语义、interop 弹窗 / 主题 API、响应式与 reduced-motion 样式）、PluginRefreshWorkerTests（后台刷新调度单测）、WindowsServiceInstallerTests
```

## Build

- 构建：`dotnet build JetBrainsLicenseServer.sln`（要求 0 warnings、0 errors；`TreatWarningsAsErrors=true` 在 `Directory.Build.props` 统一开启）。
- 发布：`dotnet publish src/JetBrainsLicenseServer.Web -c Release -r win-x64 --self-contained true -o publish`（自包含，目标机无需 .NET 运行时；产物目录 `publish/` 已列入 `.gitignore`，不入库）。
- 目标框架：`net10.0`；平台：Windows win-x64。

## Test

- 测试：`dotnet test JetBrainsLicenseServer.sln`（要求全绿；当前 175 个测试通过）。
- 集成测试：`TestSupport/TestWebAppFactory`（`WebApplicationFactory<Program>`）通过 `Storage:ExternalRoot` 指向临时目录、`Storage:SeedRoot` 指向 `TestSeed`，并设置 `Plugins:RefreshEnabled=false` 禁用后台插件刷新，测试结束后清理临时目录。
- 迭代期间只跑受影响范围测试；交付前对最终状态跑一次全量 build + test。

## Conventions

- 命名遵循 .NET 官方惯例（项目级约定，优先于全局默认命名表）：
  - 类型 / 方法 / 属性：`PascalCase`
  - 参数 / 局部变量：`camelCase`
  - 私有字段：`_camelCase`
  - 异步方法：`Async` 后缀
- `Nullable` 与 `ImplicitUsings` 全项目启用；`TreatWarningsAsErrors=true`（零警告门禁）。
- 提交：Conventional Commits（type/scope 英文，描述与正文中文）；每任务一个独立 commit；不 push。
- `docs/superpowers/`、`.superpowers/` 等本地工作目录不入库（见 `.gitignore`）。
- 代码规范遵守全局 standards：单文件规模控制（约 500 行上限）、圈复杂度阈值、禁止无意义注释、UI 零外链等。

## Dependencies

| 项目 | 依赖 |
| --- | --- |
| Core | `Microsoft.Extensions.Logging.Abstractions` 10.0.16（日志抽象） |
| Web | 项目引用 Core；`Serilog.AspNetCore` 10.0.0、`Serilog.Sinks.Console` 6.1.2、`Serilog.Sinks.File` 8.0.0、`Microsoft.Extensions.Hosting.WindowsServices` 10.0.16 |
| Tests | 项目引用 Core、Web；`xunit` 2.9.3、`xunit.runner.visualstudio` 3.1.4、`Microsoft.NET.Test.Sdk` 17.14.1、`coverlet.collector` 6.0.4、`Microsoft.AspNetCore.Mvc.Testing` 10.0.16 |

包源由根目录 `NuGet.config` 固定为 nuget.org。

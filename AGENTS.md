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
- Web 宿主（`Program.cs`）：支持 Windows 服务与直接运行（ContentRoot 固定为 `AppContext.BaseDirectory`，任意工作目录启动均可）；支持 `--install` / `--uninstall` 服务安装与卸载命令（`WindowsServiceInstaller`，早于 Web 宿主构建执行并返回退出码：需管理员权限，经 `sc.exe` 创建 / 停止并删除，已存在或不存在时给出幂等提示；`--install` / `--uninstall` 字面量为 `WindowsServiceInstaller.InstallArgument` / `UninstallArgument` 共享常量；`sc.exe` 调用 30 秒超时、超时终止子进程，启动失败或超时输出友好错误并返回非零；`Environment.ProcessPath` 为 `dotnet(.exe)` 时回退入口程序集路径）；随后在 `WebApplication.CreateBuilder` 之前从程序集读取内嵌资源 `JetBrainsLicenseServer.payload.zip` 并调用 `EmbeddedPayloadBootstrapper.EnsureExtracted` 解压到 `AppContext.BaseDirectory`（详见「单文件自解压发布」）；配置节 `Logs`（`Logs:Enabled` 缺省 true：true 时 Serilog 写控制台与 `logs/JetBrainsLicenseServer-*.log`（按天滚动、保留 30 天）；false 时不注册 Serilog 并 `ClearProviders` 关闭全部日志输出（含 Windows 服务 EventLog 通道）且不创建 `logs/` 目录，由 `Services/LoggingSwitch` 判定）、`Kestrel` / `XBase64` / `Plugins` / `Storage`（`StoragePathResolver` 解析 external 与 Seed 根目录，相对路径以传入的 `baseDirectory`（程序目录）为基准），环境变量 `XBASE64_DOMAIN` 覆盖 `XBase64:Domain`（`XBase64:Domain` 为 null 或空白时回退默认 `BlueSky.cc`，由 `Services/XBase64DomainResolver` 判定）；启动时依次种子补齐 → 证书确保 → ja-netfilter 初始化；后台服务 `PluginRefreshWorker` 在 `Plugins:RefreshEnabled=true` 时启动刷新一次插件缓存后结束（无定时循环；`false` 时记日志后跳过）。
- 单文件自解压发布：`scripts/publish-singlefile.ps1`（`-OutputDir` 默认 `publish`，相对仓库根解析；两段式：① 框架依赖发布到 `.temp/singlefile-stage`；② 把 `wwwroot/**`、`JetBrainsLicenseServer.staticwebassets.endpoints.json`、`appsettings.json`、`Seed/**` 按相对路径打包为 `.temp/singlefile-payload.zip`；③ `PublishSingleFile=true` + `-p:EmbeddedPayload=<zip 绝对路径>` 重新发布；④ 清理输出目录非 exe 残留并断言只剩 `JetBrainsLicenseServer.exe`）。Web csproj 仅在 `$(EmbeddedPayload)` 非空时以 `LogicalName=JetBrainsLicenseServer.payload.zip` 条件嵌入 `<EmbeddedResource>`。`Services/EmbeddedPayloadBootstrapper`（`EnsureExtracted(Stream? payload, string targetDirectory)`）：payload 为 null → no-op 返回 false；否则算 payload SHA-256（大写 hex，`Convert.ToHexString`）与 `<targetDirectory>/payload.stamp` 比对，且 `<targetDirectory>/JetBrainsLicenseServer.staticwebassets.endpoints.json` 存在 → 已最新返回 false；否则删除旧 `<targetDirectory>/wwwroot` → 解压全部条目到 targetDirectory（已存在的 `appsettings.json` 跳过不覆盖）→ 写 `payload.stamp` → 返回 true；解压异常由 `Program.cs` 捕获、打印 `内嵌资源解压失败` 并返回退出码 1。发布产物为框架依赖单文件 exe（目标机需 .NET 10 运行时）。
- MVC 控制器（`Controllers/`）：`LicenseServerController` 提供 `/rpc/{obtainTicket,ping,prolongTicket,releaseTicket}.action` 协议端点（不限 HTTP 方法，响应为带 SHA1withRSA 签名注释的 XML，`text/xml; charset=UTF-8`）；`LicenseCodeController` 与 `DataController` 提供激活码生成（`/license-code/generate` GET/POST（GET query 的许可证名字段为 `licenseeName`，POST JSON 字段为 `licenseName`）、`/api/generateLicense`、`/api/generatePluginLicense`，响应 `text/plain; charset=UTF-8`，必填参数缺失或日期非 `yyyy-MM-dd` 返回 400（响应体 `text/plain; charset=utf-8`，不受 `Accept` 影响）与数据接口（`/api/products`、`/api/plugins`、`/api/downloadAgent` 302 → `/ja-netfilter`）；`ZipController` 提供 `/ja-netfilter` 附件下载；`LicenseCodeEndpointHelper` 共用参数校验与响应构造，`GenerateLicenseRequest` 为 POST JSON 请求体模型。
- WebUI 地基（Bun 当前线上新版风格，前端零外链）：设计 token 在 `wwwroot/css/tokens.css`（浅色 `:root` / 深色 `html[data-theme="dark"]`，设计 §8.1 全表）；全局基础样式（@font-face、重置、排版、卡片 / 切角、代码 / 终端基础与 reduced-motion）在 `wwwroot/css/app.css`；站点布局壳（容器、页头、导航、页脚、窄屏折叠）在 `wwwroot/css/layout.css`；按钮在 `wwwroot/css/buttons.css`；共享组件样式（skip-link、主题图标、复制按钮、代码块 / 终端块、搜索框、产品 / 插件卡片）在 `wwwroot/css/components.css`；弹窗在 `wwwroot/css/modal.css`；通用表单字段（`.form-field`/`.form-label`/`.form-input`/`.form-error`）在 `wwwroot/css/forms.css`；目录页共享样式（`.catalog-*`：Hero / 工具栏 / 网格 / 空态 / 加载更多）在 `wwwroot/css/catalog.css`；页面专属样式在独立文件 `wwwroot/css/home.css`（首页与配置弹窗）、`wwwroot/css/products.css`（产品页 `.products` 容器、生成激活码弹窗与结果弹窗）与 `wwwroot/css/plugins.css`（插件页 `.plugins` 容器）；各 css 文件均 ≤500 行；字体为本地 woff2（`wwwroot/fonts/`：Archivo 变量字、Martian Mono 等宽）；`wwwroot/js/interop.js` 暴露 `window.jls`（`copyText`、`getPref`/`setPref`/`setPrefs`（多键原子写，失败回滚）、`initTheme`/`toggleTheme`/`detachThemeListener`（`prefers-color-scheme` 监听，无手动选择时跟随系统并回调 `OnThemeChangedAsync` 通知组件刷新图标 / 标签）、`focusSelector`、`openModal`/`closeModal`（弹窗焦点陷阱 + ESC 回调（IME 组合输入期间忽略）+ 关闭后焦点归还 + 打开时对背景内容设置 `inert`、关闭移除））；`tests/js/interop.test.mjs` 为 `window.jls` 行为测试（`node --test tests/js/interop.test.mjs`）。`App.razor` 在 `<head>` 按级联顺序引 tokens.css / app.css / layout.css / buttons.css / components.css / modal.css / home.css / forms.css / catalog.css / products.css / plugins.css / interop.js、favicon（`img/favicon.ico`（`sizes="any"`）与 `img/favicon.png`）并内联 `jls.initTheme()` 防主题闪烁；`Routes` / `HeadOutlet` 全局 `InteractiveServer`；`Layout/MainLayout.razor` 为布局壳（「跳到主要内容」skip-link + `main#main-content`；sticky Header：品牌 + 首页 / 产品 / 插件导航 + 主题切换 + 窄屏折叠菜单（≤768px 折叠，展开后聚焦首个导航项，路由变化或点击页头 / 页脚导航自动收起）；`@Body`；深色 Footer `#0D0A0C`），`Layout/ThemeToggle.razor` 为深浅主题切换按钮（太阳 / 月亮图标按 `html[data-theme]` 由 CSS 切换，首帧图标与 head 初始主题一致；`data-theme-toggle` 的 `aria-label`/`title` 由组件状态经 `jls.initTheme` 返回值与 `OnThemeChangedAsync` 回调同步）。主题默认跟随系统，localStorage 键 `theme`。响应式：网格 <720px 单列（产品 / 插件卡片），触控目标 ≥44px（代码块标题栏复制按钮以伪元素扩展热区至 44px），`--section-gap-compact`（2.5rem）用于移动端区块间距与首页亮粉收尾区块的负外边距；`prefers-reduced-motion` 全局关闭动效（app.css 末尾）。
- JS 互操作：浏览器能力统一经注入的 `IJSRuntime` 调用 `wwwroot/js/interop.js` 暴露的 `window.jls`（`JS.InvokeVoidAsync` / `JS.InvokeAsync`），不在组件里写内联脚本——`Layout/MainLayout.razor`（`jls.focusSelector`）、`Layout/ThemeToggle.razor`（`initTheme`/`toggleTheme`/`detachThemeListener`）、`Shared/Modal.razor`（`openModal`/`closeModal`/`focusSelector`）、`Shared/CopyButton.razor`（`copyText`）、`Shared/CatalogView.razor`（`focusSelector`）以 `@inject IJSRuntime JS` 注入；`Services/UserPreferences` 构造注入 `IJSRuntime`（`getPref`/`setPrefs`）；`App.razor` 是唯一外部脚本入口（引 `interop.js` 并内联 `jls.initTheme()` 防主题闪烁）。测试用 `TestSupport/StubJsRuntime`（`IJSRuntime` 打桩，记录调用并按 `Handler` 返回结果）验证互操作调用。
- 首页与用户配置：`Services/UserPreferences`（scoped，经 `jls.getPref` 读取、`jls.setPrefs` 一次性原子写入 localStorage 键 `licenseName` / `assigneeName`（失败回滚并抛 `InvalidOperationException`）；`UserConfig` record：`LicenseName`、`AssigneeName`、`IsConfigured`）。`Pages/Home.razor` 为正式首页（Hero、当前配置卡、ja-netfilter 下载卡、激活方式两卡：「激活码激活」→ `/products`、「服务器激活」显示 `NavigationManager.BaseUri` + `CopyButton`；底部亮粉收尾区块 `#FF1F8F` 底黑字）；`OnAfterRenderAsync` 首次渲染后读取配置，不完整时自动打开 `ConfigDialog`（预渲染期不访问 JS）；`/ja-netfilter` 下载链接带 `download` 属性（不被 Blazor 导航拦截）。
- 产品页与激活码生成：`Pages/Products.razor`（`@page "/products"`；注入 `ProductCatalog`；渲染共享 `CatalogView<ProductInfo>`，传入 `RootClass="products"`、目录快照、文案、`SearchRanking.FilterAndSort` 的 `SearchFields` 选择器（`Name` / `ProductCode`）、`ProductCard` 卡片模板（`@key` 稳定身份）与弹窗字段选择器；空态「没有匹配的产品」+「清空搜索」按钮；无产品目录数据时显示「暂无产品数据」）。点击卡片：配置已完整（`OnAfterRenderAsync` 首次渲染后经 `UserPreferences.GetAsync` 读取，预渲染不碰 JS）→ 打开 `LicenseDialog`；配置不完整 → 先打开 `ConfigDialog`，保存后自动继续打开 `LicenseDialog`。生成成功 → 关闭 `LicenseDialog`、打开 `ResultDialog`；结果弹窗「再生成」重新打开 `LicenseDialog`。`LicenseDialog` / `ResultDialog` 由 `CatalogView` 条件渲染（无 `IsOpen` 参数，每次打开都是新实例、状态自然重置）。
- 插件页：`Pages/Plugins.razor`（`@page "/plugins"`；注入 `PluginCatalog`；渲染共享 `CatalogView<PluginInfo>`，传入 `RootClass="plugins"`、目录快照、`SearchFields` 选择器（含 `Id`，InvariantCulture）、`PluginCard` 卡片模板、`PluginIdSelector`、`ResultSubjectLabel="插件"` 与 `BatchSize=100` 分批渲染（首屏只渲染前 100 个，`已显示 N 个，共 M 个`（`aria-live="polite"`）+ 「加载更多」按钮每次追加 100 个；全部加载后容器保留，按钮原地变「已全部加载」并置 `aria-disabled="true"`（保留键盘焦点）；搜索或清空后重置为 100；`@key` 稳定身份）；空态同产品页（「没有匹配的插件」+「清空搜索」、「暂无插件数据」）；弹窗状态机与产品页共用 `CatalogView`，点击卡片传 `ProductName=plugin.Name`、`ProductCode=plugin.ProductCode`、`PluginId=plugin.Id`，结果弹窗 `SubjectLabel="插件"`）。
- 共享组件（`Components/Shared/`，已通过 `_Imports.razor` 全局引入）：`Modal`（`Title`/`Eyebrow`/`IsOpen`/`OnClose`/`ChildContent`；`role="dialog"` `aria-modal="true"`，ESC 与遮罩点击关闭；打开时聚焦弹窗内容首个可聚焦元素并注册 `jls.openModal`（文档级 Tab 焦点陷阱 + 文档级 ESC 回调 `[JSInvokable] RequestCloseFromJsAsync`，焦点在弹窗外仍可 ESC 关闭），关闭（`IsOpen=false` 或组件销毁 `IAsyncDisposable`）时 `jls.closeModal` 移除背景 `inert` 并归还焦点到打开前元素（打开时 `jls.openModal` 对弹窗层之外的背景内容设置 `inert`，弹窗自身保持可交互）；1.5px 边 + 14px 切角 + `drop-shadow(8px 8px 0 #181818)`）、`ConfigDialog`（`IsOpen`/`Config`/`OnSaved`（传 `UserConfig`）/`OnClose`；Modal 包装的「初始配置」表单：许可证名称 / 被许可人两个必填输入，保存经 `UserPreferences.SaveAsync` 后回调父级（`SaveOperationGuard` 会话守卫丢弃保存中关闭 / 重开后的迟到结果），打开时按 `Config` 回填）、`LicenseDialog`（`ProductName`/`ProductCode`/可选 `PluginId`/`Config`/`OnGenerated`（传激活码字符串）/`OnClose`；Modal 包装的「生成激活码」表单：产品（`PluginId` 非空时显示「插件」）与许可信息摘要、到期日 `input type=date` 默认今天 + 1 年、快捷 30天 / 90天 / 6个月 / 1年、`DateOnly.TryParseExact("yyyy-MM-dd")` 校验（解析 / 格式化 / 快捷计算抽至 `Services/LicenseExpiry.cs` 纯函数；空/非法日期与配置不完整给 `role="alert"` 可见错误）；注入 `LicenseCodeService`：`PluginId` 非空调 `GenerateForPlugin(PluginId, Config.LicenseName, Config.AssigneeName, expiry)`，否则调 `Generate(ProductCode, Config.LicenseName, Config.AssigneeName, expiry)`；不含原版无效的许可证类型 / 并发数）、`ResultDialog`（`Code`/`ProductName`/可选 `SubjectLabel`（默认「产品」）/`OnClose` + 可选 `OnRegenerate`；只读多行文本框 + `CopyButton` + 「再生成」/「关闭」）、`CopyButton`（`Text`；`jls.copyText`，2 秒内文案变「已复制」/ 失败显示「复制失败」）、`CodeBlock`（`Title` 可选、`Code`；浅灰底 8px 圆角 + 34px 标题栏 + 复制）、`TerminalBlock`（`Title` 可选、`Command`；深色 slab + 粉色 `$` + 复制）、`SearchBar`（`Value`/`ValueChanged`/`Placeholder`/`Label` 可选；`oninput` 实时回传 + 清空按钮）、`ProductCard`（`Product`、`OnSelect`（传 productCode）；按 `IconClass` 生成等宽/展示字粉块字母标记）、`PluginCard`（`Plugin`、`OnSelect`（传 PluginInfo）；`img loading="lazy"` 失败回退 `/img/plugin.svg`）、`CatalogView<TItem>`（`where TItem : class`；产品页 / 插件页共享目录组件：`RootClass`（`.products`/`.plugins` 容器 class，`jls.focusSelector` 用 `.{RootClass} .search-bar-input` 精确聚焦）、`Items`、`Eyebrow`/`Title`/`Lead`/`BrowserLabel`、`SearchPlaceholder`/`SearchLabel`、`ItemUnit`、`NoDataTitle`/`NoDataHint`/`NoMatchTitle`/`NoMatchHint`、`SearchSelector`、`ProductNameSelector`/`ProductCodeSelector`/可选 `PluginIdSelector`、`ResultSubjectLabel`（默认「产品」）、`BatchSize`（0 = 不分批）、`CardTemplate`（`RenderFragment<CatalogCardContext<TItem>>`，`CatalogCardContext` 提供 `Item` 与 `Select` 回调）；统一 `.catalog-*` 结构、搜索 / 计数 / 分批加载 / 空态与配置 → 激活码 → 结果弹窗状态机）。`wwwroot/img/plugin.svg` 为插件占位图标（复制自旧版静态资源）。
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
├─ scripts/
│  └─ publish-singlefile.ps1     # 单 exe 自解压发布（内嵌 wwwroot/清单/appsettings/Seed，两段式发布并断言只剩 exe）
├─ src/
│  ├─ JetBrainsLicenseServer.Core/       # 领域逻辑类库
│  │  ├─ AssemblyInfo.cs                 # InternalsVisibleTo（测试程序集可访问 internal 测试辅助方法）
│  │  ├─ Agent/                           # JaNetfilterPackager
│  │  ├─ Certificates/                    # CertificateService、CertificateSnapshot、CertificateBuilder
│  │  ├─ Data/                            # ProductInfo、PluginInfo、ProductCatalog、PluginCatalog、PluginApiClient、PluginRefreshService、PluginRefreshOptions
│  │  ├─ Licensing/                       # LicenseCodeGenerator、LicenseCodeService、LicensePart、LicenseProduct
│  │  ├─ Protocol/                       # LicenseServerConstants、LicenseServerResponses、LicenseServerSignatures、LicenseServerXml
│  │  ├─ Search/                         # SearchFields、SearchRanking
│  │  └─ Storage/                        # ExternalPaths.cs、SeedBootstrapper.cs
│  └─ JetBrainsLicenseServer.Web/        # ASP.NET Core 主机 + Blazor Web App
│     ├─ AssemblyInfo.cs                 # InternalsVisibleTo（测试程序集可访问 internal 测试辅助方法）
│     ├─ Program.cs                      # 宿主装配：DI、Serilog、配置、启动初始化
│     ├─ Components/                     # App.razor、Routes.razor、_Imports.razor
│     │  ├─ Layout/                      # MainLayout.razor（布局壳）、ThemeToggle.razor（主题切换）
│     │  ├─ Shared/                      # 共享组件：CatalogView（+ CatalogCardContext）、Modal、ConfigDialog、LicenseDialog、ResultDialog、CopyButton、CodeBlock、TerminalBlock、SearchBar、ProductCard、PluginCard
│     │  └─ Pages/                       # Home.razor（首页）、Products.razor（产品页）、Plugins.razor（插件页）
│     ├─ Controllers/                    # LicenseServerController（/rpc 协议端点）、LicenseCodeController、DataController、ZipController、LicenseCodeEndpointHelper、GenerateLicenseRequest
│     ├─ Properties/launchSettings.json
│     ├─ Seed/                           # external 初始种子（随构建/发布复制到输出 Seed/）
│     │  ├─ data/                        # product.json（20 条）、plugin.json（1009 条）
│     │  ├─ certificate/                 # code-root.key、server-root.key
│     │  └─ agent/                       # ja-netfilter.zip
│     ├─ Services/                       # UserPreferences.cs（localStorage 用户配置，原子写）、LicenseExpiry.cs（到期日解析 / 格式化与快捷到期日纯函数）、SaveOperationGuard.cs（弹窗保存会话守卫）、StoragePathResolver.cs、XBase64DomainResolver.cs（XBase64:Domain 空白回退默认域名）、LoggingSwitch.cs（Logs:Enabled 日志开关）、PluginRefreshWorker.cs（后台插件刷新）、EmbeddedPayloadBootstrapper.cs（单文件内嵌 payload 首次 / 升级解压）、WindowsServiceInstaller.cs（服务安装 / 卸载命令）
│     ├─ appsettings.json
│     └─ wwwroot/
│        ├─ css/                         # tokens.css（设计 token 浅 / 深全表）、app.css（全局基础样式）、layout.css（布局壳）、buttons.css（按钮）、components.css（共享组件）、modal.css（弹窗）、home.css（首页与配置弹窗）、forms.css（通用表单字段）、catalog.css（目录页共享 .catalog-*）、products.css（产品页与激活码 / 结果弹窗）、plugins.css（插件页容器）
│        ├─ fonts/                       # archivo-latin.woff2、martian-mono-latin.woff2（本地字体，无外链）
│        ├─ img/                         # plugin.svg（插件占位图标）、favicon.ico / favicon.png（站点图标，复制自旧版静态资源）
│        └─ js/                          # interop.js（window.jls 互操作 API）
└─ tests/
   ├─ js/                               # node 测试：interop.test.mjs（window.jls 行为）、support/fake-dom.mjs（假 DOM 辅助）
   └─ JetBrainsLicenseServer.Tests/      # xUnit 测试
      ├─ Agent/                           # JaNetfilterPackagerTests
      ├─ Certificates/                    # CertificateServiceTests
      ├─ Data/                            # CatalogTests、PluginApiClientTests、PluginRefreshServiceTests
      ├─ Licensing/                       # LicenseCodeGeneratorTests、LicenseCodeServiceTests
      ├─ Protocol/                        # LicenseServerProtocolTests
      ├─ Search/                          # SearchRankingTests
      ├─ Storage/                        # SeedBootstrapperTests、SeedAssetsTests
      ├─ TestSupport/                    # TempExternal（Seed 链接输出到 TestSeed/）、TestWebAppFactory（集成测试宿主）、StubJsRuntime（JS interop 打桩）、CertTestUtil、FakePluginApiClient、RecordingLogger
      └─ Web/                            # StoragePathResolverTests、XBase64DomainResolverTests、XBase64DomainIntegrationTests（空白 XBase64:Domain 回退默认域名的宿主接线）、LicenseServerControllerTests（/rpc 集成测试：签名 / 字段 / XML 字节形状）、LicenseEndpointsTests（激活码 / 数据 / 下载集成测试：结构化 JSON 断言与 400 text/plain 契约）、HomePageTests（/ 首页关键文案集成测试）、ProductsPageTests（/products 页面渲染集成测试）、PluginsPageTests（/plugins 页面渲染与首屏分批集成测试）、UserPreferencesTests（UserConfig.IsConfigured 边界与 localStorage 原子写）、LicenseExpiryTests（到期日解析 / 格式化 / 快捷计算）、SaveOperationGuardTests（保存会话守卫）、UiShellTests（3 页壳层冒烟：200 + 零外链、首页列表语义、interop 弹窗 / 主题 API、样式表清单 / 级联顺序 / 单文件 ≤500 行、共享 catalog 与表单样式文件、响应式与 reduced-motion 样式、按钮文字 token）、PluginRefreshWorkerTests（启动刷新单测：刷新一次后完成 / 禁用不刷新）、WindowsServiceInstallerTests（参数构造 / 命令解析 / 非管理员守卫 / 路径回退 / sc.exe 超时与失败路径）、LoggingSwitchTests（Logs:Enabled 开关判定：true / false / 缺省）、EmbeddedPayloadBootstrapperTests（单文件 payload 解压：null no-op / 解压与 stamp 哈希 / 已最新跳过 / 升级重解压清旧 wwwroot / 不覆盖已有 appsettings / 清单缺失重解压）
```

## Build

- 构建：`dotnet build JetBrainsLicenseServer.sln`（要求 0 warnings、0 errors；`TreatWarningsAsErrors=true` 在 `Directory.Build.props` 统一开启）。
- 发布：`pwsh -File scripts\publish-singlefile.ps1`（单文件自解压发布，产出唯一产物 `publish/JetBrainsLicenseServer.exe`；框架依赖，目标机需 .NET 10 运行时；`publish/` 与 `.temp/` 已列入 `.gitignore`，不入库）。首次运行自动解压内嵌的 `wwwroot/`、静态资源清单、`Seed/` 与默认 `appsettings.json` 到 exe 目录并写 `payload.stamp`，后续启动零解压；升级（payload 哈希变化）清理旧 `wwwroot/` 重解压且不覆盖已有 `appsettings.json`。
- 目标框架：`net10.0`；平台：Windows win-x64。

## Test

- 测试：`dotnet test JetBrainsLicenseServer.sln`（要求全绿；测试数量以实际运行结果为准，本文档不写死）；`node --test tests/js/interop.test.mjs`（环境有 node 时运行，要求全绿）。
- 集成测试：`TestSupport/TestWebAppFactory`（`WebApplicationFactory<Program>`）通过 `Storage:ExternalRoot` 指向临时目录、`Storage:SeedRoot` 指向 `TestSeed`，并设置 `Plugins:RefreshEnabled=false` 禁用后台插件刷新、`Logs:Enabled=false` 使测试宿主不写共享日志文件（`Settings` 可追加配置覆盖），测试结束后清理临时目录。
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

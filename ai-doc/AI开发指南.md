# AI 开发指南与代码关系

更新时间为 2026-12-13。本文依据当时工作区源码、配置结构、SQL 迁移和现有开发记录整理。工作区包含尚未提交的源码、数据与生成物，本文记录磁盘现状。数据数量、接口可用性和运行状态会变化，修改前请重新核对。

## 1. 系统入口

这是 Windows 本地上市公司研究软件。当前客户端为 .NET 10 WPF，服务端为 ASP.NET Core Web API、Dapper 和 MySqlConnector，数据库为 MySQL。成交额汇总由 .NET 独立库采集，基础信息、行情、基金仍由 Python 脚本采集公开数据并写原始 JSON。WinForms 已归档，早期总体设计在 `docs/_archive/`。

```mermaid
flowchart LR
    W[WPF Views / ViewModels] --> C[IApiClient / ApiClient]
    C --> A[ASP.NET Core API]
    A --> Q[Query 和 Import Services]
    Q --> DB[(MySQL)]
    A --> J[CollectionJobs 后台服务]
    J --> P[Python phase1–phase3]
    J --> N[StockAnalysis.Collection .NET 采集库]
    P --> R[原始 JSON 批次]
    N --> R
    R --> Q
    DB --> J
```

| 层 | 入口与职责 |
| --- | --- |
| WPF 启动与注入 | `src/wpf/StockQuery.Wpf/App.xaml.cs` 加载配置、注册 API 客户端、各 ViewModel、定时器和窗口工厂 |
| WPF 请求 | `Services/IApiClient.cs` 与 `Services/ApiClient.cs` 定义和实现 HTTP 契约，模型在客户端 `Models.cs` |
| API 路由 | `src/dotnet/StockAnalysis.Api/Program.cs` 注册服务和 Minimal API 路由 |
| 数据库 | `Data/Db.cs` 建立连接，`Data/MigrationRunner.cs` 执行嵌入式或配置指定目录中的版本化 SQL |
| 采集任务 | `Services/CollectionJobs.cs` 接收请求、调用 .NET 采集库或启动 Python、处理进度、导入并保存结果 |
| 原始文件 | 脚本默认写 `data/raw/`，后台任务通过 `STOCK_ANALYSIS_RAW_DIR` 重定向至 `data/collection-jobs/<任务ID>-<唯一后缀>/` |

## 2. 界面与调用关系

主窗口由 `WorkspaceViewModel` 管理五类导航、工作页签和本地恢复。`MainWindowViewModel` 保留公司查询与行业树，以及已有子 ViewModel。XAML 绑定 ViewModel，异步操作通过 `AsyncRelayCommand`，弹窗由 `IDialogService` 和 `DialogService` 创建。

| 界面 | 主要代码 | 数据入口 |
| --- | --- | --- |
| 公司与个股 | `CompanyWorkspaceView`、`MainWindowViewModel` | 公司分页查询；双击或右键打开详情窗口 |
| 行业与公司 | `BasicInfoView`、`MainWindowViewModel` | EM 行业树与公司筛选，共用公司查询状态 |
| 市场统计 | `MarketWorkspaceView`、`MarketStatisticsView`、`MarketStatisticsViewModel` | 综合趋势读取 `GET /api/market/statistics`，金额为元，比例为百分数 |
| 偏离度对比 | `MarketDeviationView`、`MarketDeviationViewModel`、`MarketDeviation` | 复用综合统计接口，在 WPF 计算相对同一基准日的两项变化率之差，跨来源点保留并标记 |
| 股东透视 | `HolderPerspectiveView`、`HolderPerspectiveViewModel` | 股东汇总、持股明细和报告期 |
| 股价统计 | `PriceStatsView`、`PriceStatsViewModel` | 交易日状态、市值统计和当日行情明细 |
| 基金 | `FundView`、`FundViewModel` | 基金列表、档案、持仓和净值 |
| 成交趋势 | `TurnoverView`、`TurnoverViewModel` | 服务端逐日汇总，界面绘制趋势并可发起补采 |
| 总市值趋势 | `MarketCapView`、`MarketCapViewModel` | 服务端读取交易所官方每日总市值汇总，界面绘制趋势并可发起补采 |
| 公司详情 | `DetailWindow`、`DetailViewModel` | 公司档案、历史行情、股东数据；`PriceChartController` 和 `IChartHost` 管理 ScottPlot 图表 |
| 采集管理 | `CollectionWindow`、`CollectionViewModel` | 基础信息、股价、基金及通用采集任务；通用采集提供成交额补采，3.5 秒轮询 |
| 信息来源 | `InfoSourceWindow`、`InfoSourceViewModel` | 来源目录增删改查 |

`CollectionSettingsService` 将基础信息、行情、基金的请求间隔保存于 `%LOCALAPPDATA%/StockQuery.Wpf/collection-settings.json`。修改设置时保持其他类型的值。WPF 控件、模型和服务端返回字段一起变更，避免仅改 XAML 或单侧模型。

工作区导航保存在 `%LOCALAPPDATA%/StockQuery.Wpf/workspace-v1.json`。综合统计使用独立的 `MarketStatisticsClient`，与原有 `IApiClient` 共用完整 API 地址。服务端需包含综合统计接口。

## 3. 采集、导入和任务

| 类型 | Python 入口与主要来源 | 入库与后续处理 |
| --- | --- | --- |
| `company` | `src/phase1/fetch_company.py`，证券清单来自东财，失败回退新浪，公司档案和股东来自东财 F10 | `CompanyImporter` 写 `company`，调用 `ShareholderImporter` 写 `company_shareholder`，随后 `IndustryQuery.RebuildAsync` 重建 EM 行业映射 |
| `market` | `src/phase2/fetch_market.py`，腾讯快照、新浪日线及东财备用；先用 phase1 `--list-only` 生成证券清单 | `MarketImport` 写 `fact_market_cap_daily`；历史市值使用采集时点股本回算并标记 |
| `fund` | `src/phase3/fetch_fund.py`，东财基金排行、净值和档案；任务先导出持仓基金代码供采集优先使用 | `FundImport` 写基金档案及净值，`FundHoldingImport` 将股东数据中的 `jjcg` 规范化到持仓表 |
| `turnover` | `StockAnalysis.Collection/MarketTotalsCollector` 直接请求每日汇总，无需 Python 和证券清单 | `TurnoverImport.ImportMarketTotalsAsync` 按交易日覆盖 `market_turnover_total_daily`，无汇总时保留逐股历史回退 |
| `marketcap` | 同一 `MarketTotalsCollector` 请求中直接解析沪深 A 股总市值/流通市值，不按个股逐日汇总 | `MarketCapImport` 按交易日覆盖 `market_cap_total_daily`，并导入同批成交额；`MarketCapTrendQuery` 提供趋势 |

任务入口为 `POST /api/collection/jobs`，请求包含 `type`、可选 `startDate`、`endDate` 和 `intervalSeconds`。`market` 需要起止日期，`turnover` 支持成对日期，未提供时使用已有行情的最小和最大交易日；`marketcap` 与 `turnover` 同样支持成对日期，未提供时默认 2020-01-01 至今天；`company`、`fund` 不带日期。请求间隔允许 0–10 秒。一个 API 进程同一时间只运行一个采集任务，冲突返回 409。成交额任务通过 .NET 进度回调持久化，其余任务解析 Python 的 `__PROGRESS__` 或“已处理”行；API 重启时将遗留运行任务标记为中断。Python 退出码 2 或 .NET 采集部分日期失败可代表部分成功，采集和导入结果需分别查看。

采集管理窗口的调试日志开关调用 `GET/PUT /api/collection/debug-log`。开关作用于 API 进程，默认关闭；开启时输出阶段、Python 标准输出和 `__TRACE__` 请求诊断，进程内保留最新 500 条并同步写控制台。关闭清空缓存，重启恢复默认关闭；错误仍由常规错误日志记录。证券清单脚本输出分页、耗时、重试和来源切换，供排查初始等待。

股东历史补导通过 `ShareholderHistoryImport` 从已有公司原始批次读取，提供独立后台启动和状态接口。执行任何补导前先确认范围、目录和数据库状态。phase4 在连续失败时会熔断；公开数据源可能限流或变更，不应以采集完成状态推断数据完整。

## 4. 数据库关系与口径

| 表 | 关系与使用 |
| --- | --- |
| `company` | 公司主档，`company_id` 为跨模块标识，形如 `SH600000` |
| `dim_industry`、`company_industry_map` | EM 三级行业树和公司到叶节点映射；公司导入后需重建 |
| `company_shareholder` | 公司股东和报告期，`category` 区分实际控制人、十大股东、十大流通股东、户数、机构和基金；当前导入器按公司、类别、报告期覆盖该批次出现的记录，保留其他期 |
| `fact_market_cap_daily` | 公司与交易日唯一，包含价格、市值、股本、估值和部分交易字段 |
| `fund`、`fund_holding`、`fund_nav_daily` | 基金主档、基金—公司—报告期持仓、基金—净值日期；持仓从 `jjcg` 规范化 |
| `stock_turnover_daily` | 旧版逐股成交额明细表，市场统计及成交趋势不再使用其回退汇总 |
| `market_turnover_total_daily` | V017 每日沪深成交额及来源，交易日唯一；新采集覆盖数值、来源和采集时间 |
| `market_cap_total_daily` | V017 每日沪深总市值、流通市值、上市家数、平均市盈率及来源，交易日唯一 |
| `market_turnover_daily`、`market_cap_official_daily` | V015、V016 历史表，V017 复制数据后保留供核对，采集不再写入 |
| `info_source` | 信息来源目录，V006 扩展分类、类型与排序等字段 |
| `fetch_log`、`collection_job`、`schema_migrations` | 采集记录、后台任务进度与数据库版本 |

这些关系以应用代码和业务键为主，勿假定全部存在数据库外键。股东透视中的估算市值涉及报告期持股与行情时点，使用时保留时点说明。基金持仓来自单公司最多前 50 家基金的可见数据，不能当作基金完整组合。成交额为元、成交量为手，平均成交价为成交额除以成交量乘 100。行情中的历史 PE/PB 等字段可能缺失，不应补零。

迁移文件位于 `src/dotnet/StockAnalysis.Api/Db/Migrations/`。当前代码包含 V001–V017，实际数据库状态应读取 `GET /api/migrate/status`。迁移器校验 SHA-256，已经应用的脚本不要改写。V010 中的旧注释描述了较早的股东覆盖方式，当前行为以 `ShareholderImporter` 为准。

## 5. API 速查

完整参数和返回值以 `Program.cs`、服务端 `Models/` 与 WPF `IApiClient` 为准。

| 范围 | 主要路由 |
| --- | --- |
| 健康与迁移 | `GET /health`、`GET /api/migrate/status`、`POST /api/migrate` |
| 公司与行业 | `GET /api/company/paged`（WPF 基础信息分页）、`GET /api/company`（原数组契约）、`GET /api/company/{companyId}`、`GET /api/company/stats`、`GET /api/industry/tree`、`POST /api/company/import`、`POST /api/industry/rebuild` |
| 股东 | `GET /api/company/{companyId}/shareholders`、`GET /api/holder-perspective`、`GET /api/holder-perspective/holdings`、`POST /api/company/import-shareholder-history` 及对应状态接口 |
| 行情与成交 | `GET /api/market/daily`、`GET /api/market/stats`、`GET /api/market/status`、`GET /api/market/turnover`、`GET /api/market/cap-trend`、行情和成交额导入 POST |
| 基金 | `GET /api/fund`、`/api/fund/stats`、`/api/fund/{code}`、`/holdings`、`/nav`，公司基金持有人查询，以及基金导入和持仓重建 POST |
| 采集与来源 | `GET /api/collection/company-runs`、`GET/POST /api/collection/jobs`、`/api/info-source` CRUD 及批量导入 |

`GET /api/market/daily` 的 `limit` 在服务端限制为 1–20000。成交趋势在服务端聚合，查询超时设置为 120 秒。更改查询数量、报告期或聚合口径时同时核对服务端、客户端和界面说明。

## 6. 配置、构建与交接

- API 配置包括 `ConnectionStrings:MySQL`、`Database`、各原始数据目录、`Collection:ProjectRoot` 和 `Collection:PythonExecutable`。连接配置可能含明文凭据，检查时不要打印或复制凭据。WPF 使用自身 `appsettings.json` 的 `ApiBaseUrl`。
- Python 优先使用显式配置，其次查找 PATH 中可用解释器并跳过 WindowsApps 商店占位程序，最后尝试 WorkBuddy 自带解释器。不要假定旧机器上的绝对路径仍可用。
- 在仓库根目录构建 API 用 `dotnet build src/dotnet/StockAnalysis.Api/StockAnalysis.Api.csproj`，构建客户端用 `dotnet build src/wpf/StockQuery.Wpf/StockQuery.Wpf.csproj`。启动 API 的常用命令为 `dotnet run --project src/dotnet/StockAnalysis.Api/StockAnalysis.Api.csproj --urls http://localhost:5000`。
- 操作用户当前运行的服务前先核对进程、监听端口和是否有采集任务。调试导入、迁移、采集或重建时使用明确隔离的数据库和数据目录，确认连接目标后再执行。只读检查不代表已验证写入流程。
- `tools/rebuild_wpf.py --check` 只比较基准，直接运行无参数会覆盖白名单内不同的文件。`tools/_gen_rebuild_wpf.py` 根据当前磁盘源码重建内嵌基准，新增 WPF 文件时同时核对其白名单；当前白名单包含 50 个文件。变更按项目习惯更新 `docs/wpf/02-开发日志.md` 和 `docs/wpf/03-复现手册.md`。
- `README.md`、阶段文档和旧日志中部分数字、页签数和验收状态是历史快照，可能互相不一致。优先检查源码、当前 API 响应和迁移状态。当前文档整理未执行全量采集、数据库修改或 GUI 验收。

## 成交趋势汇总采集（2026-12-13）

“补采成交额”按选择日期逐日请求上交所每日股票概况和深交所证券类别统计，不再请求证券清单或逐股行情。上交所主板 A 股与科创板、深交所主板 A 股与创业板 A 股金额相加；接口金额为亿元，入库转为元。日期、分类、单位及正数均校验；沪深一方失败时当日不入库，失败日期写入采集日志，成功日允许部分提交。周末不请求。空结果可能是休市或上游尚未发布，跳过但不视为已采集。

`StockAnalysis.Collection/MarketTotalsCollector` 通过 API 内的 HttpClient 采集；`CollectionJobs` 保存批次并编排导入。V017 汇总表仅以交易日为主键，后导入的数据直接覆盖同日沪深分项、来源和采集时间。趋势查询仅使用日汇总，无完整汇总时保留缺失；来源切换不计算环比和 MA5。汇总口径为沪深 A 股，不包括北交所；深交所该接口没有成交量，所以汇总日的成交量及均价不可用。原始批次保留。验证命令为 `dotnet run --project tests/StockAnalysis.Collection.Checks`，加 `-- --live` 可对交易所做单日只读验证。

所有 API 采集任务的每次实际网络请求至少间隔 0.5 秒；客户端输入更短的间隔会提升到 0.5 秒，较长值照常使用。Python 采集脚本通过 `src/collection_http.py` 共享同一进程内线程的间隔；证券清单阶段也使用任务间隔。HTTP 403/429 立即停止本批次请求；503 的 `Retry-After` 不超过 60 秒则等待，否则结束本批次；基金接口明确返回网络繁忙时停止。历史独立 phase4 脚本也使用此限速器。基金采集记录实际失败数，部分失败不会误报全成功。限速按进程生效，多个独立 API 或手动脚本进程不共享限额。

成交额 .NET 采集器每次请求也遵守最小间隔。交易所汇总对连接中断、超时和无效 JSON 最多请求三次，重试间隔依次为 2、4 秒；HTTP 403/429 和较长的 503 Retry-After 会停止批次。连续三个工作日因交易所网络请求失败时停止剩余日期，并导入此前成功的日期；批次日志记录已处理数量和停止状态，任务信息标明交易所及底层错误。调试日志开启时记录各次尝试，普通日志不重复打印每次重试的堆栈。交易所持续断开时仍需要等待数据源恢复，不能把缺失的一方当作零。通达信下载失败不自动重试，连续失败会停止剩余日期。

成交趋势采集栏可选 `official`（沪深交易所 A 股汇总）或 `tdx`（通达信盘后包，按沪深 A 股代码计算总额），API 的 `CollectionRequest.Source` 缺省为 `official`。通达信按每工作日下载一个 ZIP 包，不逐股联网；仅统计沪深 A 股，盘后包可能尚未发布或历史包不可用，失败不可视作休市。两种来源数值口径可能不同，数据库仍按日期和交易所存一份：重新采集会覆盖对应日期，`source` 标明来源，趋势数据来源切换处不计算环比和 MA5；沪深来源不一致时不会合并为完整市场。起止日期及数据源存放在客户端的 `collection-settings.json`，与其他采集间隔共同维护，更新单项时使用 `with` 保留其他设置。`dotnet run --project tests/StockAnalysis.Collection.Checks -- --live-tdx` 可只读验证实际盘后包。

## 官方总市值直接采集（2026-12-27）

全市场总市值不使用 `fact_market_cap_daily` 个股历史回算汇总，而是直接读取交易所公布的 A 股汇总：上交所 `query.sse.com.cn/commonQuery.do` 的 `TOTAL_VALUE`/`NEGO_VALUE`（2021-12-24 及以前历史接口 `MKT_VALUE`/`NEGOTIABLE_VALUE`，按 `PRODUCT_TYPE` 识别主板 A 股与科创板），深交所 `api/report/ShowReport/data` 的 `1803_sczm/tab1` 证券类别统计 `sjzz`/`ltsz`/`zqsl`（按主板 A 股、创业板 A 股及历史中小板相加）。接口单位为亿元，入库 V016 时换算为元；平均市盈率仅上交所提供，历史接口无上市家数。

`POST /api/collection/jobs` 的 `type=marketcap` 与 `turnover` 共享 `MarketTotalsCollector` 的交易所请求与限速/重试/熔断。市值任务将同批市值和成交额分别写入 V017 两张日汇总表，成交额任务只写成交额表。两次导入分别提交，关联成交额导入失败时任务标记失败并说明市值已入库。日期缺失或两市任一方无市值时不入库半市场市值数据。`GET /api/market/cap-trend` 支持 `from`、`to`、`exchange=SSE|SZSE`，全市场口径仅在沪深成对出现时合成，服务端计算环比、MA5 与区间统计；客户端「总市值趋势」页签只经 `IApiClient` 读取该接口。

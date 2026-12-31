# 上市公司分析软件

按阶段推进。**第一阶段已完成并验收；第二阶段（市值数据采集与存储）已完成最近 3 个交易日回填并验收**。更早的复杂总体设计放 `docs/_archive/`。

## 技术路线（已确定）

| 环节 | 技术 |
|---|---|
| 数据采集 | Python 3 脚本，只抓原始数据，不写库 |
| 存储 | MySQL 9.x（`stock_analysis` 库，utf8mb4） |
| 数据库变更 | SQL 建表脚本 + .NET 代码驱动，版本化升级 |
| 数据处理与服务 | .NET 10（ASP.NET Core Web API + Dapper） |

数据流向：`Python 抓原始 JSON → data/raw/ → .NET 解析/清洗 → MySQL → .NET API 提供查询`

## 阶段文档

- Phase 1（已完成）：[docs/phase1-公司基本信息.md](docs/phase1-公司基本信息.md) — 基础档案采集、建库、查询与客户端（现为 .NET 10 WPF）。
- Phase 2（已实施）：[docs/phase2-市值数据.md](docs/phase2-市值数据.md) — 每日市值、股本、估值与交易快照；单宽事实表 `fact_market_cap_daily`（V004）；已入库 2026-11-23/24/25 三日共 14985 行。
- 配套功能：[docs/info-source-信息来源目录.md](docs/info-source-信息来源目录.md) — 右上角“信息来源”按钮、清单增删改查（V005+V006 + CRUD API），并已按《投资研究信息来源网站清单》文档完成改造：95 条信息（46 站点+12 最小包+组合/模板/方法论）自动录入数据库，支持分类筛选与文档幂等导入。
- 更早的多阶段总体设想：`docs/_archive/`（仅作参考，不实施）。

Phase 2 暂不涉及：龙头评分、业务构成、政策权重。

## 快速运行

```bash
# 1. 采集（Python，只用标准库；东财清单不可用时自动回退新浪）
python src/phase1/fetch_company.py --sample               # 小样本，每市场 2 家
python src/phase1/fetch_company.py                        # 全市场（约 5100 家，8 并发约 10 分钟）
python src/phase1/fetch_company.py --from-cache --workers 8 --skip-existing  # 续跑/增量，跳过已有文件
python src/phase1/fetch_company.py --sample --from-cache  # 用已有清单，只重抓档案

# 2. 数据库账号已在 src/dotnet/StockAnalysis.Api/appsettings.json 配置

# 3. 启动 .NET 服务（端口统一为 5000）
dotnet run --project src/dotnet/StockAnalysis.Api/StockAnalysis.Api.csproj --urls http://localhost:5000

# 4. 数据库迁移（幂等，可重复调用）
curl http://localhost:5000/api/migrate/status    # 查看版本状态
curl -X POST http://localhost:5000/api/migrate   # 执行待应用脚本（含 V003 行业维度）

# 5. 业务接口
curl -X POST http://localhost:5000/api/company/import              # 原始 JSON 入库
curl -X POST "http://localhost:5000/api/industry/rebuild?scheme=EM" # 入库后同步行业树（必做）
curl http://localhost:5000/api/company/stats                       # 入库统计
curl -G --data-urlencode "keyword=银行" http://localhost:5000/api/company
curl -G --data-urlencode "keyword=银行" --data-urlencode "page=1" --data-urlencode "pageSize=100" http://localhost:5000/api/company/paged  # 分页查询
curl http://localhost:5000/api/company/SZ000001                    # 单个详情

# 6. 行业分级筛选
curl "http://localhost:5000/api/industry/tree?scheme=EM"           # 三级行业树 + 各级公司数
curl -G --data-urlencode "industryId=EM/金融" http://localhost:5000/api/company            # 一级筛选（含子行业）
curl -G --data-urlencode "industryId=EM/金融/银行/股份制与城商行" http://localhost:5000/api/company  # 三级细分筛选

# 7. 第二阶段：指定日期范围采集市值（腾讯快照 + 新浪日线）
python src/phase2/fetch_market.py --start-date 2026-11-23 --end-date 2026-11-25  # 采集原始 JSON
curl -X POST http://localhost:5000/api/market/import               # 入库（幂等 UPSERT）
curl http://localhost:5000/api/market/status                       # 已入库交易日与行数
curl "http://localhost:5000/api/market/daily?companyId=SZ002594&limit=3"  # 单公司日序列

# 8. 信息来源目录（增删改查 + 文档导入）
curl http://localhost:5000/api/info-source                       # 95 条（含分类/类型/重点查询内容）
curl "http://localhost:5000/api/info-source?category=二、中国宏观与政策：第一优先级"  # 按分类过滤
python tools/extract_info_source.py                              # 重新提取文档 → data/raw/info_source.json
curl -X POST -H "Content-Type: application/json" --data @data/raw/info_source_entries.json http://localhost:5000/api/info-source/import  # 幂等导入
curl -H "Content-Type: application/json" -d '{"siteName":"东方财富","description":"行情与F10","url":"https://quote.eastmoney.com"}' http://localhost:5000/api/info-source
curl -X PUT -H "Content-Type: application/json" -d '{"siteName":"东方财富网","description":"行情、公告与F10","url":"https://quote.eastmoney.com/"}' http://localhost:5000/api/info-source/1
curl -X DELETE http://localhost:5000/api/info-source/1

# 9. 第三阶段：基金数据（东财 FundMNewApi，只落原始 JSON 后由 API 入库）
python src/phase3/fetch_fund.py --sample                          # 小样本（3 页排行 + 5 只档案/净值）
python src/phase3/fetch_fund.py --throttle 0.05 --workers 8       # 全量清单 + 有持仓基金净值 + 前 500 只档案/净值
curl -X POST http://localhost:5000/api/fund/import               # 入库（幂等 UPSERT，可加 ?directory= 指定批次目录）
curl -X POST http://localhost:5000/api/fund/rebuild-holdings      # 把 jjcg 股东数据规范化为基金持股（幂等）
curl http://localhost:5000/api/fund/stats                        # 库内基金/持仓/净值/档案统计
curl "http://localhost:5000/api/fund?keyword=ETF&pageSize=20"    # 基金列表（关键字/类型/报告期/分页）
curl http://localhost:5000/api/fund/588000/holdings              # 单只基金重仓股（可加 ?reportDate=）
curl http://localhost:5000/api/fund/588000/nav?limit=120          # 净值序列

# 10. 第四阶段：个股成交额/成交量补采（雪球日 K 为主、东财 push2his 为备，只落原始 JSON）
python src/phase4/fetch_turnover.py --start-date 2026-01-05 --end-date 2026-11-30 --throttle 0.02 --workers 8
curl -X POST http://localhost:5000/api/market/turnover/import     # 入库（幂等 UPSERT，可加 ?directory= 指定批次）
curl "http://localhost:5000/api/market/turnover?exchange=SSE"    # 全市场逐日趋势（可加 from/to/exchange）
curl -X POST http://localhost:5000/api/collection/jobs -H "Content-Type: application/json" \
     -d '{"type":"turnover","intervalSeconds":0.02}'             # 一键补采任务，自动覆盖库内行情日
```

## 验证状态（2026-11-25）

- MySQL 9.7.4 已连通，账号已配置；`stock_analysis` 库由迁移自动创建。
- 迁移 V001（建表）、V002（简称索引）、V003（行业维度）、V004（日市值事实表）、V005（信息来源目录）、V006（信息来源扩展：分类/类型/重点查询内容/排序 + 幂等键）、V007~V009（采集任务及进度）、V010（股东信息表 company_shareholder）、V011（基金主档/基金持股/净值序列三表）、V012（个股日成交额/成交量表）、V013（按日聚合覆盖索引）、V014（按交易所聚合覆盖索引）已应用；重复执行跳过，脚本被改动时拒绝执行。
- 市值数据：2026-11-23/24/25 三日共 14985 行（4992/4998/4995），重复导入不新增行；比亚迪 11-25 总市值 6787.75 亿、流通 2596.12 亿、PE 22.78、PB 2.73 与接口一致。
- 样本已入库并通过详情接口验证：代码、名称、法人、注册资本、上市日、来源链接均正确。
- 全量沪深采集完成：5106 家（新浪 sh_a 2264 + sz_a 2842），8 并发耗时 10 分 32 秒，零失败；另保留 2 家北交所 920 样本，原始 JSON 共 5108 份。
- 全量入库完成：`company` 表 5108 行（沪 2264 / 深 2842 / 京 2），5 家抽查字段与原文一致，重复导入不产生重复记录。
- 行业维度（V003）：EM2016 三级拆分，374 个节点（一级 27 / 二级 103 / 三级 244），5108 条公司映射；树节点计数合计 5108；叶子筛选（股份制与城商行）与重建幂等均验证通过。
- 北交所 920 号段待东财清单恢复后补齐：新浪清单只有 43/83/87 旧号段，东财 F10 返回"股票代码不合法"。

## WPF 查询客户端（.NET 10）

- 项目：`src/wpf/StockQuery.Wpf/`；编译：`dotnet build src/wpf/StockQuery.Wpf/StockQuery.Wpf.csproj`
- 数据访问：**调用现有 .NET 10 API，不直连 MySQL**，决策依据见 [ADR-001](docs/winforms/ADR-001-数据访问方式.md)；UI 框架迁移决策见 [ADR-002](docs/wpf/ADR-002-UI框架迁移.md)
- 架构：MVVM（ViewModel + ICommand + 数据绑定），XAML + 极薄 code-behind；全 async API 调用，不阻塞 UI 线程
- **主窗口为五个页签**：「基础信息」（行业树 + 公司列表）、「股东透视」（股东→企业反查）、「股价统计」（全市场当日统计）、「基金」（基金主档 + 重仓股 + 净值）、「成交趋势」（全市场逐日总成交额/成交量）；各页签独立 ViewModel，首次进入时才加载数据
- 功能：左侧三级行业树筛选（节点显示公司数，根节点计数动态取自 stats）、树与列表之间可拖动分隔条（树最小 180px / 列表最小 420px）、关键字/交易所筛选、公司列表（10 个中文列）、双击或右键“详情”、Tab 详情窗口（历史股价 12 列表格 + ScottPlot.WPF 双轴折线图/成交量柱、35 字段公司资料）、基础信息页右上角“信息来源”按钮（分类筛选 + 站点/组合/模板/笔记增删改查，提交全 6 字段）、统计与迁移版本查看
- 一键重建：`python tools/rebuild_wpf.py`（幂等，内置 47 个源码文件基准）；只读校验：`python tools/rebuild_wpf.py --check`（不一致返回退出码 1）
- 完整留痕：[开发日志](docs/wpf/02-开发日志.md) · [复现手册](docs/wpf/03-复现手册.md)
- 实测：编译 0 错误；重建 41/41 OK；GUI 26 项验收待带图形界面的机器人工确认（见开发日志待办）
- 运行前先启动 API（端口 5000），WPF 在 `src/wpf/StockQuery.Wpf/appsettings.json` 配置地址
- 注：ScottPlot.WPF 依赖的 SkiaSharp.Views.WPF 仅有 .NET Framework 资产，还原时有 NU1701 警告，详见 ADR-002 与复现手册 §8

## 采集管理

主窗口「基础信息」页签右上角的「采集管理」按钮提供「基础信息」「股价行情」「基金」三个页签。基础信息显示最近采集时间、入库公司数和采集批次。股价行情按数据库实际入库结果显示交易日及记录数，可选择起止日期，开始前会提示范围内已入库的交易日，确认后重新采集并按公司和交易日更新记录。基金页签显示库内基金数、持仓明细、净值与档案覆盖情况，可一键发起基金采集（见「基金数据」章节），并附口径说明。

API 启动后自动应用 V001~V010，并标记上次服务中断的任务。服务端需能调用 Python 3：优先使用环境变量 `Collection__PythonExecutable` 或 `appsettings.json` 的 `Collection:PythonExecutable`；留空时自动从 PATH 查找可用的 `python`/`python3`（会跳过 WindowsApps 的 0 字节商店别名），本机也可回退到 WorkBuddy 自带的 Python。不要把解释器配置为 `C:\Program Files\WindowsApps\...` 下随应用版本变化的路径，否则应用更新后会启动失败；此类路径下的 `python.exe` 也可能只是商店占位符。API 在项目目录内启动时会自动找到采集脚本，从独立发布目录启动时可通过 `Collection__ProjectRoot` 指定包含 `src/phase1` 和 `src/phase2` 的项目根目录。

详情窗口的「股东信息」页签展示实际控制人、十大股东、十大流通股东、股东户数、机构持股、基金持股六类数据，来自东财股东接口（`GET /api/company/{companyId}/shareholders`）。默认每类只取最新报告期，页签顶部「报告期」下拉可切换到库中已入库的历史期（`?reportDate=...`，可选期由响应 `reportDates` 给出）。股东数据在「基础信息」采集入库时一并写入 `company_shareholder` 表，幂等粒度是 `(company_id, category, report_date)`——只覆盖本次文件里的报告期，其他期保留；因此重采不会冲掉历史期。

主窗口「股东透视」页签提供反向查询：以股东为主体，查它投资了哪些企业、持股比例与估算市值。接口 `GET /api/holder-perspective`（列表/搜索/筛选/分页）与 `GET /api/holder-perspective/holdings?holderKey=...`（单个股东持仓明细）。实现要点：

- 股东范围仅十大股东（`sdgd`）与十大流通股东（`sdltgd`），每家公司每类只取最新报告期；因此"某股东投资了 N 家"的准确含义是"该股东进入了这 N 家公司的前十大股东"，不是它的全部持仓。
- 股东名做全半角与空白归一化后聚合，避免同一股东被拆成多条；同一股东在同一家公司的两类持仓只计一次市值（优先 `sdgd` 口径），明细仍保留两类供查看。
- **估算市值 = 最新交易日总市值 × 持股比例 ÷ 100**，是季报持股时点与最新行情时点错配的估算值，界面已标注，不能当作精确持仓价值。行情按公司取最新交易日；缺行情记录的公司在明细显示"暂无行情"，不计入合计市值。
- 聚合结果在 API 进程内缓存 3 分钟（数据只在导入时变化），首次查询约 2 秒、后续毫秒级；重新导入股东数据后最多等 3 分钟或重启 API 刷新。
- 右侧明细区顶部「企业」输入框可按证券代码、企业名称、行业或交易所即时过滤当前股东的持仓明细；筛选纯客户端完成、不发请求、不改汇总统计，提示栏会显示「企业筛选「关键字」：显示条数/总条数」。顶部「股东」输入框只搜股东名称与归一化名，不搜企业。
- 明细区「报告期」下拉切换历史期：默认「最新期」为每公司每类最新报告期的口径，选具体日期时 `holdings?reportDate=` 从全量多期持仓精确取该期；可选期由响应 `reportDates` 给出。顶部那个「报告期」输入框只是筛左侧股东列表，用途不同。

### 历史期数据

- **行情**是完整的日序列：`fact_market_cap_daily` 已入库 219 个交易日（2026-01-05~11-30），「股价统计」页的行情日下拉和详情窗口历史股价表/折线图都能看任意交易日；也可用 `fetch_market.py --start-date/--end-date` 补采历史区间。
- **股东**源接口 `ShareholderResearch/PageAjax?code=` 每类只返回最新一期（只有 `gdrs` 股东户数给最近 10 期），当前脚本没有按报告期主动补采；历史期来自每次采集任务留在 `data/collection-jobs/<批次号>/companies/*.json` 的快照。`POST /api/company/import-shareholder-history` 会按批次号从旧到新把这些快照补入库（只写股东表，不动 `company` 基本信息），用 `GET /api/company/import-shareholder-history/status` 查进度；这是后台任务，POST 立即返回，客户端断开不影响执行。
- 口径提醒：估算市值始终是「最新交易日总市值 × 持股比例」，切到历史报告期也不会改用当期行情；`fact_market_cap_daily` 只覆盖 2026 年，更早报告期没有对应行情。

### 股价统计页签

按已入库交易日展示全市场当日统计，全部基于现有接口，无需新增服务端逻辑：行情日下拉来自 `GET /api/market/status`，统计卡来自 `GET /api/market/stats?tradeDate=`，涨跌分布/市值区间分布/榜单由 `GET /api/market/daily?from=&to=&limit=20000` 的当日明细在客户端聚合。

- 统计卡：覆盖公司数、总市值、流通市值、市值中位数、成交额合计、平均涨跌幅、上涨/平盘/下跌家数。
- 分布：涨停(≥9.9%)/上涨/平盘/下跌/跌停(≤-9.9%)/停牌，以及 <50 亿、50~100 亿、100~500 亿、500~1000 亿、≥1000 亿五档市值区间，均显示家数与占比。
- 榜单：涨幅榜/跌幅榜/市值榜/成交额榜/换手率榜，各取 TOP 50；数值列绑定原始数值字段排序（`SortMemberPath`），显示仍为格式化文本。
- 口径：涨跌幅、换手率单位为 %，市值与成交额由「元」换算为「亿元」；榜单只显示证券代码，企业名称可在「基础信息」页签按代码查询。

每个手动任务的原始文件保存在项目根目录的 `data/collection-jobs/<任务 ID>-<唯一后缀>/`。有效结果自动入库，基础信息入库后同步重建 EM 行业映射。采集管理任务表新增“进度”列，显示 `已处理/总数（百分比）`，由采集脚本的进度行实时回传。三个页签分别提供“请求间隔(秒)”：基础信息默认 0.3 秒、行情与基金默认 0.05 秒，设置为 0 表示不限速；API 另支持 `turnover` 采集类型（默认 0.02 秒，自动取库内行情日范围），「成交趋势」页签的「补采成交额」按钮即调用它；该值保存在本机 `%LOCALAPPDATA%\StockQuery.Wpf\collection-settings.json`，提交任务时传给 API 并作为脚本的 `--throttle` 参数。关闭采集管理窗口后，后台任务继续运行。升级时请同时重新编译并启动 API 和 WPF 客户端。

## 基金数据（第三阶段）

原先基金只在公司详情「股东信息 → 基金持股」里以附属字段出现（`company_shareholder.category='jjcg'`，84,762 行 / 5,220 家公司 / 8,198 只基金代码 / 23 个报告期），没有基金主体维度。V011 补齐了三张表与配套采集、接口、界面：

| 表 | 内容 | 幂等粒度 |
|---|---|---|
| `fund` | 基金主档：简称/全称/类型/规模/净值/日涨跌/各期收益/基金公司/经理/成立日/基准/风险等级，原始 JSON 存 `returns`、`profile`、`payload` | `fund_code`（UPSERT，`COALESCE` 增量补字段） |
| `fund_holding` | 基金持股：持股数、持仓市值、占基金净值比、占总股本比、报告期 | `(fund_code, company_id, report_date)` |
| `fund_nav_daily` | 单位净值/累计净值/日增长率序列 | `(fund_code, nav_date)` |

- 采集脚本 `src/phase3/fetch_fund.py` 只用标准库、只落原始 JSON 到 `data/raw/funds/`（`STOCK_ANALYSIS_RAW_DIR` 可重定向到采集批次目录），支持 `--sample`、`--mode rank|info|detail|nav|all`、`--throttle`、`--workers`、`--detail-limit`（默认 500，`0` 表示全部有持仓基金）、`--nav-limit`，输出 `__PROGRESS__ done/total` 与 `fetch_log.json`。数据源为东财 `FundMNRank`（全市场 27,589 只，固定 30 条/页）、`FundMNFInfo`（批量净值）、`FundMNDetailInformation`（基金档案）、`FundMNHisNetList`（净值历史）。注意网关对带 AppleWebKit/Windows 字样的长 UA 返回 `ErrCode 61136403`，脚本固定使用短 UA。
- 入库服务 `FundImport` 按文件信封的 `kind` 分发；`FundHoldingImport` 把 `jjcg` 的 payload 规范化成 `fund_holding`（8.1 秒 / 84,762 行 / 0 失败），可由 `POST /api/fund/rebuild-holdings` 重复执行。
- 接口：`GET /api/fund/stats`、`GET /api/fund`（关键字/类型/报告期/分页）、`GET /api/fund/{code}`、`GET /api/fund/{code}/holdings?reportDate=`、`GET /api/fund/{code}/nav`、`GET /api/company/{id}/fund-holders`、`POST /api/fund/import?directory=`、`POST /api/fund/rebuild-holdings`。
- WPF「基金」页签：左侧基金列表（净值/日涨跌/规模/持股数/可见持仓，数值列用 `SortMemberPath`），右侧档案卡、重仓股明细（企业筛选 + 报告期下拉）、净值序列表；重仓股明细与净值序列之间有可拖动分隔条（上下调高度，净值区最小 70px、明细区最小 90px），左右两块之间也有分隔条可调宽度；顶部报告期下拉控制左侧汇总口径。采集管理第三页签可一键发起基金采集并设置请求间隔。
- **口径（重要）**：东财每家公司只返回前 50 名基金股东，所以 `fund_holding` 是"每公司前 50 名基金股东"口径下的**可见持仓下界**，不等于基金完整投资组合；`HOLD_VALUE` 是报告期末持仓市值（元），不是按最新行情估算，界面已标注。场内 ETF 不在东财开放式基金排行清单中，其类型/规模由基金档案接口补齐；净值序列与档案默认采可见持仓市值前 500 只。
- 当前数据（2026-12-13 17:52，采集任务 15 完成后）：28,951 只基金主档（27,589 只排行 + 1,362 只有持仓但未在排行的场内/清盘基金）、767 只档案、8,198 只有 A 股持仓、84,762 条持仓、76,441 条净值、覆盖 5,220 家公司；`data/raw/funds` 保留 2,672 个原始文件，导入幂等（重复导入 0 失败、行数不变）。基金排行清单会随新基金成立而增长，重跑采集后主档数会小幅变化。

## 成交趋势数据（全市场逐日总成交额 / 总成交量）

- **背景**：`fact_market_cap_daily` 有 219 个交易日的成交量，但 `amount` 只有约 2 天有值（原采集器只对「有实时快照的最新交易日」填成交额，历史日由新浪日线回填、无成交金额字段）。本功能补齐历史成交额，并按交易日聚合出全市场趋势。
- **数据源**：雪球日 K（主，`https://stock.xueqiu.com/v5/stock/chart/kline.json`，按结束日期向前分页，每页最多约 400 根，含 `amount` 元与 `volume` 股）；东财 `push2his kline` 为备（`f56` 成交量手、`f57` 成交额元）。雪球受访问限制或区间无数据时尝试东财；两者均可能受限。只取成交额/成交量，不使用复权价，故复权方式不影响口径。
- **口径（重要）**：全市场 A 股逐日 `SUM(amount)` / `SUM(volume)`，成交额元→亿元、成交量手→亿手；雪球 `volume`(股) 已换算为手（÷100）。成交额是**个股实际成交金额**，不是按收盘价估算；环比、MA5 与交易所拆分在服务端算好。现有证券清单无北交所证券，界面选「北交所」为空属预期。
- **数据层**：V012 `stock_turnover_daily`（唯一键 company_id + trade_date）、V013 `(trade_date, exchange, amount, volume)` 覆盖索引、V014 `(exchange, trade_date, amount, volume)` 覆盖索引；`TurnoverImport` 以 500 行多值 UPSERT 幂等入库。成交趋势页可选择补采起止日期，经证券清单 → 采集 → 入库；API 的旧调用未传日期时继续使用库内行情日期范围。默认原始目录 `data/raw/turnover/`（`appsettings.json` 的 `TurnoverData:Directory`）。
- **接口**：`GET /api/market/turnover?from=&to=&exchange=`（逐日序列 + 环比/MA5 + 统计卡）、`POST /api/market/turnover/import?directory=`（幂等补导）、`POST /api/collection/jobs` 的 `{"type":"turnover"}`。
- **WPF 第 5 个页签「成交趋势」**：区间（近 30/60/120 日/全部）与交易所下拉、左侧统计卡与口径说明、右侧 ScottPlot 成交额柱 + 成交量右轴折线 + 成交额 MA5、下方逐日明细表（数值列 `SortMemberPath` 排序）、上下可拖动分隔条、「补采成交额」按钮与任务进度。
- **当前数据（2026-12-13）**：219 个交易日（2026-01-05 ~ 11-30）、1,134,840 行逐股记录、覆盖 5,221/5,223 家（SH688845、SZ301661 两只新股无历史 K 线）；最新日成交额 23,228.85 亿元 / 14.12 亿手，峰值 39,366.59 亿元（2026-01-14）、谷值 13,046.15 亿元；最新日上交所 10,940.27 亿 + 深交所 12,288.58 亿 = 全市场 23,228.85 亿。全量采集 250.9 秒（5,221 成功 / 2 失败）、导入 65.9 秒 / 0 失败，趋势查询 0.93 秒（加索引前 29.8 秒超时）。数据源短时风控时脚本会连续 30 家失败即熔断（退出码 1、写明原因），「补采成交额」按钮会快速给出可读失败提示，稍后重试即可；趋势展示始终读库内已入库数据。

## 免责声明

以上内容基于公开数据和量化分析，仅供参考，不构成投资建议。市场有风险，投资需谨慎。任何投资决策应结合个人风险承受能力、资金状况和投资目标独立判断，必要时咨询持牌专业机构。过往表现不预示未来收益。

成交趋势“补采成交额”按日采集沪深交易所 A 股汇总，不再逐股请求。汇总不含北交所；新数据的成交量和均价不可用，历史逐股数据仍保留并标注来源。

成交额汇总由 API 引用的 `StockAnalysis.Collection` .NET 类库采集，不需要 Python；基础信息、股价、基金采集仍依赖 Python。

成交趋势支持选择交易所汇总或通达信盘后包，采集日期和来源会在本机保存。两种来源的统计口径可能不同，重新采集同一日期会更新原有汇总。

采集请求统一采用至少 0.5 秒的进程内间隔；上游返回限流或访问拒绝时停止本批次。该间隔可在采集管理中调大，不能保证数据源始终可用。

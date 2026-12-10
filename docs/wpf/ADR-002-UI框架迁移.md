# ADR-002：客户端 UI 框架从 WinForms 迁移到 .NET 10 WPF

- 日期：2026-12-10
- 状态：已接受
- 范围：客户端 `src/wpf/StockQuery.Wpf/`（.NET 10 WPF）

## 背景

原客户端为 `src/winforms/StockQuery.WinForms/`（.NET Framework 4.6.2 WinForms），随服务端升级到 .NET 10，需要把客户端也迁到现代 .NET。原客户端存在 UI 线程被同步 API 阻塞、界面代码与设计器强耦合、硬编码根节点文本等问题。

## 决策

**直接替换**：删除 WinForms 项目，用 `src/wpf/StockQuery.Wpf/`（net10.0-windows + UseWPF）作为唯一客户端。

具体选型：

| 项 | 选择 | 理由 |
|---|---|---|
| 目标框架 | net10.0-windows | 与服务端 .NET 10 对齐；WPF 仅 Windows |
| UI 架构 | MVVM（ViewModel + ICommand + ObservableCollection + 数据绑定） | 界面逻辑可测试、XAML 设计器友好；脱离 WinForms 事件后置代码耦合 |
| 图表 | ScottPlot.WPF 5.1.59 | 与旧版 ScottPlot.WinForms 同版本，Plot API 通用，双轴/自定义刻度/悬停取值可直接复现 |
| 数据访问 | typed HttpClient（AddHttpClient）+ 全 async | 消除 `GetAwaiter().GetResult()` 阻塞 UI 线程；超时 30s 保留 |
| 配置 | Microsoft.Extensions.Configuration 读 appsettings.json | 保留 `ApiBaseUrl` 单一配置项 |

**ADR-001 继续有效**：本决策只改变 UI 框架，数据访问方式不变——客户端仍只通过 HTTP 调用 .NET 10 API，禁止直连 MySQL；客户端源码不得出现连接串、账号密码或 SQL。

## 迁移同时修复的行为缺陷（显式记录）

1. **信息来源 6 字段提交**（对应 D1）：旧 `ApiClient.CreateInfoSource/UpdateInfoSource` 的请求体只含 `siteName/description/url` 三项，而服务端 `InfoSourceInput` 支持 6 字段，导致界面上编辑的 `category/entryType/keyContent` 静默丢失。WPF 版 `ApiClient.ToPayload` 改为提交全 6 字段，并增加 curl 与 GUI 回显验收项。
2. **行业树根节点动态计数**：旧版硬编码 `"全部公司 (5108)"`，WPF 版从 `GET /api/company/stats` 的 `Total` 动态取值。
3. **主列表显式中文列**：旧版 `DataGridView.AutoGenerateColumns=true` 展示 35 个英文列名；WPF 版改为 10 个显式中文列（代码、简称、交易所、板块、东财行业、省份、上市日、法人、注册资本、员工数）。详情窗口仍保留完整 35 字段资料页。

## 被否决的方案

- **继续用 WinForms**：无法随服务端迁移到 .NET 10 现代框架，UI 线程阻塞问题无法根治。
- **Avalonia / MAUI 跨平台**：本项目仅 Windows 桌面使用，且无跨平台需求，引入新框架收益不抵成本。
- **Code-behind 直译**：能最快迁移，但延续旧版界面与逻辑耦合，XAML 设计器与测试价值低。

## 已知代价

- `ScottPlot.WPF 5.1.59` 依赖 `SkiaSharp.Views.WPF 3.119.0`，该包仅有 .NET Framework 资产，还原时产生 NU1701 警告。编译与类型解析正常；运行时图表渲染需在带 GUI 的机器上人工确认（见复现手册验收项）。
- 旧 WinForms 资产删除后不可在本仓库回退；迁移前已提交 WIP 快照 `c7f5af2e`（chore: WPF 迁移前源码快照）。

## 验证方式

1. `dotnet build src/wpf/StockQuery.Wpf/StockQuery.Wpf.csproj` 与 API 项目均 0 错误。
2. 敏感词扫描：客户端源码中搜不到连接串、账号、SQL。
3. `python tools/rebuild_wpf.py --check` 全 OK，退出码 0。
4. API 联调含信息来源 6 字段专项（POST 回显 category/entryType/keyContent）。
5. GUI 人工验收 26 项（见 `docs/wpf/03-复现手册.md` §5）。

# 项目开发入口

## 最高优先级项目规则

本目录及其子目录的所有项目规则均须遵循 `C:\Users\Admin\Desktop\ai-guidelines` 中适用的规则。开始任务时先阅读该目录的 [规则入口](../ai-guidelines/AGENTS.md) 和 [文档导航](../ai-guidelines/README.md)，再按任务、技术栈及规则适用范围查阅相关细则。

在项目规则之间，本规则及上述适用规范具有最高优先级；发生冲突时，以它们为准。平台和系统指令、环境权限以及当前用户的明确要求仍按其自身优先级执行。

所有 Chart 遵循 [最高优先级图表交互规则](../ai-guidelines/AGENTS.md#最高优先级图表交互规则)，可交互时序图还须实现 [Chart 必备功能](../ai-guidelines/通用规范/05-UI原型与能力契约.md#chart-必备功能) 中的按时间定位和同日读数。

本文件供后续在此项目工作的 AI 开发者使用。项目相关 AI 文档存放于 [ai-doc](ai-doc/README.md)。先阅读 [当前代码关系与开发指南](ai-doc/AI开发指南.md)，再按具体任务查看对应源码和 [WPF 开发日志](docs/wpf/02-开发日志.md)。文档反映 2026-12-13 的工作区快照，实施前以当前代码和运行状态为准。

- 当前桌面客户端是 `src/wpf/StockQuery.Wpf`，使用 .NET 10 WPF 和 MVVM。客户端通过 HTTP 调用 `src/dotnet/StockAnalysis.Api`，不要直接连接 MySQL。
- 成交额汇总由 `src/dotnet/StockAnalysis.Collection` 采集，其他采集任务仍使用 Python；API 负责入库、查询和任务编排。修改采集链路时核对采集器、API 服务、数据库和 WPF 调用之间的契约。
- 已应用的 `V###__*.sql` 受校验和保护。数据库变更新建递增版本，勿修改历史迁移。不要在理解现有数据前执行迁移、重建、导入或全量采集。
- 开发前检查工作区状态，保留已有修改和数据；如果项目以后重新使用版本控制，也应检查其状态。不要输出连接串、密码或用户个人数据。
- UI 或接口修改后，同步检查 `IApiClient`、实现、模型、ViewModel、XAML 和服务端契约。WPF 更改需同步复现基准及开发日志。先用 `python tools/rebuild_wpf.py --check` 检查，写入模式会覆盖与基准不一致的源码。确需更新基准时先核对当前源码及白名单，再运行 `python tools/_gen_rebuild_wpf.py`，之后执行 `--check`。
- 常用构建命令、数据库关系、接口和数据口径见开发指南。历史设计与归档材料仅供参考。

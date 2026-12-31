# -*- coding: utf-8 -*-
"""一次性生成器：从当前 WPF 源码生成 tools/rebuild_wpf.py。

基准是“当前磁盘源码”的快照，而不是手写维护：
  源码为准 → 全文读出 → json.dumps 内嵌为自包含 Python 字典。
新增/删除源码文件时，必须同步 rels 列表并重跑本脚本。
"""
import json
import pathlib

root = pathlib.Path(__file__).resolve().parents[1]

# 显式白名单：只包含需要逐字重建的源码；bin/obj/.vs/生成物一律排除。
rels = [
    "src/wpf/StockQuery.Wpf/StockQuery.Wpf.csproj",
    "src/wpf/StockQuery.Wpf/App.xaml",
    "src/wpf/StockQuery.Wpf/App.xaml.cs",
    "src/wpf/StockQuery.Wpf/AssemblyInfo.cs",
    "src/wpf/StockQuery.Wpf/appsettings.json",
    "src/wpf/StockQuery.Wpf/Models.cs",
    "src/wpf/StockQuery.Wpf/Services/IApiClient.cs",
    "src/wpf/StockQuery.Wpf/Services/ApiClient.cs",
    "src/wpf/StockQuery.Wpf/Services/IPollTimer.cs",
    "src/wpf/StockQuery.Wpf/Services/DispatcherTimerAdapter.cs",
    "src/wpf/StockQuery.Wpf/Services/CollectionSettingsService.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/ViewModelBase.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/CompanyFieldViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/IndustryNodeViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/MainWindowViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/DetailViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/InfoSourceViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/CollectionViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/HolderPerspectiveViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/PriceStatsViewModel.cs",
    "src/wpf/StockQuery.Wpf/Charting/IChartHost.cs",
    "src/wpf/StockQuery.Wpf/Charting/HorizontalDataBoundary.cs",
    "src/wpf/StockQuery.Wpf/Charting/ChartWheelZoom.cs",
    "src/wpf/StockQuery.Wpf/Charting/PriceChartController.cs",
    "src/wpf/StockQuery.Wpf/Navigation/IDialogService.cs",
    "src/wpf/StockQuery.Wpf/Navigation/DialogService.cs",
    "src/wpf/StockQuery.Wpf/Behaviors/EventToCommand.cs",
    "src/wpf/StockQuery.Wpf/Behaviors/TreeViewSelectedItemBehavior.cs",
    "src/wpf/StockQuery.Wpf/Resources/Styles.xaml",
    "src/wpf/StockQuery.Wpf/Views/MainWindow.xaml",
    "src/wpf/StockQuery.Wpf/Views/MainWindow.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/DetailWindow.xaml",
    "src/wpf/StockQuery.Wpf/Views/DetailWindow.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/InfoSourceWindow.xaml",
    "src/wpf/StockQuery.Wpf/Views/InfoSourceWindow.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/CollectionWindow.xaml",
    "src/wpf/StockQuery.Wpf/Views/CollectionWindow.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/BasicInfoView.xaml",
    "src/wpf/StockQuery.Wpf/Views/BasicInfoView.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/HolderPerspectiveView.xaml",
    "src/wpf/StockQuery.Wpf/Views/HolderPerspectiveView.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/PriceStatsView.xaml",
    "src/wpf/StockQuery.Wpf/Views/PriceStatsView.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/FundView.xaml",
    "src/wpf/StockQuery.Wpf/Views/FundView.xaml.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/FundViewModel.cs",
    "src/wpf/StockQuery.Wpf/Views/TurnoverView.xaml",
    "src/wpf/StockQuery.Wpf/Views/TurnoverView.xaml.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/TurnoverViewModel.cs",
    "src/wpf/StockQuery.Wpf/Views/MarketCapView.xaml",
    "src/wpf/StockQuery.Wpf/Views/MarketCapView.xaml.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/MarketCapViewModel.cs",
    "src/wpf/StockQuery.Wpf/Services/MarketStatisticsClient.cs",
    "src/wpf/StockQuery.Wpf/Services/MarketDeviation.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/MarketStatisticsViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/MarketDeviationViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/WorkspaceViewModel.cs",
    "src/wpf/StockQuery.Wpf/ViewModels/WorkspaceSessionFactory.cs",
    "src/wpf/StockQuery.Wpf/Views/CompanyWorkspaceView.xaml",
    "src/wpf/StockQuery.Wpf/Views/CompanyWorkspaceView.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/MarketWorkspaceView.xaml",
    "src/wpf/StockQuery.Wpf/Views/MarketWorkspaceView.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/MarketStatisticsView.xaml",
    "src/wpf/StockQuery.Wpf/Views/MarketStatisticsView.xaml.cs",
    "src/wpf/StockQuery.Wpf/Views/MarketDeviationView.xaml",
    "src/wpf/StockQuery.Wpf/Views/MarketDeviationView.xaml.cs",
]

# 防御：任何生成物混入白名单都直接报错。
for rel in rels:
    low = rel.replace("\\", "/").lower()
    if any(seg in low.split("/") for seg in ("bin", "obj", ".vs", "__pycache__")) \
            or low.endswith((".pyc", ".user")):
        raise SystemExit("白名单含生成物路径，拒绝生成：" + rel)

# 读用 utf-8-sig 剥离可能的 BOM，保证基准统一无 BOM。
data = {r: (root / r).read_text(encoding="utf-8-sig") for r in rels}

head = '''# -*- coding: utf-8 -*-
"""WPF 客户端可重建基准。

用法：
  python tools/rebuild_wpf.py            # 重建：内容相同的 SKIP，不同的 WRITE
  python tools/rebuild_wpf.py --check    # 只校验：不写入，不一致返回非 0

内置 %d 个源码文件的全文基准，由 tools/_gen_rebuild_wpf.py 从当前源码生成。
基准内容与 docs/wpf/03-复现手册.md 记录一致。

留痕规则：先改源码 → 跑 _gen_rebuild_wpf.py → 跑本脚本 --check 全 OK → 才提交。
切勿在源码改动后直接跑写入模式，避免用陈旧基准覆盖新源码。
"""\n''' % len(data)

tail = '''

def main():
    check = "--check" in sys.argv
    root = pathlib.Path(__file__).resolve().parents[1]
    bad = written = skipped = 0
    for rel, text in FILES.items():
        path = root / rel
        same = path.exists() and path.read_text(encoding="utf-8-sig") == text
        if check:
            print(("OK      " if same else "MISMATCH"), rel)
            if not same:
                bad += 1
            continue
        if same:
            skipped += 1
            print("SKIP   ", rel)
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8", newline="\\n")
        written += 1
        print("WRITE  ", rel)
    print("文件数 %d；写入 %d，跳过 %d%s" % (
        len(FILES), written, skipped,
        ("；不一致 %d" % bad) if check else ""))
    if check:
        return 1 if bad else 0
    print("下一步：dotnet build src/wpf/StockQuery.Wpf/StockQuery.Wpf.csproj")
    return 0


if __name__ == "__main__":
    sys.exit(main())
'''

body = "import pathlib\nimport sys\n\nFILES = " + json.dumps(
    data, ensure_ascii=False, indent=2) + "\n"

out = root / "tools" / "rebuild_wpf.py"
out.write_text(head + body + tail, encoding="utf-8", newline="\n")
print("生成 %s，包含 %d 个文件" % (out, len(data)))

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ScottPlot;
using ScottPlot.Plottables;
using ScottPlot.TickGenerators;
using Label = System.Windows.Forms.Label;

namespace StockQuery.WinForms
{
    /// <summary>
    /// 详情窗口：第一页“历史股价”展示日行情表格与收盘价折线图；
    /// 第二页“公司资料”保留原有 35 个字段。图表/表格控件在 DetailForm.Designer.cs 中，可用设计器调整。
    /// </summary>
    public partial class DetailForm : Form
    {
        private ApiClient _api;
        private CheckBox _showPrice;
        private CheckBox _manualPriceAxis;
        private NumericUpDown _priceMin;
        private NumericUpDown _priceMax;
        private NumericUpDown _priceInterval;
        private readonly List<MarketHistory> _chartRows = new List<MarketHistory>();
        private Scatter _pricePlot;
        private BarPlot _volumePlot;
        private Label _chartValue;
        private double _lastTickLeft = double.NaN;
        private double _lastTickRight = double.NaN;

        /// <summary>设计器使用的无参构造函数，不要在此访问 _api。</summary>
        public DetailForm()
        {
            InitializeComponent();
            InitializeChartOptions();
        }

        /// <summary>运行时构造函数：注入 API 与公司档案，再加载历史股价。</summary>
        public DetailForm(ApiClient api, Company c) : this()
        {
            _api = api;
            Text = (c.Name ?? "") + "（" + (c.Code ?? "") + "）";
            FillCompany(c);
            LoadMarket(c.CompanyId);
        }

        private void Close_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void FillCompany(Company c)
        {
            int y = 12;
            Add(_panel, "公司 ID", c.CompanyId, ref y);
            Add(_panel, "代码", c.Code, ref y);
            Add(_panel, "交易所", c.Exchange, ref y);
            Add(_panel, "板块", c.Board, ref y);
            Add(_panel, "简称", c.Name, ref y);
            Add(_panel, "全称", c.NameFull, ref y);
            Add(_panel, "英文名", c.NameEn, ref y);
            Add(_panel, "曾用名", c.FormerNames, ref y);
            Add(_panel, "上市日", c.ListDate, ref y);
            Add(_panel, "成立日", c.FoundDate, ref y);
            Add(_panel, "东财行业", c.IndustryEm, ref y);
            Add(_panel, "证监会行业", c.IndustryCsrc, ref y);
            Add(_panel, "省份", c.Province, ref y);
            Add(_panel, "法人", c.LegalPerson, ref y);
            Add(_panel, "董事长", c.Chairman, ref y);
            Add(_panel, "总经理", c.President, ref y);
            Add(_panel, "董秘", c.Secretary, ref y);
            Add(_panel, "实控人", c.ActualController, ref y);
            Add(_panel, "注册资本(万)", Num(c.RegCapitalWan), ref y);
            Add(_panel, "员工数", Num(c.EmpNum), ref y);
            Add(_panel, "审计机构", c.Auditor, ref y);
            Add(_panel, "律所", c.LawFirm, ref y);
            Add(_panel, "网址", c.Website, ref y);
            Add(_panel, "电话", c.Tel, ref y);
            Add(_panel, "邮箱", c.Email, ref y);
            Add(_panel, "办公地址", c.Address, ref y, true);
            Add(_panel, "注册地址", c.RegAddress, ref y, true);
            Add(_panel, "发行价", Num(c.IssuePrice), ref y);
            Add(_panel, "面值", Num(c.ParValue), ref y);
            Add(_panel, "发行数量", Num(c.TotalIssueNum), ref y);
            Add(_panel, "抓取时间", c.FetchedAt, ref y);
            Add(_panel, "原始哈希", c.RawHash, ref y);
            Add(_panel, "来源链接", c.SourceUrl, ref y, true);
            Add(_panel, "简介", c.Profile, ref y, true);
            Add(_panel, "经营范围", c.BusinessScope, ref y, true);
        }

        /// <summary>API 返回按交易日倒序；表格保持倒序，图表反转成时间正序。</summary>
        private void LoadMarket(string companyId)
        {
            if (string.IsNullOrEmpty(companyId)) return;
            try
            {
                List<MarketHistory> rows = _api.GetMarketDaily(companyId, 500);
                if (rows == null || rows.Count == 0)
                {
                    ShowPriceHint("暂无历史股价记录（当前仅回填最近 3 个交易日）");
                    return;
                }

                _gridMarket.DataSource = rows;
                _chartRows.Clear();
                for (int i = rows.Count - 1; i >= 0; i--)
                {
                    MarketHistory r = rows[i];
                    if (r.TradeDate == default(DateTime)) continue;
                    _chartRows.Add(r);
                }
                DrawMarketChart();
                _tabPrice.Text = "历史股价 (" + rows.Count + ")";
            }
            catch (ApiException ex)
            {
                ShowPriceHint("历史股价加载失败：" + ex.Message);
            }
        }

        private void InitializeChartOptions()
        {
            _showPrice = new CheckBox { Text = "显示价格曲线", AutoSize = true, Checked = true, Left = 125, Top = 5 };
            _showPrice.CheckedChanged += delegate { UpdateSeriesVisibility(); };
            _manualPriceAxis = new CheckBox { Text = "自定义价格轴", AutoSize = true, Left = 255, Top = 5 };
            _manualPriceAxis.CheckedChanged += delegate { SetAxisControlsEnabled(); if (!_manualPriceAxis.Checked) ResetPriceAxis(); };
            var minLabel = new Label { Text = "最小", AutoSize = true, Left = 380, Top = 7 };
            var maxLabel = new Label { Text = "最大", AutoSize = true, Left = 490, Top = 7 };
            var intervalLabel = new Label { Text = "刻度间隔", AutoSize = true, Left = 600, Top = 7 };
            _priceMin = CreateAxisInput(415, 0);
            _priceMax = CreateAxisInput(525, 100);
            _priceInterval = CreateAxisInput(665, 1);
            var apply = new Button { Text = "应用", Left = 745, Top = 2, Width = 60, Height = 25 };
            apply.Click += ApplyPriceAxis_Click;
            var options = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoScroll = true };
            _chartOptions.Height = 85;
            _chartOptions.Controls.Add(options);
            options.Controls.AddRange(new Control[] { _showVolume, _showPrice, _manualPriceAxis, minLabel, _priceMin, maxLabel, _priceMax, intervalLabel, _priceInterval, apply });
            _chartValue = new Label { Text = "鼠标指向图表查看交易数据", AutoSize = true, Margin = new Padding(6) };
            options.Controls.Add(_chartValue);
            _chart.MouseMove += Chart_MouseMove;
            _chart.MouseWheel += delegate { if (_chart.IsHandleCreated) _chart.BeginInvoke((Action)UpdateDateTicks); };
            _chart.MouseUp += delegate { UpdateDateTicks(); };
            _chart.Plot.Title("历史收盘价走势");
            _chart.Plot.YLabel("收盘价(元)");
            _chart.Plot.Axes.Right.Label.Text = "成交量(手)";
            _chart.Plot.Font.Automatic();
            SetAxisControlsEnabled();
        }

        private void DrawMarketChart()
        {
            if (_chartRows.Count == 0) { _chart.Refresh(); return; }
            var xs = new double[_chartRows.Count];
            var prices = new double[_chartRows.Count];
            var bars = new List<Bar>();
            for (int i = 0; i < _chartRows.Count; i++)
            {
                MarketHistory row = _chartRows[i];
                xs[i] = i;
                prices[i] = (double)row.Close;
                if (row.Volume.HasValue)
                    bars.Add(new Bar { Position = i, Value = (double)row.Volume.Value, FillColor = ScottPlot.Color.FromHex("#B0C4D5") });
            }
            _volumePlot = _chart.Plot.Add.Bars(bars);
            _volumePlot.Axes.YAxis = _chart.Plot.Axes.Right;
            _pricePlot = _chart.Plot.Add.Scatter(xs, prices);
            _pricePlot.Color = ScottPlot.Colors.DodgerBlue;
            _pricePlot.LineWidth = 2;
            _pricePlot.MarkerSize = 4;
            _chart.Plot.Axes.AutoScale();
            SetVolumeAxisRange();
            UpdateDateTicks();
            UpdateSeriesVisibility();
            _chart.Refresh();
        }

        private void SetVolumeAxisRange()
        {
            double max = 0;
            foreach (MarketHistory row in _chartRows)
                if (row.Volume.HasValue) max = Math.Max(max, (double)row.Volume.Value);
            _chart.Plot.Axes.SetLimitsY(0, max > 0 ? max * 1.1 : 1, _chart.Plot.Axes.Right);
        }

        private void UpdateDateTicks()
        {
            if (_chartRows.Count == 0) return;
            var limits = _chart.Plot.Axes.GetLimits();
            if (limits.Left == _lastTickLeft && limits.Right == _lastTickRight) return;
            _lastTickLeft = limits.Left;
            _lastTickRight = limits.Right;
            int first = Math.Max(0, (int)Math.Ceiling(limits.Left));
            int last = Math.Min(_chartRows.Count - 1, (int)Math.Floor(limits.Right));
            var ticks = new List<Tick>();
            int step = Math.Max(1, (int)Math.Ceiling((last - first + 1) / 10.0));
            for (int i = first; i <= last; i += step)
                ticks.Add(new Tick(i, _chartRows[i].TradeDate.ToString("MM-dd")));
            _chart.Plot.Axes.Bottom.TickGenerator = new NumericManual(ticks.ToArray());
            _chart.Refresh();
        }

        private void UpdateSeriesVisibility()
        {
            if (_pricePlot == null || _volumePlot == null) return;
            _pricePlot.IsVisible = _showPrice.Checked;
            _volumePlot.IsVisible = _showVolume.Checked;
            _chart.Plot.Axes.Right.IsVisible = _showVolume.Checked;
            _chart.Refresh();
        }

        private void Chart_MouseMove(object sender, MouseEventArgs e)
        {
            if (_chartRows.Count == 0) return;
            if (e.Button != MouseButtons.None) UpdateDateTicks();
            Coordinates coordinates = _chart.Plot.GetCoordinates(new Pixel(e.X, e.Y));
            int index = (int)Math.Round(coordinates.X);
            if (index < 0 || index >= _chartRows.Count || Math.Abs(coordinates.X - index) > 0.5)
            {
                _chartValue.Text = "鼠标指向图表查看交易数据";
                return;
            }
            MarketHistory row = _chartRows[index];
            _chartValue.Text = string.Format("{0:yyyy-MM-dd}  收盘价：{1:N2} 元  成交量：{2}", row.TradeDate,
                row.Close, row.Volume.HasValue ? row.Volume.Value.ToString("N0") + " 手" : "无数据");
        }

        private static NumericUpDown CreateAxisInput(int left, decimal value)
        {
            return new NumericUpDown { Left = left, Top = 3, Width = 70, DecimalPlaces = 2, Increment = 0.1m,
                Minimum = 0, Maximum = 1000000, Value = value, Enabled = false };
        }

        private void SetAxisControlsEnabled()
        {
            _priceMin.Enabled = _priceMax.Enabled = _priceInterval.Enabled = _manualPriceAxis.Checked;
        }

        private void ResetPriceAxis()
        {
            _chart.Plot.Axes.Left.TickGenerator = new NumericAutomatic();
            _chart.Plot.Axes.AutoScale();
            SetVolumeAxisRange();
            UpdateDateTicks();
            _chart.Refresh();
        }

        private void ApplyPriceAxis_Click(object sender, EventArgs e)
        {
            if (!_manualPriceAxis.Checked) return;
            if (_priceMin.Value >= _priceMax.Value || _priceInterval.Value <= 0 ||
                (_priceMax.Value - _priceMin.Value) / _priceInterval.Value > 100)
            {
                MessageBox.Show("请确保最大值大于最小值、刻度间隔大于 0，且刻度数不超过 100。", "价格轴设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _chart.Plot.Axes.Left.TickGenerator = new NumericFixedInterval((double)_priceInterval.Value);
            _chart.Plot.Axes.SetLimitsY((double)_priceMin.Value, (double)_priceMax.Value);
            _chart.Refresh();
        }

        private void ShowVolume_CheckedChanged(object sender, EventArgs e)
        {
            UpdateSeriesVisibility();
        }

        private void ShowPriceHint(string message)
        {
            _lblPriceHint.Text = message;
            _lblPriceHint.Visible = true;
        }

        private static string Num(object value)
        {
            return value == null ? "" : Convert.ToString(value);
        }

        private static void Add(Control parent, string label, string value, ref int y, bool multiline = false)
        {
            var lb = new Label
            {
                Text = label,
                Left = 12,
                Top = y + 4,
                Width = 104,
                TextAlign = ContentAlignment.MiddleRight
            };
            var tb = new TextBox
            {
                Left = 124,
                Top = y,
                Width = 600,
                ReadOnly = true,
                Multiline = multiline,
                Height = multiline ? 76 : 24,
                Text = value ?? "",
                BackColor = SystemColors.Window
            };
            parent.Controls.Add(lb);
            parent.Controls.Add(tb);
            y += multiline ? 84 : 30;
        }
    }
}

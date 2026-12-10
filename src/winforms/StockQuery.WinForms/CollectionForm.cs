using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StockQuery.WinForms
{
    public sealed class CompanyCollectionRun
    {
        public string FetchedAt { get; set; }
        public string Source { get; set; }
        public int Total { get; set; }
        public int Ok { get; set; }
        public int Fail { get; set; }
        public string Note { get; set; }
    }

    public sealed class MarketCollectionDay
    {
        public DateTime TradeDate { get; set; }
        public int RowCount { get; set; }
    }

    public sealed class CollectionJob
    {
        public long Id { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string DateRange => StartDate.HasValue && EndDate.HasValue
            ? StartDate.Value.ToString("yyyy-MM-dd") + " 至 " + EndDate.Value.ToString("yyyy-MM-dd") : "";
        public DateTime StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public string Stage { get; set; }
        public string Status { get; set; }
        public int? Collected { get; set; }
        public int? CollectionFailed { get; set; }
        public int? Written { get; set; }
        public int? ImportFailed { get; set; }
        public string Message { get; set; }

        public string StatusText
        {
            get
            {
                switch (Status)
                {
                    case "running": return "执行中";
                    case "success": return "成功";
                    case "partial": return "部分成功";
                    case "failed": return "失败";
                    case "interrupted": return "已中断";
                    default: return Status;
                }
            }
        }

        public string StageText
        {
            get
            {
                switch (Stage)
                {
                    case "queued": return "等待开始";
                    case "security_list": return "获取证券清单";
                    case "collecting": return "采集数据";
                    case "importing": return "写入数据库";
                    case "rebuilding": return "重建行业映射";
                    case "complete": return "完成";
                    default: return Stage;
                }
            }
        }
    }

    internal sealed class CollectionForm : Form
    {
        private readonly ApiClient _api;
        private readonly Timer _timer = new Timer { Interval = 3500 };
        private readonly Button _updateCompany = new Button { Text = "更新基础信息", AutoSize = true, Enabled = false };
        private readonly Button _collectMarket = new Button { Text = "采集股价", AutoSize = true, Enabled = false };
        private readonly DateTimePicker _startDate = CreateDatePicker(DefaultStartDate());
        private readonly DateTimePicker _endDate = CreateDatePicker(DateTime.Today);
        private readonly Label _companySummary = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label _marketSummary = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label _status = new Label { Dock = DockStyle.Bottom, Height = 29, TextAlign = ContentAlignment.MiddleLeft };
        private readonly DataGridView _companyRuns = CreateGrid(
            "FetchedAt", "采集时间", "Source", "来源", "Total", "总数",
            "Ok", "成功", "Fail", "失败", "Note", "备注");
        private readonly DataGridView _marketDays = CreateGrid("TradeDate", "交易日", "RowCount", "记录数");
        private readonly DataGridView _companyJobs = CreateJobGrid(false);
        private readonly DataGridView _marketJobs = CreateJobGrid(true);
        private bool _busy;
        private bool _canStart;
        private bool _hasRecords;
        private long? _runningJob;
        private long _lastCompanyJob;
        private long _lastMarketJob;

        public CollectionForm(ApiClient api)
        {
            _api = api;
            Text = "采集管理";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060, 610);
            MinimumSize = new Size(790, 480);
            AutoScaleMode = AutoScaleMode.Font;
            Padding = new Padding(8);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(CreatePage("基础信息", _companySummary, _companyRuns, _companyJobs, _updateCompany));
            tabs.TabPages.Add(CreatePage("股价行情", _marketSummary, _marketDays, _marketJobs,
                new Label { Text = "开始日期", AutoSize = true, Margin = new Padding(3, 8, 3, 0) }, _startDate,
                new Label { Text = "结束日期", AutoSize = true, Margin = new Padding(3, 8, 3, 0) }, _endDate,
                _collectMarket));

            _marketDays.Columns["TradeDate"].DefaultCellStyle.Format = "yyyy-MM-dd";
            Controls.Add(tabs);
            Controls.Add(_status);
            _updateCompany.Click += async (sender, e) => await StartAsync("company", null);
            _collectMarket.Click += async (sender, e) => await StartMarketAsync();
            Shown += async (sender, e) =>
            {
                _timer.Start();
                await RefreshAsync(true);
            };
            _timer.Tick += async (sender, e) => await RefreshAsync(false);
        }

        private static DateTimePicker CreateDatePicker(DateTime value)
        {
            return new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd",
                Value = value,
                MaxDate = DateTime.Today,
                Width = 118
            };
        }

        private static DateTime DefaultStartDate()
        {
            var date = DateTime.Today;
            var weekdays = 0;
            while (weekdays < 2)
            {
                date = date.AddDays(-1);
                if (date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday)
                    weekdays++;
            }
            return date;
        }

        private TabPage CreatePage(string title, Label summary, DataGridView records, DataGridView jobs, params Control[] actions)
        {
            var page = new TabPage(title) { Padding = new Padding(6) };
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1 };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            toolbar.Controls.AddRange(actions);
            var refresh = new Button { Text = "刷新", AutoSize = true };
            refresh.Click += async (sender, e) => await RefreshAsync(true);
            toolbar.Controls.Add(refresh);
            content.Controls.Add(toolbar, 0, 0);
            content.Controls.Add(summary, 0, 1);
            content.Controls.Add(records, 0, 2);
            content.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                Text = "手动采集任务（最新 100 条）",
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 3);
            content.Controls.Add(jobs, 0, 4);
            page.Controls.Add(content);
            return page;
        }

        private static DataGridView CreateGrid(params string[] columns)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, AutoGenerateColumns = false, ReadOnly = true,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
            };
            for (int i = 0; i < columns.Length; i += 2)
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = columns[i], DataPropertyName = columns[i], HeaderText = columns[i + 1]
                });
            grid.CellToolTipTextNeeded += (sender, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
                    e.ToolTipText = Convert.ToString(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].FormattedValue);
            };
            return grid;
        }

        private static DataGridView CreateJobGrid(bool market)
        {
            var columns = new List<string>
            {
                "StartedAt", "开始时间", "EndedAt", "结束时间",
                "StatusText", "状态", "StageText", "阶段",
                "Collected", "采集成功", "CollectionFailed", "采集失败",
                "Written", market ? "入库行数" : "入库公司", "ImportFailed", "入库错误",
                "Message", "说明"
            };
            if (market) columns.InsertRange(4, new[] { "DateRange", "采集日期范围" });
            var grid = CreateGrid(columns.ToArray());
            grid.Columns["StartedAt"].DefaultCellStyle.Format = "yyyy-MM-dd HH:mm:ss";
            grid.Columns["EndedAt"].DefaultCellStyle.Format = "yyyy-MM-dd HH:mm:ss";
            grid.Columns["Message"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns["Message"].MinimumWidth = 140;
            return grid;
        }

        private async Task RefreshAsync(bool records)
        {
            if (_busy || IsDisposed) return;
            _busy = true;
            try
            {
                await LoadAsync(records);
            }
            catch (ApiException ex)
            {
                if (!IsDisposed)
                {
                    _status.Text = ex.Message;
                    _canStart = false;
                }
            }
            finally
            {
                _busy = false;
                if (!IsDisposed) SetStartEnabled(_canStart);
            }
        }

        private async Task LoadAsync(bool records)
        {
            var companyJobs = Task.Run(() => _api.GetCollectionJobs("company"));
            var marketJobs = Task.Run(() => _api.GetCollectionJobs("market"));
            await Task.WhenAll(companyJobs, marketJobs);
            if (IsDisposed) return;

            var company = companyJobs.Result.FirstOrDefault();
            var market = marketJobs.Result.FirstOrDefault();
            var running = companyJobs.Result.Concat(marketJobs.Result).FirstOrDefault(job => job.Status == "running");
            var runningId = running == null ? (long?)null : running.Id;
            long companyId = company == null ? 0 : company.Id;
            long marketId = market == null ? 0 : market.Id;
            bool changed = runningId != _runningJob || companyId != _lastCompanyJob || marketId != _lastMarketJob;

            if (records || changed || runningId.HasValue)
            {
                _companyJobs.DataSource = companyJobs.Result;
                _marketJobs.DataSource = marketJobs.Result;
            }
            _canStart = running == null;
            _status.Text = running == null ? "当前无运行中的采集任务"
                : "采集任务 #" + running.Id + " · " + running.StageText;

            if (records || changed || !_hasRecords)
            {
                var stats = Task.Run(() => _api.GetStats());
                var runs = Task.Run(() => _api.GetCompanyCollectionRuns());
                var days = Task.Run(() => _api.GetMarketCollectionDays());
                await Task.WhenAll(stats, runs, days);
                if (IsDisposed) return;

                _companyRuns.DataSource = runs.Result;
                _marketDays.DataSource = days.Result;
                _companySummary.Text = "当前入库公司 " + stats.Result.Total + " 家　　最近采集 "
                    + (string.IsNullOrWhiteSpace(stats.Result.LatestFetchedAt) ? "暂无记录" : stats.Result.LatestFetchedAt)
                    + "　　历史采集批次";
                _marketSummary.Text = "已入库交易日 " + days.Result.Count + " 天";
                _hasRecords = true;
            }
            _runningJob = runningId;
            _lastCompanyJob = companyId;
            _lastMarketJob = marketId;
        }

        private void SetStartEnabled(bool enabled)
        {
            enabled = enabled && !_busy;
            _updateCompany.Enabled = _collectMarket.Enabled = _startDate.Enabled = _endDate.Enabled = enabled;
        }

        private async Task StartMarketAsync()
        {
            if (_startDate.Value.Date > _endDate.Value.Date)
            {
                MessageBox.Show(this, "开始日期不能晚于结束日期。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_busy) return;
            _busy = true;
            SetStartEnabled(false);
            try
            {
                var dates = await Task.Run(() => _api.GetMarketCollectionDays());
                var existing = dates.Where(x => x.TradeDate.Date >= _startDate.Value.Date &&
                    x.TradeDate.Date <= _endDate.Value.Date).OrderBy(x => x.TradeDate).ToList();
                string overlap = "";
                if (existing.Count > 0)
                {
                    string datesText = string.Join("、", existing.Take(15).Select(x => x.TradeDate.ToString("yyyy-MM-dd")));
                    if (existing.Count > 15) datesText += " 等";
                    overlap = "\r\n\r\n已有 " + existing.Count + " 个交易日采集记录（" + datesText +
                        "），继续后会重新采集并更新已有记录。";
                }
                if (MessageBox.Show(this,
                    "采集 " + _startDate.Value.ToString("yyyy-MM-dd") + " 至 " +
                    _endDate.Value.ToString("yyyy-MM-dd") + " 的股价行情？" + overlap,
                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
                await SubmitAsync("market", _startDate.Value.Date, _endDate.Value.Date);
            }
            catch (ApiException ex)
            {
                if (!IsDisposed)
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _busy = false;
                if (!IsDisposed) await RefreshAsync(false);
            }
        }

        private async Task StartAsync(string type, DateTime? startDate = null, DateTime? endDate = null)
        {
            if (_busy) return;
            string action = startDate.HasValue
                ? "采集 " + startDate.Value.ToString("yyyy-MM-dd") + " 至 " + endDate.Value.ToString("yyyy-MM-dd") + " 的股价行情"
                : "更新公司基础信息";
            if (MessageBox.Show(this, "开始" + action + "？有效数据将自动入库。", Text,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK || _busy)
                return;

            _busy = true;
            SetStartEnabled(false);
            try
            {
                await SubmitAsync(type, startDate, endDate);
            }
            finally
            {
                _busy = false;
                if (!IsDisposed) await RefreshAsync(false);
            }
        }

        private async Task SubmitAsync(string type, DateTime? startDate, DateTime? endDate)
        {
            _status.Text = "正在提交任务…";
            try
            {
                await Task.Run(() => _api.StartCollection(type, startDate, endDate));
                if (!IsDisposed) await LoadAsync(true);
            }
            catch (ApiException ex)
            {
                if (!IsDisposed)
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}

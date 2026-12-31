using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScottPlot;
using ScottPlot.TickGenerators;
using StockQuery.Wpf.Charting;
using StockQuery.Wpf.Services;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Views;

public partial class MarketDeviationView : UserControl
{
    private static readonly Color TurnoverColor = Color.FromHex("#7751CE");
    private static readonly Color RatioColor = Color.FromHex("#00865E");
    private static readonly Color SourceMarkerColor = Color.FromHex("#B45309");
    private readonly HorizontalDataBoundary _boundary = new();
    private MarketDeviationViewModel? _vm;
    private int _hoverIndex = -1;

    public MarketDeviationView()
    {
        InitializeComponent();
        DeviationPlot.Plot.Axes.Rules.Add(_boundary);
        ChartWheelZoom.Attach(DeviationPlot, afterZoom: zoomX =>
        {
            HideReadout();
            if (zoomX && _vm?.Series?.Points is { } points)
                ChartWheelZoom.UpdateIndexTicks(DeviationPlot.Plot, 0, points.Count - 1,
                    i => points[i].Date.ToString("yyyy-MM-dd"));
        }, canZoom: () => _vm?.Series?.Points.Count > 0);
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        DataContextChanged += (_, _) => { if (IsLoaded) { Detach(); Attach(); } };
    }

    private void Attach()
    {
        if (DataContext is not MarketDeviationViewModel vm || ReferenceEquals(vm, _vm)) return;
        _vm = vm;
        vm.PropertyChanged += OnViewModelChanged;
        Render();
    }

    private void Detach()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = null;
        HideReadout();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MarketDeviationViewModel.Series)) Render();
        else if (e.PropertyName is nameof(MarketDeviationViewModel.IsBusy) or nameof(MarketDeviationViewModel.ErrorText))
            UpdateChartMessage();
    }

    private void UpdateChartMessage()
    {
        ChartMessage.Text = _vm?.Series is not null ? "" : _vm?.IsBusy == true ? "正在查询…"
            : _vm?.ErrorText.Length > 0 ? "" : "选择日期后查询偏离度。";
    }

    private void Render()
    {
        HideReadout();
        UpdateChartMessage();
        var plot = DeviationPlot.Plot;
        plot.Clear();
        // Leave room to draw the date label centered on the last data point.
        plot.Axes.Right.MinimumSize = 36;
        var points = _vm?.Series?.Points ?? [];
        _boundary.SetCount(points.Count);
        DeviationPlot.Visibility = points.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        if (points.Count == 0) return;

        var zero = plot.Add.HorizontalLine(0);
        zero.Color = Color.FromHex("#94A3B8");
        zero.LinePattern = LinePattern.Dashed;
        var xs = new List<double>();
        var ys = new List<double>();
        var markerXs = new List<double>();
        var markerYs = new List<double>();
        double min = 0, max = 0;

        void DrawSeries(Func<MarketDeviationPoint, decimal?> value, Color color)
        {
            void DrawSegment()
            {
                if (xs.Count == 0) return;
                var line = plot.Add.Scatter(xs.ToArray(), ys.ToArray());
                line.Color = color;
                line.LineWidth = 2;
                line.MarkerSize = xs.Count == 1 ? 5 : 0;
                xs.Clear();
                ys.Clear();
            }

            for (int i = 0; i < points.Count; i++)
            {
                if (value(points[i]) is not decimal change)
                {
                    DrawSegment();
                    continue;
                }
                double y = (double)change;
                xs.Add(i);
                ys.Add(y);
                min = Math.Min(min, y);
                max = Math.Max(max, y);
                if (points[i].DifferentSource)
                {
                    markerXs.Add(i);
                    markerYs.Add(y);
                }
            }
            DrawSegment();
        }
        DrawSeries(p => p.TurnoverChangePct, TurnoverColor);
        DrawSeries(p => p.RatioChangePct, RatioColor);
        if (markerXs.Count > 0)
        {
            var markers = plot.Add.Scatter(markerXs.ToArray(), markerYs.ToArray());
            markers.Color = SourceMarkerColor;
            markers.LineWidth = 0;
            markers.MarkerShape = MarkerShape.FilledDiamond;
            markers.MarkerSize = 7;
        }

        int last = points.Count - 1;
        int step = Math.Max(1, (int)Math.Ceiling(last / 7.0));
        var ticks = new List<Tick>();
        for (int i = 0; i < last; i += step)
            ticks.Add(new Tick(i, points[i].Date.ToString("yyyy-MM-dd")));
        if (ticks.Count > 1 && last - ticks[^1].Position < step * 0.65) ticks.RemoveAt(ticks.Count - 1);
        ticks.Add(new Tick(last, points[last].Date.ToString("yyyy-MM-dd")));
        plot.Axes.Bottom.TickGenerator = new NumericManual(ticks.ToArray());
        plot.Axes.SetLimitsX(-0.5, last + 0.5);
        double pad = Math.Max(0.1, (max - min) * 0.08);
        plot.Axes.SetLimitsY(min - pad, max + pad);
        DeviationPlot.Refresh();
    }

    private void PlotMouseMove(object sender, MouseEventArgs e)
    {
        if (_vm?.Series is not { } result || e.LeftButton == MouseButtonState.Pressed
            || e.RightButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed)
        {
            HideReadout();
            return;
        }

        var plot = DeviationPlot.Plot;
        var p = e.GetPosition(DeviationPlot);
        double scale = DeviationPlot.DisplayScale;
        var pixel = new Pixel((float)(p.X * scale), (float)(p.Y * scale));
        var area = plot.LastRender.DataRect;
        if (!area.Contains(pixel.X, pixel.Y))
        {
            HideReadout();
            return;
        }

        double x = plot.GetCoordinates(pixel).X;
        if (!double.IsFinite(x)) { HideReadout(); return; }
        int index = Math.Clamp((int)Math.Round(x), 0, result.Points.Count - 1);
        double markerX = plot.GetPixel(new Coordinates(index, 0)).X;
        if (markerX < area.Left || markerX > area.Right) { HideReadout(); return; }

        if (index != _hoverIndex)
        {
            UpdateReadout(result, result.Points[index]);
            _hoverIndex = index;
        }
        double guideX = markerX / scale;
        HoverGuide.X1 = HoverGuide.X2 = guideX;
        HoverGuide.Y1 = area.Top / scale;
        HoverGuide.Y2 = area.Bottom / scale;
        HoverLayer.Visibility = Visibility.Visible;

        const double gap = 12;
        const double cardHeight = 150;
        double width = HoverLayer.ActualWidth;
        double height = HoverLayer.ActualHeight;
        double left = guideX + gap + HoverCard.Width <= width ? guideX + gap : guideX - gap - HoverCard.Width;
        double top = p.Y + gap + cardHeight <= height ? p.Y + gap : p.Y - gap - cardHeight;
        Canvas.SetLeft(HoverCard, Math.Clamp(left, 0, Math.Max(0, width - HoverCard.Width)));
        Canvas.SetTop(HoverCard, Math.Clamp(top, 0, Math.Max(0, height - cardHeight)));
    }

    private void UpdateReadout(MarketDeviationSeries result, MarketDeviationPoint point)
    {
        static string Change(decimal? amount, string unit) => amount is decimal value
            ? value.ToString("+0.00;-0.00;0.00") + unit : "—";

        HoverDate.Text = point.Date.ToString("yyyy-MM-dd");
        HoverTurnover.Text = "成交额变化率  " + Change(point.TurnoverChangePct, "%");
        HoverRatio.Text = "成交额／市值比变化率  " + Change(point.RatioChangePct, "%");
        HoverDeviation.Text = "偏离度  " + Change(point.DeviationPoints, " 个百分点");
        HoverBaseSource.Text = "基准日来源  " + MarketDeviation.SourceName(result.BaseSource);
        HoverDaySource.Text = "当天来源  " + MarketDeviation.SourceName(point.Source);
        HoverSourceWarning.Visibility = point.DifferentSource ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PlotMouseLeave(object sender, MouseEventArgs e) => HideReadout();

    private void HideReadout()
    {
        _hoverIndex = -1;
        HoverLayer.Visibility = Visibility.Hidden;
    }
}

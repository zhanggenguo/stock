import { useMemo } from 'react';
import { Card, Empty } from 'antd';
import { BarChartOutlined, PercentageOutlined, TransactionOutlined } from '@ant-design/icons';
import type { EChartsOption } from 'echarts';
import ChartSurface from '../../components/charts/ChartSurface';
import type { StatisticsPoint } from './types';

const trillion = 1e12;
type Series = { name: string; color: string; values: (number | null)[] };

const sourceNames: Record<string, string> = {
  OFFICIAL: '交易所', TDX: '通达信', MIXED: '交易所与通达信', STOCK: '逐股汇总（可能不完整）',
};

function option(dates: string[], series: Series[], unit: string, sources?: (string | null)[]): EChartsOption {
  const shortRange = dates.length > 0 &&
    Date.parse(dates[dates.length - 1]) - Date.parse(dates[0]) <= 180 * 86400000;
  return {
    animationDuration: 350,
    aria: { enabled: true },
    color: series.map(s => s.color),
    tooltip: sources ? { trigger: 'axis', formatter: params => {
      const entries = Array.isArray(params) ? params : [params];
      const index = entries[0]?.dataIndex;
      const source = sources[index] ? sourceNames[sources[index]!] : undefined;
      return [dates[index] ?? '', ...entries.map(p => {
        const value = p.value;
        return p.seriesName + '：' + (value == null || !Number.isFinite(Number(value)) ? '—' : Number(value).toFixed(2) + ' ' + unit);
      }), source ? '成交额来源：' + source : ''].filter(Boolean).join('<br/>');
    } } : { trigger: 'axis', valueFormatter: value => value == null || !Number.isFinite(Number(value))
      ? '—' : Number(value).toFixed(2) + ' ' + unit },
    legend: { top: 0, right: 4, itemWidth: 14, itemHeight: 7, textStyle: { color: '#64748b', fontSize: 11 }, data: series.map(s => s.name) },
    grid: { left: 48, right: 24, top: 26, bottom: 26 },
    xAxis: { type: 'category', boundaryGap: false, data: dates, axisLabel: { color: '#687b94', fontSize: 11, margin: 6, hideOverlap: true, formatter: (v: string) => shortRange ? v.slice(5) : v.slice(0, 7) },
      axisLine: { lineStyle: { color: '#dce5ef' } }, splitLine: { show: false } },
    yAxis: { type: 'value', scale: true, axisLabel: { color: '#687b94', fontSize: 11, margin: 6, formatter: (v: number) => v + (unit === '%' ? '%' : '') },
      splitLine: { lineStyle: { color: '#e9eef5' } } },
    series: series.map(s => ({ name: s.name, type: 'line', data: s.values,
      showSymbol: dates.length <= 60 || s.values.some((v, i, a) => v != null && a[i - 1] == null && a[i + 1] == null), symbolSize: 4,
      connectNulls: false, smooth: false, lineStyle: { width: 2.4 }, areaStyle: { opacity: 0.09 } })),
  };
}

export default function StatisticsCharts({ items, active }: { items: StatisticsPoint[]; active: boolean }) {
  const charts = useMemo(() => {
    const dates = items.map(p => p.tradeDate.slice(0, 10));
    const money = (v: number | null) => v == null ? null : v / trillion;
    const definitions = [
      { title: '市场市值走势', unit: '万亿元', color: '#197cf4', icon: <BarChartOutlined />, series: [
        { name: '总市值', color: '#197cf4', values: items.map(p => money(p.totalCap)) },
        { name: '流通市值', color: '#54b5f8', values: items.map(p => money(p.floatCap)) }] },
      { title: '成交额走势', unit: '万亿元', color: '#9471ee', icon: <TransactionOutlined />, series: [
        { name: '成交额', color: '#9471ee', values: items.map(p => money(p.turnoverAmount)) }] },
      { title: '成交额 / 市值比', unit: '%', color: '#10bd7e', icon: <PercentageOutlined />, series: [
        { name: '成交额 / 总市值', color: '#10bd7e', values: items.map(p => p.turnoverToCapPct) }] },
    ];
    return definitions.map((d, i) => ({ ...d, hasData: d.series.some(s => s.values.some(v => v != null)),
      option: option(dates, d.series, d.unit, i > 0 ? items.map(p => p.turnoverSource) : undefined) }));
  }, [items]);
  return <div className="chart-grid">
    {charts.map((c, i) => <Card key={c.title} className={'chart-card' + (i === 0 ? ' chart-wide' : '')}
      title={<span className="chart-title"><span style={{ color: c.color }}>{c.icon}</span>{c.title}</span>}
      extra={<span className="chart-unit">单位：{c.unit}</span>}>
      {c.hasData ? <ChartSurface option={c.option} active={active} label={c.title} /> :
        <div className="chart-empty"><Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="该指标暂无完整官方数据" /></div>}
    </Card>)}
  </div>;
}

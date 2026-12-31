import { useState } from 'react';
import { Alert, Button, Spin } from 'antd';
import DateRangeFilter from './DateRangeFilter';
import StatisticsCharts from './StatisticsCharts';
import { presetRange } from './dateRange';
import { useMarketStatistics } from './useMarketStatistics';

export default function StatisticsPage({ active }: { active: boolean }) {
  const [range, setRange] = useState(() => presetRange('3y'));
  const { state, retry } = useMarketStatistics(range);
  return <section className="statistics-page" aria-label="统计数据">
    <DateRangeFilter range={range} onApply={setRange} />
    {state.status === 'loading' && <div className="query-state"><Spin tip="正在查询统计数据"><div className="spin-space" /></Spin></div>}
    {state.status === 'error' && <Alert type="error" showIcon message={state.message}
      description="请检查本机 API 和数据库是否可用。" action={<Button onClick={retry}>重试</Button>} />}
    {state.status === 'success' && (state.data.items.length === 0
      ? <Alert type="info" showIcon message="所选范围内暂无沪深统计数据" />
      : <>
        {state.data.items.some(p => p.totalCap == null || p.turnoverAmount == null || p.floatCap == null) &&
          <Alert className="partial-alert" type="warning" showIcon message="部分日期的数据不完整，缺失指标在图中留空。" />}
        <StatisticsCharts items={state.data.items} active={active} />
      </>)}
    <p className="data-note">市值采用沪深官方汇总。成交额优先交易所，缺失时使用通达信或逐股汇总。逐股汇总可能不完整，来源可在图表提示中查看。</p>
  </section>;
}

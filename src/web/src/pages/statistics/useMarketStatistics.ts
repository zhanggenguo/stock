import { useEffect, useState } from 'react';
import type { DateRange, StatisticsResult } from './types';

type QueryState = { status: 'loading' } | { status: 'error'; message: string } |
  { status: 'success'; data: StatisticsResult };

export function useMarketStatistics({ from, to }: DateRange) {
  const [state, setState] = useState<QueryState>({ status: 'loading' });
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    let current = true;
    setState({ status: 'loading' });
    const timer = window.setTimeout(() => controller.abort(), 30000);
    const params = new URLSearchParams({ from, to });
    fetch('/api/market/statistics?' + params, { signal: controller.signal })
      .then(async response => {
        if (!response.ok) throw new Error('查询失败（HTTP ' + response.status + '）');
        return await response.json() as StatisticsResult;
      })
      .then(data => { if (current) setState({ status: 'success', data }); })
      .catch(error => {
        if (current) setState({ status: 'error', message: controller.signal.aborted
          ? '查询超时，请重试。' : error instanceof Error ? error.message : '查询失败，请重试。' });
      })
      .finally(() => window.clearTimeout(timer));
    return () => { current = false; window.clearTimeout(timer); controller.abort(); };
  }, [from, to, attempt]);
  return { state, retry: () => setAttempt(n => n + 1) };
}

import { useState } from 'react';
import { Alert, Button, Select } from 'antd';
import { chinaToday, customRange, presetRange } from './dateRange';
import type { DateRange } from './types';

const presets = [
  { value: '30', label: '最近 30 天' }, { value: '60', label: '最近 60 天' },
  { value: '120', label: '最近 120 天' }, { value: '1y', label: '最近 1 年' },
  { value: '2y', label: '最近 2 年' }, { value: '3y', label: '最近 3 年' },
  { value: 'custom', label: '自定义' },
];
export default function DateRangeFilter({ range, onApply }: { range: DateRange; onApply: (range: DateRange) => void }) {
  const [mode, setMode] = useState('3y');
  const [startYear, setStartYear] = useState(Number(range.from.slice(0, 4)));
  const [startMonth, setStartMonth] = useState(Number(range.from.slice(5, 7)));
  const [endYear, setEndYear] = useState(Number(range.to.slice(0, 4)));
  const [endMonth, setEndMonth] = useState(Number(range.to.slice(5, 7)));
  const [error, setError] = useState('');
  const currentYear = Number(chinaToday().slice(0, 4));
  const years = Array.from({ length: currentYear - 1989 }, (_, i) => ({
    value: currentYear - i, label: (currentYear - i) + ' 年',
  }));
  const months = Array.from({ length: 12 }, (_, i) => ({ value: i + 1, label: (i + 1) + ' 月' }));
  const change = (value: string) => {
    setMode(value); setError('');
    if (value === 'custom') {
      setStartYear(Number(range.from.slice(0, 4))); setStartMonth(Number(range.from.slice(5, 7)));
      setEndYear(Number(range.to.slice(0, 4))); setEndMonth(Number(range.to.slice(5, 7)));
    } else onApply(presetRange(value));
  };
  const apply = () => {
    const next = customRange(startYear, startMonth, endYear, endMonth);
    if (!next) { setError('请选择有效的起止年月，开始月份不能晚于结束月份，且不能选择未来月份。'); return; }
    setError(''); onApply(next);
  };
  return <div className="filter-section">
    <div className="filters">
      <label htmlFor="range-select">查询区间</label>
      <Select id="range-select" value={mode} options={presets} onChange={change} style={{ width: 145 }} />
      {mode === 'custom' && <>
        <Select aria-label="开始年份" value={startYear} options={years} onChange={setStartYear} style={{ width: 100 }} />
        <Select aria-label="开始月份" value={startMonth} options={months} onChange={setStartMonth} style={{ width: 76 }} />
        <span>至</span>
        <Select aria-label="结束年份" value={endYear} options={years} onChange={setEndYear} style={{ width: 100 }} />
        <Select aria-label="结束月份" value={endMonth} options={months} onChange={setEndMonth} style={{ width: 76 }} />
        <Button type="primary" onClick={apply}>应用范围</Button>
      </>}
      <span className="range-caption">{range.from} 至 {range.to}</span>
    </div>
    {error && <Alert type="error" showIcon message={error} />}
  </div>;
}

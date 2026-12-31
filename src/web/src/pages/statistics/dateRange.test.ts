import { describe, expect, it } from 'vitest';
import { chinaToday, customRange, presetRange } from './dateRange';

describe('统计日期范围', () => {
  it('按中国标准时间计算当天', () => {
    expect(chinaToday(new Date('2026-01-01T17:00:00Z'))).toBe('2026-01-02');
  });
  it('自然日包含当天并跨月', () => {
    expect(presetRange('30', '2026-03-01')).toEqual({ from: '2026-01-31', to: '2026-03-01' });
  });
  it('日历年处理闰日', () => {
    expect(presetRange('1y', '2024-02-29')).toEqual({ from: '2023-02-28', to: '2024-02-29' });
  });
  it('自定义使用月边界并截断当月', () => {
    expect(customRange(2024, 2, 2024, 2, '2024-03-15')).toEqual({ from: '2024-02-01', to: '2024-02-29' });
    expect(customRange(2024, 2, 2024, 3, '2024-03-15')).toEqual({ from: '2024-02-01', to: '2024-03-15' });
    expect(customRange(2024, 4, 2024, 3, '2024-03-15')).toBeNull();
    expect(customRange(2024, 2, 2024, 4, '2024-03-15')).toBeNull();
  });
});

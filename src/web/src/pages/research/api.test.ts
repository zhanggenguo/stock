import { describe, expect, it } from 'vitest';
import { dateText, entityPath, moneyYi, queryUrl } from './api';

describe('查询与显示', () => {
  it('编码查询参数并省略空条件', () => {
    expect(queryUrl('/api/fund', { keyword: '基金 & A', page: 1, fundType: undefined }))
      .toBe('/api/fund?keyword=%E5%9F%BA%E9%87%91+%26+A&page=1');
    expect(entityPath('/holders', '甲/乙')).toBe('/holders/%E7%94%B2%2F%E4%B9%99');
  });
  it('保留缺失值并转换金额单位', () => {
    expect(moneyYi(null)).toBe('—');
    expect(moneyYi(100000000)).toBe('1 亿');
    expect(dateText('2026-01-02T00:00:00')).toBe('2026-01-02');
  });
});

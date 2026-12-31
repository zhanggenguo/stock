import { describe, expect, it } from 'vitest';
import { categoryFor, dataCategories, homePath, isEnabled, menuPathFor, pageFor, pages } from './menu';

describe('五类数据导航', () => {
  it('按业务顺序展示五类数据，市场统计归属企业与证券', () => {
    expect(dataCategories.map(c => c.key)).toEqual(['macro', 'money', 'property', 'industry', 'securities']);
    expect(homePath).toBe('/statistics');
    expect(categoryFor(homePath)?.key).toBe('securities');
    const children = dataCategories.flatMap(c => [...c.children]);
    expect(children.filter(c => 'path' in c).map(c => 'path' in c ? c.path : ''))
      .toEqual(['/industries', '/statistics', '/companies', '/holders', '/funds']);
    expect(new Set(children.map(c => c.key)).size).toBe(children.length);
  });
  it('待接入项不可导航，已有页面地址保持可用', () => {
    for (const category of dataCategories)
      for (const child of category.children)
        expect(isEnabled(child.key)).toBe('path' in child);
    expect(pages.every(p => isEnabled(p.path))).toBe(true);
    expect(isEnabled('/overview')).toBe(true);
  });
  it('实体页归属对应菜单，且可恢复编码后的标识', () => {
    const path = '/holders/' + encodeURIComponent('某股东');
    expect(isEnabled(path)).toBe(true);
    expect(menuPathFor(path)).toBe('/holders');
    expect(pageFor(path)?.title).toBe('股东 · 某股东');
    expect(categoryFor('/industries')?.key).toBe('industry');
    expect(isEnabled('/companies/a/b')).toBe(false);
  });
});

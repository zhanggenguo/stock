import { describe, expect, it } from 'vitest';
import { closePage, parseLayout } from './layoutState';

describe('布局状态', () => {
  it('恢复时过滤无效页签并保留固定页', () => {
    expect(parseLayout(JSON.stringify({ version: 1, opened: ['/statistics', '/statistics', '/bad'],
      lastPath: '/statistics', collapsed: true }))).toEqual({
      version: 1, opened: ['/statistics'], lastPath: '/statistics', collapsed: true,
    });
    expect(parseLayout('{broken').opened).toEqual(['/statistics']);
    expect(parseLayout('{"version":2}').lastPath).toBe('/statistics');
  });
  it('关闭活动页切回相邻页，固定页不能关闭', () => {
    expect(closePage(['/statistics', '/overview'], '/overview', '/overview'))
      .toEqual({ opened: ['/statistics'], active: '/statistics' });
    expect(closePage(['/statistics', '/overview'], '/statistics', '/overview').opened)
      .toEqual(['/statistics', '/overview']);
  });
  it('保留旧版已打开的概览与活动页', () => {
    expect(parseLayout('{"version":1,"opened":["/overview","/statistics"],"lastPath":"/overview","collapsed":true}'))
      .toEqual({ version: 1, opened: ['/statistics', '/overview'], lastPath: '/overview', collapsed: true });
  });
});

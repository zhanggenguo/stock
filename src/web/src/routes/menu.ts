// 已接入页面保留原地址，旧概览页仍可从已保存的页签访问。
export const pages = [
  { path: '/statistics', title: '市场统计', category: 'securities', fixed: true },
  { path: '/overview', title: '市场概览', category: null, fixed: false },
  { path: '/companies', title: '公司与个股', category: 'securities', fixed: false },
  { path: '/industries', title: '行业与公司', category: 'industry', fixed: false },
  { path: '/holders', title: '股东透视', category: 'securities', fixed: false },
  { path: '/funds', title: '基金', category: 'securities', fixed: false },
] as const;

type EntityPath = `/companies/${string}` | `/holders/${string}` | `/funds/${string}`;
export type PagePath = typeof pages[number]['path'] | EntityPath;
export const homePath: PagePath = '/statistics';
const entityPattern = /^\/(companies|holders|funds)\/[^/]{1,200}$/;
export const isEnabled = (path: string): path is PagePath =>
  pages.some(page => page.path === path) || entityPattern.test(path);
export const pageFor = (path: string) => {
  const page = pages.find(item => item.path === path);
  if (page) return page;
  if (!entityPattern.test(path)) return undefined;
  const [, group, id] = path.split('/');
  const title = group === 'companies' ? '个股' : group === 'holders' ? '股东' : '基金';
  let name = id;
  try { name = decodeURIComponent(id); } catch { /* 保留原始标识 */ }
  return { path, title: title + ' · ' + name, category: 'securities' as const, fixed: false };
};
export const menuPathFor = (path: string) => {
  const match = path.match(entityPattern);
  return match ? '/' + match[1] : path;
};

// 待接入项仅用于展示规划，不创建可导航的地址。
export const dataCategories = [
  { key: 'macro', title: '宏观经济数据', children: [
    { key: 'growth', title: '经济增长' },
    { key: 'prices', title: '价格与景气' },
    { key: 'population', title: '就业与居民' },
    { key: 'consumption', title: '消费与外贸' },
  ] },
  { key: 'money', title: '货币金融数据', children: [
    { key: 'credit', title: '货币与信用' },
    { key: 'rates', title: '利率与国债' },
    { key: 'fx', title: '汇率' },
    { key: 'debt', title: '债务结构' },
  ] },
  { key: 'property', title: '房地产与资产价格', children: [
    { key: 'housing', title: '城市房价与租金' },
    { key: 'land', title: '成交与土地' },
    { key: 'affordability', title: '住房负担能力' },
  ] },
  { key: 'industry', title: '行业产业数据', children: [
    { key: 'operations', title: '产业运行' },
    { key: 'investment', title: '投资与贸易' },
    { key: 'competition', title: '竞争格局' },
    { key: '/industries', title: '行业与公司', path: '/industries' },
  ] },
  { key: 'securities', title: '企业与证券数据', children: [
    { key: '/statistics', title: '市场统计', path: '/statistics' },
    { key: '/companies', title: '公司与个股', path: '/companies' },
    { key: '/holders', title: '股东透视', path: '/holders' },
    { key: '/funds', title: '基金', path: '/funds' },
  ] },
] as const;

export const categoryFor = (path: string) => {
  const category = pageFor(path)?.category;
  return dataCategories.find(item => item.key === category);
};

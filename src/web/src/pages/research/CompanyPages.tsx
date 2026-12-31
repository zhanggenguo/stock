import { useMemo, useState } from 'react';
import { Descriptions, Empty, Input, Select, Table, Tabs, Tree } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { EChartsOption } from 'echarts';
import ChartSurface from '../../components/charts/ChartSurface';
import { presetRange } from '../statistics/dateRange';
import { QueryStatus } from './ResearchPage';
import { dateText, entityPath, moneyYi, numberText, queryUrl, useQuery,
  type Company, type Daily, type Industry, type OpenPage, type PageResult, type Shareholder, type Shareholders } from './api';

function CompanyList({ industryId, onOpen }: { industryId?: string; onOpen: OpenPage }) {
  const [keyword, setKeyword] = useState('');
  const [exchange, setExchange] = useState<string>();
  const [page, setPage] = useState(1);
  const [size, setSize] = useState(50);
  const result = useQuery<PageResult<Company>>(queryUrl('/api/company/paged',
    { keyword, exchange, industryId, page, pageSize: size }));
  const columns: ColumnsType<Company> = [
    { title: '代码', dataIndex: 'code', width: 95 },
    { title: '公司名称', render: (_, row) => <a onClick={() => onOpen(entityPath('/companies', row.companyId))}>{row.name}</a> },
    { title: '交易所', dataIndex: 'exchange', width: 85 },
    { title: '行业', dataIndex: 'industryEm' },
    { title: '上市日期', dataIndex: 'listDate', width: 115, render: dateText },
  ];
  return <>
    <div className="research-filters">
      <Input.Search placeholder="公司名称或代码" allowClear onSearch={v => { setKeyword(v.trim()); setPage(1); }} />
      <Select allowClear placeholder="全部交易所" value={exchange} style={{ width: 130 }}
        options={['SSE', 'SZSE', 'BSE'].map(value => ({ value, label: value }))}
        onChange={v => { setExchange(v); setPage(1); }} />
    </div>
    <QueryStatus {...result} />
    {!result.error && <Table<Company> rowKey="companyId" size="small" columns={columns} loading={result.loading}
      dataSource={result.data?.items} pagination={{ current: page, pageSize: size, total: result.data?.total ?? 0,
        showSizeChanger: true, onChange: (p, s) => { setPage(p); setSize(s); } }} />}
  </>;
}

type TreeItem = { key: string; title: string; children?: TreeItem[] };
function industryTree(nodes: Industry[]): TreeItem[] {
  const map = new Map<string, TreeItem>(nodes.map(n => [n.industryId,
    { key: n.industryId, title: n.name + ' (' + n.totalCount + ')' }]));
  const roots: TreeItem[] = [];
  for (const node of nodes) {
    const item = map.get(node.industryId)!;
    const parent = node.parentId ? map.get(node.parentId) : undefined;
    if (parent && node.parentId !== node.industryId) (parent.children ??= []).push(item);
    else roots.push(item);
  }
  return roots;
}
function Industries({ onOpen }: { onOpen: OpenPage }) {
  const result = useQuery<Industry[]>('/api/industry/tree');
  const [selected, setSelected] = useState<string>();
  const tree = useMemo(() => industryTree(result.data ?? []), [result.data]);
  return <div className="industry-layout">
    <aside><h3>东方财富行业</h3><a onClick={() => setSelected(undefined)}>全部行业</a>
      <QueryStatus {...result} />
      <Tree treeData={tree} selectedKeys={selected ? [selected] : []} onSelect={keys => setSelected(keys[0]?.toString())} />
    </aside>
    <div><h3>{result.data?.find(n => n.industryId === selected)?.name ?? '全部公司'}</h3>
      <CompanyList key={selected ?? 'all'} industryId={selected} onOpen={onOpen} /></div>
  </div>;
}
function DailyHistory({ id }: { id: string }) {
  const range = useMemo(() => presetRange('1y'), []);
  const result = useQuery<Daily[]>(queryUrl('/api/market/daily', { companyId: id, ...range, limit: 500 }));
  const rows = useMemo(() => [...(result.data ?? [])].reverse(), [result.data]);
  const option = useMemo<EChartsOption>(() => ({
    tooltip: { trigger: 'axis' }, grid: { left: 55, right: 25, top: 20, bottom: 35 },
    xAxis: { type: 'category', data: rows.map(r => dateText(r.tradeDate)) },
    yAxis: { type: 'value', scale: true, name: '元' },
    series: [{ name: '收盘价', type: 'line', showSymbol: false, data: rows.map(r => r.close) }],
  }), [rows]);
  return <><QueryStatus {...result} />{rows.length ? <ChartSurface option={option} active label="最近一年收盘价" /> :
    !result.loading && !result.error && <Empty description="暂无行情" />}
    <Table<Daily> size="small" rowKey="tradeDate" dataSource={result.data ?? []} pagination={{ pageSize: 20 }}
      columns={[{ title: '交易日', dataIndex: 'tradeDate', render: dateText }, { title: '收盘价', dataIndex: 'close' },
        { title: '涨跌幅 (%)', dataIndex: 'pctChange' }, { title: '成交额', dataIndex: 'amount', render: moneyYi },
        { title: '总市值', dataIndex: 'totalMarketCap', render: moneyYi }, { title: '市盈率 TTM', dataIndex: 'peTtm' }]} /></>;
}
function CompanyHolders({ id }: { id: string }) {
  const [date, setDate] = useState<string>();
  const result = useQuery<Shareholders>(queryUrl('/api/company/' + encodeURIComponent(id) + '/shareholders', { reportDate: date }));
  const columns: ColumnsType<Shareholder> = [{ title: '排名', dataIndex: 'holderRank' },
    { title: '股东', dataIndex: 'holderName' }, { title: '持股数', dataIndex: 'holdNum', render: v => numberText(v) },
    { title: '持股比例 (%)', dataIndex: 'holdNumRatio' }, { title: '报告期', dataIndex: 'reportDate' }];
  return <><Select allowClear placeholder="各类别最新报告期" value={date} onChange={setDate} style={{ width: 180, marginBottom: 8 }}
    options={(result.data?.reportDates ?? []).map(value => ({ value, label: value }))} />
    <QueryStatus {...result} />{(['topHolders', 'topFloatHolders'] as const).map((key, i) => <div key={key}>
      <h3>{i ? '十大流通股东' : '十大股东'}</h3><Table size="small" columns={columns}
        rowKey={(_, index) => String(index)} dataSource={result.data?.[key] ?? []} pagination={false} /></div>)}</>;
}
function CompanyDetail({ id }: { id: string }) {
  const result = useQuery<Company>('/api/company/' + encodeURIComponent(id));
  const c = result.data;
  return <><QueryStatus {...result} />{c && <>
    <h2>{c.name} <small>{c.code} · {c.exchange}</small></h2>
    <Tabs items={[
      { key: 'profile', label: '公司资料', children: <Descriptions bordered size="small" column={{ xs: 1, md: 2 }}
        items={Object.entries({ '公司全称': c.nameFull, '行业': c.industryEm, '地区': c.province, '上市日期': c.listDate,
          '成立日期': c.foundDate, '法定代表人': c.legalPerson, '实际控制人': c.actualController,
          '注册资本（万元）': numberText(c.regCapitalWan), '员工数': numberText(c.empNum),
          '公司简介': c.profile, '经营范围': c.businessScope }).map(([label, value]) => ({ key: label, label, children: value || '—' }))} /> },
      { key: 'daily', label: '行情与估值', children: <DailyHistory id={id} /> },
      { key: 'holders', label: '股东', children: <CompanyHolders id={id} /> },
    ]} /></>}</>;
}
export default function CompanyPages({ path, onOpen }: { path: string; onOpen: OpenPage }) {
  if (path === '/industries') return <Industries onOpen={onOpen} />;
  if (path === '/companies') return <><h2>公司与个股</h2><CompanyList onOpen={onOpen} /></>;
  let id = path.slice('/companies/'.length);
  try { id = decodeURIComponent(id); } catch { /* 保留标识 */ }
  return <CompanyDetail id={id} />;
}

import { useEffect, useMemo, useState } from 'react';
import { Descriptions, Input, Select, Table, Tabs } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { EChartsOption } from 'echarts';
import ChartSurface from '../../components/charts/ChartSurface';
import { QueryStatus } from './ResearchPage';
import { dateText, entityPath, moneyYi, numberText, queryUrl, useQuery,
  type Fund, type FundHolding, type FundHoldings, type FundList, type NavPoint, type OpenPage } from './api';

function FundListPage({ onOpen }: { onOpen: OpenPage }) {
  const [keyword, setKeyword] = useState('');
  const [type, setType] = useState<string>();
  const [types, setTypes] = useState<string[]>([]);
  const [page, setPage] = useState(1);
  const [size, setSize] = useState(50);
  const result = useQuery<FundList>(queryUrl('/api/fund', { keyword, fundType: type, page, pageSize: size }));
  useEffect(() => { if (result.data) setTypes(result.data.fundTypes); }, [result.data]);
  const columns: ColumnsType<Fund> = [
    { title: '代码', dataIndex: 'fundCode', width: 90 },
    { title: '基金', dataIndex: 'shortName', render: (_, r) => <a onClick={() => onOpen(entityPath('/funds', r.fundCode))}>{r.shortName}</a> },
    { title: '类型', dataIndex: 'fundTypeName' }, { title: '基金公司', dataIndex: 'fundCompany' },
    { title: '经理', dataIndex: 'manager' }, { title: '单位净值', dataIndex: 'nav', render: v => numberText(v, 4) },
    { title: '净值日期', dataIndex: 'navDate', render: dateText },
  ];
  return <><h2>基金</h2><div className="research-filters">
    <Input.Search placeholder="基金名称、代码或经理" allowClear onSearch={v => { setKeyword(v.trim()); setPage(1); }} />
    <Select allowClear placeholder="全部类型" value={type} style={{ width: 160 }}
      options={types.map(value => ({ value, label: value }))} onChange={v => { setType(v); setPage(1); }} />
  </div><QueryStatus {...result} />{!result.error && <Table<Fund> size="small" rowKey="fundCode"
    columns={columns} loading={result.loading} dataSource={result.data?.items}
    pagination={{ current: page, pageSize: size, total: result.data?.total ?? 0, showSizeChanger: true,
      onChange: (p, s) => { setPage(p); setSize(s); } }} />}</>;
}
function FundNav({ id }: { id: string }) {
  const result = useQuery<NavPoint[]>('/api/fund/' + encodeURIComponent(id) + '/nav?limit=500');
  const rows = useMemo(() => [...(result.data ?? [])].reverse(), [result.data]);
  const option = useMemo<EChartsOption>(() => ({
    tooltip: { trigger: 'axis' }, grid: { left: 55, right: 25, top: 25, bottom: 35 },
    xAxis: { type: 'category', data: rows.map(r => dateText(r.navDate)) }, yAxis: { type: 'value', scale: true },
    series: [{ name: '单位净值', type: 'line', showSymbol: false, data: rows.map(r => r.unitNav ?? null) }],
  }), [rows]);
  return <><QueryStatus {...result} />{rows.length > 0 && <ChartSurface option={option} active label="基金单位净值" />}
    <Table<NavPoint> size="small" rowKey="navDate" dataSource={result.data} pagination={{ pageSize: 20 }}
      columns={[{ title: '日期', dataIndex: 'navDate' }, { title: '单位净值', dataIndex: 'unitNav' },
        { title: '累计净值', dataIndex: 'accNav' }, { title: '日涨跌幅 (%)', dataIndex: 'navChgRt' }]} /></>;
}
function FundHoldingsPage({ id, onOpen }: { id: string; onOpen: OpenPage }) {
  const [date, setDate] = useState<string>();
  const [dates, setDates] = useState<string[]>([]);
  const result = useQuery<FundHoldings>(queryUrl('/api/fund/' + encodeURIComponent(id) + '/holdings', { reportDate: date }));
  useEffect(() => { if (result.data) setDates(result.data.reportDates); }, [result.data]);
  const columns: ColumnsType<FundHolding> = [
    { title: '公司', render: (_, r) => <a onClick={() => onOpen(entityPath('/companies', r.companyId))}>{r.companyName}</a> },
    { title: '持股数', dataIndex: 'holdNum', render: v => numberText(v) },
    { title: '持仓市值', dataIndex: 'holdValue', render: moneyYi },
    { title: '占基金净值 (%)', dataIndex: 'netvalueRatio' }, { title: '占公司股本 (%)', dataIndex: 'totalSharesRatio' },
  ];
  return <><Select allowClear placeholder="最新报告期" value={date} onChange={setDate} style={{ width: 170, marginBottom: 8 }}
    options={dates.map(value => ({ value, label: value }))} /><QueryStatus {...result} />
    <Table<FundHolding> size="small" rowKey="companyId" columns={columns} dataSource={result.data?.items} pagination={{ pageSize: 30 }} />
    <p className="data-note">持仓来自已采集的公开持仓记录，覆盖范围可能不完整。</p></>;
}
function FundDetail({ id, onOpen }: { id: string; onOpen: OpenPage }) {
  const result = useQuery<Fund>('/api/fund/' + encodeURIComponent(id));
  const f = result.data;
  return <><QueryStatus {...result} />{f && <><h2>{f.shortName} <small>{f.fundCode}</small></h2>
    <Tabs items={[
      { key: 'profile', label: '基金资料', children: <Descriptions bordered size="small" column={{ xs: 1, md: 2 }}
        items={Object.entries({ '全称': f.fullName, '类型': f.fundTypeName, '基金公司': f.fundCompany,
          '基金经理': f.manager, '业绩基准': f.benchmark, '简介': f.profile }).map(([label, value]) =>
          ({ key: label, label, children: value || '—' }))} /> },
      { key: 'nav', label: '净值走势', children: <FundNav id={id} /> },
      { key: 'holdings', label: '持仓', children: <FundHoldingsPage id={id} onOpen={onOpen} /> },
    ]} /></>}</>;
}
export default function FundPages({ path, onOpen }: { path: string; onOpen: OpenPage }) {
  if (path === '/funds') return <FundListPage onOpen={onOpen} />;
  let id = path.slice('/funds/'.length);
  try { id = decodeURIComponent(id); } catch { /* 保留标识 */ }
  return <FundDetail id={id} onOpen={onOpen} />;
}

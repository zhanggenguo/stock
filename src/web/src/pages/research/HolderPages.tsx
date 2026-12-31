import { useEffect, useState } from 'react';
import { Input, Select, Table } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { QueryStatus } from './ResearchPage';
import { entityPath, moneyYi, numberText, queryUrl, useQuery,
  type Holder, type HolderDetail, type HolderList, type Holding, type OpenPage } from './api';

function HolderListPage({ onOpen }: { onOpen: OpenPage }) {
  const [keyword, setKeyword] = useState('');
  const [type, setType] = useState<string>();
  const [page, setPage] = useState(1);
  const [size, setSize] = useState(50);
  const result = useQuery<HolderList>(queryUrl('/api/holder-perspective',
    { keyword, holderType: type, page, pageSize: size }));
  const columns: ColumnsType<Holder> = [
    { title: '股东', dataIndex: 'holderName', render: (_, r) => <a onClick={() => onOpen(entityPath('/holders', r.holderKey))}>{r.holderName}</a> },
    { title: '类型', dataIndex: 'holderType' }, { title: '持股公司数', dataIndex: 'companyCount' },
    { title: '估算市值', dataIndex: 'totalValue', render: moneyYi },
    { title: '缺行情公司数', dataIndex: 'missingMarketCount' }, { title: '最新报告期', dataIndex: 'reportDate' },
  ];
  return <><h2>股东透视</h2><div className="research-filters">
    <Input.Search placeholder="股东名称" allowClear onSearch={v => { setKeyword(v.trim()); setPage(1); }} />
    <Select allowClear placeholder="全部类型" value={type} style={{ width: 145 }}
      options={(result.data?.holderTypes ?? []).map(value => ({ value, label: value }))}
      onChange={v => { setType(v); setPage(1); }} /></div>
    <QueryStatus {...result} />{!result.error && <Table<Holder> rowKey="holderKey" size="small" columns={columns}
      loading={result.loading} dataSource={result.data?.items} pagination={{ current: page, pageSize: size,
        total: result.data?.total ?? 0, showSizeChanger: true, onChange: (p, s) => { setPage(p); setSize(s); } }} />}
    <p className="data-note">估算市值按最新行情市值与报告期持股比例计算，两个时点可能不同。</p>
  </>;
}
function HolderDetailPage({ id, onOpen }: { id: string; onOpen: OpenPage }) {
  const [date, setDate] = useState<string>();
  const [dates, setDates] = useState<string[]>([]);
  const result = useQuery<HolderDetail>(queryUrl('/api/holder-perspective/holdings', { holderKey: id, reportDate: date }));
  // 报告期选项在请求切换时仍可使用。
  useEffect(() => { if (result.data) setDates(result.data.reportDates); }, [result.data]);
  const columns: ColumnsType<Holding> = [
    { title: '公司', render: (_, r) => <a onClick={() => onOpen(entityPath('/companies', r.companyId))}>{r.companyName}</a> },
    { title: '类别', dataIndex: 'categoryText' }, { title: '报告期', dataIndex: 'reportDate' },
    { title: '持股数', dataIndex: 'holdNum', render: v => numberText(v) }, { title: '比例 (%)', dataIndex: 'ratio' },
    { title: '估算市值', dataIndex: 'estimatedValue', render: moneyYi }, { title: '行情日期', dataIndex: 'tradeDate' },
  ];
  return <><h2>{result.data?.holderName ?? '股东持仓'}</h2>
    <Select allowClear placeholder="最新报告期" value={date} onChange={setDate} style={{ width: 170, marginBottom: 8 }}
      options={dates.map(value => ({ value, label: value }))} />
    <QueryStatus {...result} />{!result.error && <Table<Holding> size="small"
      rowKey={r => r.companyId + r.category + r.reportDate} columns={columns} dataSource={result.data?.items}
      pagination={{ pageSize: 30 }} />}
    <p className="data-note">同一公司可能同时出现在十大股东和十大流通股东中。估算市值使用行情日期的总市值。</p>
  </>;
}
export default function HolderPages({ path, onOpen }: { path: string; onOpen: OpenPage }) {
  if (path === '/holders') return <HolderListPage onOpen={onOpen} />;
  let id = path.slice('/holders/'.length);
  try { id = decodeURIComponent(id); } catch { /* 保留标识 */ }
  return <HolderDetailPage id={id} onOpen={onOpen} />;
}

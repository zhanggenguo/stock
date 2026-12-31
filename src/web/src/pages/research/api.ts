import { useEffect, useState } from 'react';

export function queryUrl(path: string, params: Record<string, string | number | undefined>) {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(params))
    if (value !== undefined && value !== '') query.set(key, String(value));
  return path + (query.size ? '?' + query : '');
}

export function useQuery<T>(url: string | null) {
  const [attempt, setAttempt] = useState(0);
  const [state, setState] = useState<{ url: string | null; data?: T; error?: string }>({ url: null });
  useEffect(() => {
    if (!url) return;
    const controller = new AbortController();
    setState({ url });
    fetch(url, { signal: controller.signal }).then(async response => {
      if (!response.ok) throw new Error(response.status === 404 ? '未找到数据' : '查询失败，请检查本机数据库后重试。');
      return await response.json() as T;
    }).then(data => { if (!controller.signal.aborted) setState({ url, data }); })
      .catch(error => { if (!controller.signal.aborted) setState({ url, error: error.message }); });
    return () => controller.abort();
  }, [url, attempt]);
  const current = state.url === url ? state : { url };
  return { data: current.data, error: current.error, loading: !!url && !current.data && !current.error,
    retry: () => setAttempt(n => n + 1) };
}

export type OpenPage = (path: string) => void;
export const entityPath = (base: string, id: string) => base + '/' + encodeURIComponent(id);
export const numberText = (n: number | null | undefined, digits = 2) =>
  n == null ? '—' : n.toLocaleString('zh-CN', { maximumFractionDigits: digits });
export const moneyYi = (n: number | null | undefined) => n == null ? '—' : numberText(n / 1e8) + ' 亿';
export const dateText = (date?: string | null) => date?.slice(0, 10) || '—';
export interface PageResult<T> { items: T[]; total: number; page: number; pageSize: number }
export interface Company {
  companyId: string; code: string; name: string; nameFull?: string; exchange: string; board?: string;
  industryEm?: string; province?: string; listDate?: string; foundDate?: string; legalPerson?: string;
  actualController?: string; regCapitalWan?: number; empNum?: number; profile?: string; businessScope?: string;
}
export interface Daily {
  tradeDate: string; close: number; pctChange?: number; amount?: number; totalMarketCap: number;
  peTtm?: number; pb?: number; turnoverRate?: number;
}
export interface Shareholder {
  holderName?: string; holderRank?: number; holdNum?: number; holdNumRatio?: number; reportDate?: string;
}
export interface Shareholders {
  reportDates: string[]; selectedReportDate?: string; topHolders: Shareholder[]; topFloatHolders: Shareholder[];
}
export interface Industry {
  industryId: string; parentId?: string; name: string; level: number; directCount: number; totalCount: number;
}
export interface Holder {
  holderKey: string; holderName: string; holderType: string; companyCount: number;
  totalValue?: number; missingMarketCount: number; reportDate: string;
}
export interface HolderList extends PageResult<Holder> { holderTypes: string[] }
export interface Holding {
  companyId: string; companyName: string; reportDate: string; ratio?: number; holdNum?: number;
  estimatedValue?: number; tradeDate?: string; category: string; categoryText?: string;
}
export interface HolderDetail { holderName: string; reportDates: string[]; marketTradeDate: string; items: Holding[] }
export interface Fund {
  fundCode: string; shortName: string; fundTypeName?: string; fundCompany?: string; manager?: string;
  nav?: number; navDate?: string; navChgRt?: number; holdingCompanyCount?: number;
  fullName?: string; benchmark?: string; latestReportDate?: string; reportDates?: string[]; profile?: string;
}
export interface FundList extends PageResult<Fund> { fundTypes: string[]; reportDates: string[] }
export interface FundHolding {
  companyId: string; companyName: string; holdNum?: number; holdValue?: number; totalSharesRatio?: number;
  netvalueRatio?: number; reportDate: string;
}
export interface FundHoldings { reportDates: string[]; selectedReportDate: string; items: FundHolding[] }
export interface NavPoint { navDate: string; unitNav?: number; accNav?: number }

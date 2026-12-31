export interface StatisticsPoint {
  tradeDate: string;
  totalCap: number | null;
  floatCap: number | null;
  turnoverAmount: number | null;
  turnoverToCapPct: number | null;
  turnoverSource: 'OFFICIAL' | 'TDX' | 'MIXED' | 'STOCK' | null;
}
export interface StatisticsResult {
  from: string;
  to: string;
  items: StatisticsPoint[];
}
export interface DateRange { from: string; to: string }

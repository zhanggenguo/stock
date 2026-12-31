-- 全市场汇总以交易日为唯一键。保留旧表，供核对历史来源和数据。
CREATE TABLE IF NOT EXISTS market_turnover_total_daily (
  trade_date DATE NOT NULL PRIMARY KEY,
  sse_amount DECIMAL(22,2) DEFAULT NULL,
  szse_amount DECIMAL(22,2) DEFAULT NULL,
  source VARCHAR(32) NOT NULL,
  sse_source VARCHAR(32) DEFAULT NULL,
  szse_source VARCHAR(32) DEFAULT NULL,
  fetched_at DATETIME NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='每日沪深成交额汇总，元';

INSERT IGNORE INTO market_turnover_total_daily
  (trade_date, sse_amount, szse_amount, source, sse_source, szse_source, fetched_at)
SELECT trade_date,
  MAX(CASE WHEN exchange='SSE' THEN amount END),
  MAX(CASE WHEN exchange='SZSE' THEN amount END),
  CASE WHEN SUM(source IN ('SSE_OFFICIAL','SZSE_OFFICIAL'))=COUNT(*) THEN 'OFFICIAL'
       WHEN SUM(source='TDX_DAILY')=COUNT(*) THEN 'TDX'
       WHEN COUNT(DISTINCT source)=1 THEN MAX(source) ELSE 'MIXED' END,
  MAX(CASE WHEN exchange='SSE' THEN source END),
  MAX(CASE WHEN exchange='SZSE' THEN source END), MAX(fetched_at)
FROM market_turnover_daily WHERE exchange IN ('SSE','SZSE') GROUP BY trade_date;

CREATE TABLE IF NOT EXISTS market_cap_total_daily (
  trade_date DATE NOT NULL PRIMARY KEY,
  sse_total_cap DECIMAL(22,2) DEFAULT NULL,
  szse_total_cap DECIMAL(22,2) DEFAULT NULL,
  sse_float_cap DECIMAL(22,2) DEFAULT NULL,
  szse_float_cap DECIMAL(22,2) DEFAULT NULL,
  sse_listed_count INT DEFAULT NULL,
  szse_listed_count INT DEFAULT NULL,
  sse_avg_pe DECIMAL(12,4) DEFAULT NULL,
  szse_avg_pe DECIMAL(12,4) DEFAULT NULL,
  source VARCHAR(32) NOT NULL,
  sse_source VARCHAR(32) DEFAULT NULL,
  szse_source VARCHAR(32) DEFAULT NULL,
  fetched_at DATETIME NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='每日沪深市值汇总，元';

INSERT IGNORE INTO market_cap_total_daily
  (trade_date, sse_total_cap, szse_total_cap, sse_float_cap, szse_float_cap,
   sse_listed_count, szse_listed_count, sse_avg_pe, szse_avg_pe,
   source, sse_source, szse_source, fetched_at)
SELECT trade_date,
  MAX(CASE WHEN exchange='SSE' THEN total_cap END), MAX(CASE WHEN exchange='SZSE' THEN total_cap END),
  MAX(CASE WHEN exchange='SSE' THEN float_cap END), MAX(CASE WHEN exchange='SZSE' THEN float_cap END),
  MAX(CASE WHEN exchange='SSE' THEN listed_count END), MAX(CASE WHEN exchange='SZSE' THEN listed_count END),
  MAX(CASE WHEN exchange='SSE' THEN avg_pe END), MAX(CASE WHEN exchange='SZSE' THEN avg_pe END),
  CASE WHEN SUM(source IN ('SSE_OFFICIAL','SZSE_OFFICIAL'))=COUNT(*) THEN 'OFFICIAL'
       WHEN COUNT(DISTINCT source)=1 THEN MAX(source) ELSE 'MIXED' END,
  MAX(CASE WHEN exchange='SSE' THEN source END), MAX(CASE WHEN exchange='SZSE' THEN source END), MAX(fetched_at)
FROM market_cap_official_daily WHERE exchange IN ('SSE','SZSE') GROUP BY trade_date;

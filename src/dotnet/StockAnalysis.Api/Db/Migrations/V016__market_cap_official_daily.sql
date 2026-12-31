-- V016 沪深交易所官方每日 A 股总市值与流通市值（元）
-- 来源：上交所每日概况 TOTAL_VALUE/NEGO_VALUE（历史 MKT_VALUE/NEGOTIABLE_VALUE）与深交所证券类别统计 sjzz/ltsz。
CREATE TABLE IF NOT EXISTS market_cap_official_daily (
  trade_date    DATE NOT NULL COMMENT '交易日',
  exchange      VARCHAR(8) NOT NULL COMMENT 'SSE 或 SZSE',
  total_cap     DECIMAL(22,2) NOT NULL COMMENT '官方 A 股总市值，元',
  float_cap     DECIMAL(22,2) DEFAULT NULL COMMENT '官方 A 股流通市值，元',
  listed_count  INT DEFAULT NULL COMMENT '官方 A 股上市家数',
  avg_pe        DECIMAL(12,4) DEFAULT NULL COMMENT '平均市盈率（上交所提供）',
  source        VARCHAR(32) NOT NULL COMMENT 'SSE_OFFICIAL / SZSE_OFFICIAL',
  fetched_at    DATETIME NOT NULL,
  PRIMARY KEY (trade_date, exchange),
  INDEX idx_cap_date (trade_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='交易所官方每日总市值汇总';

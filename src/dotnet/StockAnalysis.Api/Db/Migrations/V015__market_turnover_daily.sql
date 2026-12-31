CREATE TABLE IF NOT EXISTS market_turnover_daily (
  trade_date DATE NOT NULL,
  exchange VARCHAR(8) NOT NULL,
  amount DECIMAL(22,2) NOT NULL COMMENT 'A股成交额，元',
  source VARCHAR(32) NOT NULL,
  fetched_at DATETIME NOT NULL,
  PRIMARY KEY (trade_date, exchange)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='交易所每日A股成交额汇总';

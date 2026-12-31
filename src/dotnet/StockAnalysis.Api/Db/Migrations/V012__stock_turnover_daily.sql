-- V012 个股日成交额/成交量（补 fact_market_cap_daily.amount 的历史缺口）
-- 版本脚本一旦应用，禁止修改；后续变更请新增 V013__*.sql
-- 拆分规则：每条语句以分号结尾，不支持存储过程内的分号

CREATE TABLE IF NOT EXISTS stock_turnover_daily (
  id                BIGINT AUTO_INCREMENT PRIMARY KEY,
  company_id        VARCHAR(16) NOT NULL COMMENT '关联 company.company_id',
  trade_date        DATE NOT NULL COMMENT '交易日',
  exchange          VARCHAR(8) NOT NULL DEFAULT '' COMMENT 'SSE/SZSE/BJE',

  volume            DECIMAL(20,2) DEFAULT NULL COMMENT '成交量(手)',
  amount            DECIMAL(20,2) NOT NULL COMMENT '成交额(元)',

  source            VARCHAR(32) NOT NULL DEFAULT 'EASTMONEY_KLINE',
  raw_hash          VARCHAR(64) DEFAULT NULL,
  fetched_at        VARCHAR(32) NOT NULL,
  created_at        DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at        DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,

  UNIQUE KEY uk_company_date (company_id, trade_date),
  INDEX idx_trade_date (trade_date),
  INDEX idx_exchange_date (exchange, trade_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='个股日成交额/成交量（东财历史K线补全）';

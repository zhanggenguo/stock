-- V011 基金维度：基金主档 / 基金持股 / 净值序列
-- 数据源：东财 FundMNewApi (FundMNRank / FundMNFInfo / FundMNDetailInformation / FundMNHisNetList)，
-- 以及 company_shareholder 中 category='jjcg' 的 payload（规范化为 fund_holding）。
-- 幂等策略：fund 与 fund_nav_daily 按主键 UPSERT；fund_holding 按 (fund_code, company_id, report_date) UPSERT。
-- 口径提醒：jjcg 是东财「持有该股票的基金」列表，每家公司最多返回前 50 只基金，
-- 因此 fund_holding 是该截断口径下的可见持仓，不等于基金完整投资组合。

CREATE TABLE IF NOT EXISTS fund (
  fund_code       VARCHAR(12) NOT NULL PRIMARY KEY COMMENT '基金代码，如 110022 / 515330',
  short_name      VARCHAR(128) COMMENT '基金简称',
  full_name       VARCHAR(256) COMMENT '基金全称',
  fund_type       VARCHAR(16) COMMENT '东财 FUNDTYPE：001 股票型 / 002 混合型 / 003 债券型 等',
  fund_type_name  VARCHAR(32) COMMENT '中文类型名（由 fund_type 映射）',
  bfund_type      VARCHAR(16) COMMENT '东财 BFUNDTYPE',
  derive_code     VARCHAR(24) COMMENT '带市场后缀的代码，如 110022.OF / 515330.SH',
  is_list_trade   VARCHAR(8) COMMENT '是否场内交易',
  establish_date  VARCHAR(10) COMMENT '成立日期',
  fund_company    VARCHAR(128) COMMENT '基金管理人',
  manager         VARCHAR(128) COMMENT '基金经理',
  trustee         VARCHAR(128) COMMENT '托管银行',
  benchmark       VARCHAR(512) COMMENT '业绩比较基准',
  risk_level      VARCHAR(16) COMMENT '风险等级',
  end_nav         DECIMAL(24,2) COMMENT '期末净资产（元）',
  end_nav_date    VARCHAR(10) COMMENT '规模对应报告期',
  net_nav         DECIMAL(24,2) COMMENT '最新净资产规模（元，档案接口 NETNAV）',
  nav             DECIMAL(18,6) COMMENT '最新单位净值',
  acc_nav         DECIMAL(18,6) COMMENT '最新累计净值',
  nav_chg_rt      DECIMAL(12,6) COMMENT '最新净值日涨跌(%)',
  nav_date        VARCHAR(10) COMMENT '净值日期',
  returns         JSON COMMENT '各期收益率(%)：SYL_Z/SYL_Y/SYL_3Y/SYL_6Y/SYL_1N/SYL_3N/SYL_JN/SYL_LN',
  profile         JSON COMMENT '东财基金档案原始响应',
  payload         JSON COMMENT '东财基金排行原始整行数据',
  fetched_at      VARCHAR(32) NOT NULL,
  INDEX idx_fund_type (fund_type),
  INDEX idx_fund_name (short_name),
  INDEX idx_fund_company (fund_company),
  INDEX idx_fund_nav_date (nav_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='基金主档';

CREATE TABLE IF NOT EXISTS fund_holding (
  id               BIGINT AUTO_INCREMENT PRIMARY KEY,
  fund_code        VARCHAR(12) NOT NULL COMMENT '基金代码',
  fund_name        VARCHAR(256) COMMENT '基金名称（采集时点）',
  company_id       VARCHAR(16) NOT NULL COMMENT 'SH600000/SZ000001/BJ920045',
  report_date      VARCHAR(10) NOT NULL COMMENT '报告期 yyyy-MM-dd',
  org_type         VARCHAR(16) COMMENT '东财 ORG_TYPE',
  derive_code      VARCHAR(24) COMMENT '带市场后缀的基金代码',
  hold_num         DECIMAL(24,4) COMMENT '持股数量',
  hold_value       DECIMAL(24,2) COMMENT '持仓市值（元，报告期末）',
  netvalue_ratio   DECIMAL(12,6) COMMENT '占基金净值比例(%)',
  total_shares_ratio DECIMAL(12,6) COMMENT '占公司总股本比例(%)',
  free_shares_ratio DECIMAL(12,6) COMMENT '占公司流通股本比例(%)',
  free_market_cap  DECIMAL(24,2) COMMENT '流通市值口径持仓（元）',
  payload          JSON COMMENT 'jjcg 原始整行数据',
  fetched_at       VARCHAR(32) NOT NULL,
  UNIQUE KEY uk_fund_holding (fund_code, company_id, report_date),
  INDEX idx_fh_company_date (company_id, report_date),
  INDEX idx_fh_fund_date (fund_code, report_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='基金持股明细（东财 jjcg 规范化）';

CREATE TABLE IF NOT EXISTS fund_nav_daily (
  fund_code   VARCHAR(12) NOT NULL COMMENT '基金代码',
  nav_date    VARCHAR(10) NOT NULL COMMENT '净值日期 yyyy-MM-dd',
  unit_nav    DECIMAL(18,6) COMMENT '单位净值',
  acc_nav     DECIMAL(18,6) COMMENT '累计净值',
  nav_chg_rt  DECIMAL(12,6) COMMENT '日增长率(%)',
  nav_type    VARCHAR(8) COMMENT '净值类型',
  fetched_at  VARCHAR(32) NOT NULL,
  PRIMARY KEY (fund_code, nav_date),
  INDEX idx_fnd_date (nav_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='基金净值序列';

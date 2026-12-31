-- V010 股东信息：十大股东 / 十大流通股东 / 股东户数 / 机构持股 / 基金持股 / 实际控制人
-- 数据来自东财 ShareholderResearch/PageAjax，原始 JSON 的 payload.holder 节点。
-- 采用宽表 + category 分类：常用字段建列便于筛选，整行原始数据存 payload(JSON) 不丢字段。
-- 幂等策略：导入某家公司时先 DELETE 该 company_id 的旧记录再批量 INSERT。

CREATE TABLE IF NOT EXISTS company_shareholder (
  id               BIGINT AUTO_INCREMENT PRIMARY KEY,
  company_id       VARCHAR(16) NOT NULL COMMENT 'SH600000/SZ000001/BJ920045',
  category         VARCHAR(16) NOT NULL COMMENT 'controller/sdgd/sdltgd/gdrs/jgcc/jjcg',
  report_date      VARCHAR(10) COMMENT '报告期 yyyy-MM-dd',
  holder_rank      INT COMMENT '股东排名',
  holder_name      VARCHAR(256) COMMENT '股东名称',
  holder_type      VARCHAR(64) COMMENT '股东类型',
  shares_type      VARCHAR(64) COMMENT '股份类型',
  hold_num         DECIMAL(24,4) COMMENT '持股数量',
  hold_num_ratio   DECIMAL(12,6) COMMENT '持股占比(%)',
  free_hold_ratio  DECIMAL(12,6) COMMENT '流通持股占比(%)',
  hold_num_change  DECIMAL(24,4) COMMENT '持股变动',
  change_ratio     DECIMAL(12,6) COMMENT '变动比例(%)',
  holder_total_num BIGINT COMMENT '股东户数(仅 gdrs)',
  payload          JSON COMMENT '东财原始整行数据',
  fetched_at       VARCHAR(32) NOT NULL,
  INDEX idx_cs_company (company_id),
  INDEX idx_cs_company_cat_date (company_id, category, report_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='上市公司股东信息';

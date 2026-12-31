-- V013 成交额趋势聚合覆盖索引
-- 版本脚本一旦应用，禁止修改；后续变更请新增 V014__*.sql
-- 拆分规则：每条语句以分号结尾，不支持存储过程内的分号
-- 113 万行按 trade_date 聚合时 idx_trade_date 需逐行回表取 amount/volume（约 30 秒），
-- 覆盖索引让 MySQL 只扫描索引页即可完成 SUM/COUNT 与交易所筛选。

ALTER TABLE stock_turnover_daily
  ADD INDEX idx_turnover_agg (trade_date, exchange, amount, volume);

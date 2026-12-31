-- V014 按交易所筛选趋势的覆盖索引
-- 版本脚本一旦应用，禁止修改；后续变更请新增 V015__*.sql
-- 拆分规则：每条语句以分号结尾，不支持存储过程内的分号
-- V013 的 (trade_date, exchange, ...) 对 WHERE exchange='SZSE' 仍需扫描全部索引条目（约 14 秒），
-- 以 exchange 打头的覆盖索引让交易所维度聚合只扫描对应区间。

ALTER TABLE stock_turnover_daily
  ADD INDEX idx_turnover_exchange_agg (exchange, trade_date, amount, volume);

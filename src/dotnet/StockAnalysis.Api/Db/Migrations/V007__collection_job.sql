CREATE TABLE IF NOT EXISTS collection_job (
  id BIGINT AUTO_INCREMENT PRIMARY KEY,
  job_type VARCHAR(16) NOT NULL,
  days INT NULL,
  started_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
  ended_at DATETIME(6) NULL,
  stage VARCHAR(32) NOT NULL,
  status VARCHAR(16) NOT NULL,
  collected INT NULL,
  collection_failed INT NULL,
  written INT NULL,
  import_failed INT NULL,
  message VARCHAR(500) NULL,
  INDEX ix_collection_job_type_id (job_type, id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

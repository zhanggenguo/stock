ALTER TABLE collection_job
  ADD COLUMN progress_done INT NULL,
  ADD COLUMN progress_total INT NULL,
  ADD COLUMN throttle_seconds DECIMAL(8,3) NULL;

ALTER TABLE collection_job
  ADD COLUMN start_date DATE NULL AFTER days,
  ADD COLUMN end_date DATE NULL AFTER start_date;

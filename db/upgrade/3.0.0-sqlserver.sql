-- Upgrades a SQL Server database created by a version before 3.0.0.
-- Stop the master and all workers first, back up the database, and run this once.

ALTER TABLE servernodes ADD
    desiredstate int NOT NULL DEFAULT 2,
    instanceid nvarchar(32) NULL,
    heartbeatseq bigint NOT NULL DEFAULT 0,
    leaseseconds int NOT NULL DEFAULT 30;

ALTER TABLE schedules ADD generation bigint NOT NULL DEFAULT 0;

ALTER TABLE schedulelocks ADD lastfire bigint NOT NULL DEFAULT 0;

ALTER TABLE scheduledelayeds ADD duetime datetime2 NULL;

-- Finds the logs of one task. On a big log table this may take a while; old logs can be deleted first.
CREATE INDEX systemlogs_scheduleid_index ON systemlogs (scheduleid, createtime);

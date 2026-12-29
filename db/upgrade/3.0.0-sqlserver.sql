-- Upgrades a SQL Server database created by a version before 3.0.0.
-- Stop the master and all workers first, back up the database, and run this once.

ALTER TABLE servernodes ADD
    desiredstate int NOT NULL DEFAULT 2,
    instanceid nvarchar(32) NULL,
    heartbeatseq bigint NOT NULL DEFAULT 0,
    leaseseconds int NOT NULL DEFAULT 30,
    machineid nvarchar(64) NULL,
    starttime datetime2 NULL;

ALTER TABLE schedules ADD generation bigint NOT NULL DEFAULT 0;

ALTER TABLE schedulelocks ADD lastfire bigint NOT NULL DEFAULT 0;

ALTER TABLE scheduledelayeds ADD duetime datetime2 NULL;

-- Finds the logs of one task. On a big log table this may take a while; old logs can be deleted first.
CREATE INDEX systemlogs_scheduleid_index ON systemlogs (scheduleid, createtime);

-- Finds the runs of one task by time. If there is an index on scheduleid alone, it is no longer needed and can be dropped.
CREATE INDEX scheduletraces_schedule_time_index ON scheduletraces (scheduleid, starttime);

-- What started each run. Runs from before the upgrade have no record of it.
ALTER TABLE scheduletraces ADD
    triggertype int NOT NULL DEFAULT 0,
    triggerid uniqueidentifier NULL,
    triggername nvarchar(100) NULL;

-- The workers ask every second for the delayed tasks that are due.
CREATE INDEX scheduledelayeds_due_index ON scheduledelayeds (status, duetime);
CREATE INDEX scheduleexecutors_schedule_index ON scheduleexecutors (scheduleid);

-- Room for salted password hashes. The master replaces the old hashes when it starts; users keep their passwords.
ALTER TABLE systemusers ALTER COLUMN password nvarchar(200) NOT NULL;
ALTER TABLE systemusers ADD apisecret nvarchar(200) NULL;

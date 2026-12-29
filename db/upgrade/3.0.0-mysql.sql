-- Upgrades a MySQL database created by a version before 3.0.0.
-- Stop the master and all workers first, back up the database, and run this once.

ALTER TABLE servernodes
    ADD COLUMN desiredstate int NOT NULL DEFAULT 2,
    ADD COLUMN instanceid varchar(32) CHARACTER SET utf8mb4 NULL,
    ADD COLUMN heartbeatseq bigint NOT NULL DEFAULT 0,
    ADD COLUMN leaseseconds int NOT NULL DEFAULT 30,
    ADD COLUMN machineid varchar(64) CHARACTER SET utf8mb4 NULL,
    ADD COLUMN starttime datetime(6) NULL;

ALTER TABLE schedules ADD COLUMN generation bigint NOT NULL DEFAULT 0;

ALTER TABLE schedulelocks ADD COLUMN lastfire bigint NOT NULL DEFAULT 0;

ALTER TABLE scheduledelayeds ADD COLUMN duetime datetime(6) NULL;

-- Finds the logs of one task. On a big log table this may take a while; old logs can be deleted first.
CREATE INDEX systemlogs_scheduleid_index ON systemlogs (scheduleid, createtime);

-- Finds the runs of one task by time. If there is an index on scheduleid alone, it is no longer needed and can be dropped.
CREATE INDEX scheduletraces_schedule_time_index ON scheduletraces (scheduleid, starttime);

-- What started each run. Runs from before the upgrade have no record of it.
ALTER TABLE scheduletraces
    ADD COLUMN triggertype int NOT NULL DEFAULT 0,
    ADD COLUMN triggerid char(36) NULL,
    ADD COLUMN triggername varchar(100) CHARACTER SET utf8mb4 NULL;

-- The workers ask every second for the delayed tasks that are due.
CREATE INDEX scheduledelayeds_due_index ON scheduledelayeds (status, duetime);
CREATE INDEX scheduleexecutors_schedule_index ON scheduleexecutors (scheduleid);

-- Room for salted password hashes. The master replaces the old hashes when it starts; users keep their passwords.
ALTER TABLE systemusers
    MODIFY COLUMN password varchar(200) CHARACTER SET utf8mb4 NOT NULL,
    ADD COLUMN apisecret varchar(200) CHARACTER SET utf8mb4 NULL;

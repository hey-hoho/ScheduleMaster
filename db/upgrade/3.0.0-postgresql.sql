-- Upgrades a PostgreSQL database created by a version before 3.0.0.
-- Stop the master and all workers first, back up the database, and run this once.

ALTER TABLE servernodes
    ADD COLUMN desiredstate integer NOT NULL DEFAULT 2,
    ADD COLUMN instanceid character varying(32) NULL,
    ADD COLUMN heartbeatseq bigint NOT NULL DEFAULT 0,
    ADD COLUMN leaseseconds integer NOT NULL DEFAULT 30;

ALTER TABLE schedules ADD COLUMN generation bigint NOT NULL DEFAULT 0;

ALTER TABLE schedulelocks ADD COLUMN lastfire bigint NOT NULL DEFAULT 0;

ALTER TABLE scheduledelayeds ADD COLUMN duetime timestamp without time zone NULL;

-- Finds the logs of one task. On a big log table this may take a while; old logs can be deleted first.
CREATE INDEX systemlogs_scheduleid_index ON systemlogs (scheduleid, createtime);

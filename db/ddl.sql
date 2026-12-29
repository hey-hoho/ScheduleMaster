-- Tables, indexes and initial settings for MySQL. Select the database before running it.
-- The master creates all of this by itself in an empty database; use this file only to create the tables by hand.
-- To upgrade the database of an older version, run the script in db/upgrade instead.

create table `__efmigrationshistory`
(
	MigrationId varchar(95) not null
		primary key,
	ProductVersion varchar(32) not null
)
;

create table scheduledelayeds
(
  id                char(36)                      not null
    primary key,
  sourceapp         varchar(50) charset utf8mb4   not null,
  topic             varchar(100) charset utf8mb4  not null,
  contentkey        varchar(100) charset utf8mb4  not null,
  delaytimespan     int                           not null,
  delayabsolutetime datetime(6)                   not null,
  createtime        datetime(6)                   not null,
  createusername    varchar(50) charset utf8mb4   null,
  duetime           datetime(6)                   null,
  executetime       datetime(6)                   null,
  finishtime        datetime(6)                   null,
  status            int                           not null,
  failedretrys      int                           not null,
  remark            varchar(255) charset utf8mb4  null,
  notifyurl         varchar(255) charset utf8mb4  not null,
  notifydatatype    varchar(50) charset utf8mb4   not null,
  notifybody        varchar(1000) charset utf8mb4 not null
);


create table scheduleexecutors
(
	id int auto_increment
		primary key,
	scheduleid char(36) not null,
	workername varchar(100) charset utf8mb4 null
)
;

create table schedulehttpoptions
(
	scheduleid char(36) not null
		primary key,
	requesturl varchar(500) charset utf8mb4 not null,
	method varchar(10) charset utf8mb4 not null,
	contenttype varchar(50) charset utf8mb4 not null,
	headers longtext charset utf8mb4 null,
	body longtext charset utf8mb4 null
)
;

create table schedulekeepers
(
	id int auto_increment
		primary key,
	scheduleid char(36) not null,
	userid int not null
)
;

create table schedulelocks
(
	scheduleid char(36) not null
		primary key,
	status int not null,
	lockedtime datetime(6) null,
	lockednode varchar(100) charset utf8mb4 null,
	lastfire bigint not null default 0
)
;

create table schedulereferences
(
	id int auto_increment
		primary key,
	scheduleid char(36) not null,
	childid char(36) not null
)
;

create table schedules
(
	id char(36) not null
		primary key,
	title varchar(100) charset utf8mb4 not null,
	metatype int not null,
	remark varchar(500) charset utf8mb4 null,
	runloop tinyint(1) not null,
	cronexpression varchar(50) charset utf8mb4 null,
	assemblyname varchar(200) charset utf8mb4 null,
	classname varchar(200) charset utf8mb4 null,
	customparamsjson longtext charset utf8mb4 null,
	status int not null,
	startdate datetime(6) null,
	enddate datetime(6) null,
	createtime datetime(6) not null,
	createuserid int not null,
	createusername varchar(50) charset utf8mb4 null,
	lastruntime datetime(6) null,
	nextruntime datetime(6) null,
	totalruncount int not null,
	generation bigint not null default 0
)
;

create table scheduletraces
(
	traceid char(36) not null
		primary key,
	scheduleid char(36) not null,
	node varchar(100) charset utf8mb4 null,
	starttime datetime(6) not null,
	endtime datetime(6) not null,
	elapsedtime double not null,
	result int not null,
	triggertype int not null default 0,
	triggerid char(36) null,
	triggername varchar(100) charset utf8mb4 null
)
;

create table servernodes
(
	nodename varchar(100) charset utf8mb4 not null
		primary key,
	nodetype varchar(20) charset utf8mb4 not null,
	machinename varchar(100) charset utf8mb4 null,
	machineid varchar(64) charset utf8mb4 null,
	starttime datetime(6) null,
	accessprotocol varchar(20) charset utf8mb4 not null,
	host varchar(100) charset utf8mb4 not null,
	accesssecret varchar(50) charset utf8mb4 null,
	lastupdatetime datetime(6) null,
	status int not null,
	priority int not null,
	maxconcurrency int not null,
	desiredstate int not null default 2,
	instanceid varchar(32) charset utf8mb4 null,
	heartbeatseq bigint not null default 0,
	leaseseconds int not null default 30
)
;

create table systemconfigs
(
	`key` varchar(50) charset utf8mb4 not null
		primary key,
	`group` varchar(50) charset utf8mb4 not null,
	name varchar(100) charset utf8mb4 not null,
	value varchar(1000) charset utf8mb4 null,
	sort int not null,
	isreuired tinyint(1) not null,
	remark varchar(500) charset utf8mb4 null,
	createtime datetime(6) not null,
	updatetime datetime(6) null,
	updateusername varchar(50) charset utf8mb4 null
)
;

create table systemlogs
(
	id int auto_increment
		primary key,
	category int not null,
	message longtext charset utf8mb4 not null,
	stacktrace longtext charset utf8mb4 null,
	scheduleid char(36) null,
	node varchar(100) charset utf8mb4 null,
	traceid char(36) null,
	createtime datetime(6) not null
)
;

create table systemusers
(
	id int auto_increment
		primary key,
	username varchar(50) charset utf8mb4 not null,
	password varchar(200) charset utf8mb4 not null,
	apisecret varchar(200) charset utf8mb4 null,
	realname varchar(50) charset utf8mb4 not null,
	phone varchar(15) charset utf8mb4 null,
	email varchar(500) charset utf8mb4 null,
	status int not null,
	createtime datetime(6) not null,
	lastlogintime datetime(6) null
)
;

create table tracestatistics
(
	datenum int not null
		primary key,
	datestamp bigint not null,
	success int not null,
	fail int not null,
	other int not null,
	lastupdatetime datetime(6) not null
)
;


-- Indexes
CREATE INDEX scheduletraces_schedule_time_index ON scheduletraces (scheduleid, starttime);
CREATE INDEX scheduletraces_starttime_index ON scheduletraces (starttime DESC);
CREATE INDEX scheduletraces_result_index ON scheduletraces (result);
CREATE INDEX systemlogs_traceid_index ON systemlogs (traceid);
CREATE INDEX systemlogs_createtime_index ON systemlogs (createtime DESC);
CREATE INDEX systemlogs_scheduleid_index ON systemlogs (scheduleid, createtime);
CREATE INDEX scheduledelayeds_createtime_index ON scheduledelayeds (createtime DESC);
CREATE INDEX scheduledelayeds_contentkey_index ON scheduledelayeds (contentkey);
CREATE INDEX scheduledelayeds_due_index ON scheduledelayeds (status, duetime);
CREATE INDEX scheduleexecutors_schedule_index ON scheduleexecutors (scheduleid);


-- Initial settings
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('Assembly_ImagePullPolicy', '程序集配置', '文件包拉取策略', 'IfNotPresent', 1, 1, 'Always-总是拉取，IfNotPresent-本地没有时拉取，默认是Always', '2020-04-05 08:57:18.417000', '2020-04-05 17:12:09.487020', 'admin');
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('Email_FromAccount', '邮件配置', '发件人账号', '', 3, 1, 'seed by efcore auto migration', '2020-04-05 15:38:14.583060', '2020-04-05 17:12:09.492483', 'admin');
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('Email_FromAccountPwd', '邮件配置', '发件人账号密码', '', 4, 1, 'seed by efcore auto migration', '2020-04-05 15:38:14.583060', '2020-04-05 17:12:09.493020', 'admin');
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('Email_SmtpPort', '邮件配置', '邮件服务器端口', '25', 2, 1, 'seed by efcore auto migration', '2020-04-05 15:38:14.583053', '2020-04-05 17:12:09.491849', 'admin');
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('Email_SmtpServer', '邮件配置', '邮件服务器', '', 1, 1, 'seed by efcore auto migration', '2020-04-05 15:38:14.582863', '2020-04-05 17:12:09.491180', 'admin');
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('Http_RequestTimeout', 'HTTP配置', '请求超时时间', '10', 1, 1, '单位是秒，默认值是10', '2020-04-08 06:48:48.201000', null, null);
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('DelayTask_RetryTimes', '延时任务配置', '回调失败重试次数', '3', 2, 1, '回调失败重试次数，默认值是3', '2020-05-13 09:25:48.361080', null, null);
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('DelayTask_RetrySpans', '延时任务配置', '回调失败重试间隔', '10', 3, 1, '回调失败重试间隔时间(s)，默认值是10秒', '2020-05-13 09:25:48.361080', null, null);
INSERT INTO systemconfigs (`key`, `group`, name, value, sort, isreuired, remark, createtime, updatetime, updateusername) VALUES ('DelayTask_DelayPattern', '延时任务配置', '延迟模式', 'Relative', 1, 1, 'Relative-相对时间，Absolute-绝对时间，默认值是Relative', '2020-05-13 09:25:48.361080', null, null);

-- The first account: admin / 111111. The master saves the password in its current form when it starts, and the console asks for a new one at the first login.
INSERT INTO systemusers (username, password, realname, status, createtime) VALUES ('admin', '96e79218965eb72c92a549dd5a330112', 'admin', 1, now(6));

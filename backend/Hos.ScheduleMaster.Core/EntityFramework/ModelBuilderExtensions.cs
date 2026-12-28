using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;

namespace Hos.ScheduleMaster.Core.EntityFramework
{
    public static class ModelBuilderExtensions
    {
        /// <summary>
        /// Generate seed data
        /// </summary>
        /// <param name="builder"></param>
        /// <returns></returns>
        public static ModelBuilder SeedData(this ModelBuilder builder)
        {
            string remark = "seed by efcore auto migration";

            builder.Entity<SystemUserEntity>().HasData
                (
                new SystemUserEntity()
                {
                    Id = 1,
                    CreateTime = DateTime.Now,
                    Status = 1,
                    UserName = "admin",
                    RealName = "admin",
                    Password = SecurityHelper.MD5(PasswordHasher.InitialPassword)
                }
                );

            builder.Entity<SystemConfigEntity>().HasData(DefaultSystemConfigs());
            return builder;
        }

        /// <summary>
        /// Default values of the system configs
        /// </summary>
        /// <returns></returns>
        public static SystemConfigEntity[] DefaultSystemConfigs()
        {
            return new SystemConfigEntity[]
            {
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "Email_SmtpServer",
                    Name = "邮件服务器",
                    Value = "",
                    Group = "邮件配置",
                    Remark = "smtp服务器地址",
                    Sort = 1
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "Email_SmtpPort",
                    Name = "邮件服务器端口",
                    Value = "",
                    Group = "邮件配置",
                    Remark = "smtp端口号",
                    Sort = 2
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "Email_FromAccount",
                    Name = "发件人账号",
                    Value = "",
                    Group = "邮件配置",
                    Remark = "邮箱账号",
                    Sort = 3
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "Email_FromAccountPwd",
                    Name = "发件人账号密码",
                    Value = "",
                    Group = "邮件配置",
                    Remark = "登录密码或授权码等",
                    Sort = 4
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "Assembly_ImagePullPolicy",
                    Name = "文件包拉取策略",
                    Value = "Always",
                    Group = "程序集配置",
                    Remark = "Always-总是拉取，IfNotPresent-本地没有时拉取，默认是Always",
                    Sort = 1
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "Http_RequestTimeout",
                    Name = "请求超时时间",
                    Value = "10",
                    Group = "HTTP配置",
                    Remark = "单位是秒，默认值是10",
                    Sort = 1
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "DelayTask_DelayPattern",
                    Name = "延迟模式",
                    Value = "Relative",
                    Group = "延时任务配置",
                    Remark = "Relative-相对时间，Absolute-绝对时间，默认值是Relative",
                    Sort = 1
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "DelayTask_RetryTimes",
                    Name = "回调失败重试次数",
                    Value = "3",
                    Group = "延时任务配置",
                    Remark = "回调失败重试次数，默认值是3",
                    Sort = 2
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "DelayTask_RetrySpans",
                    Name = "回调失败重试间隔",
                    Value = "10",
                    Group = "延时任务配置",
                    Remark = "回调失败重试间隔时间(s)，会随着重试次数递增，默认值是10秒",
                    Sort = 3
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "System_LogRetentionDays",
                    Name = "系统日志保留天数",
                    Value = "90",
                    Group = "系统配置",
                    Remark = "超过天数的系统日志会被自动清理（每小时检查一次），0表示不自动清理，默认值是90",
                    Sort = 2
                },
                new SystemConfigEntity()
                {
                    CreateTime = DateTime.Now,
                    IsReuired = true,
                    Key = "System_TraceRetentionDays",
                    Name = "运行记录保留天数",
                    Value = "0",
                    Group = "系统配置",
                    Remark = "超过天数的任务运行记录会被自动清理（每小时检查一次），0表示不自动清理，首页的统计数据不受影响",
                    Sort = 3
                }
            };
        }

        /// <summary>
        /// Add missing system configs: EnsureCreated writes seed data only when it creates the database, so a database upgraded from an older version lacks the new configs
        /// </summary>
        /// <param name="db"></param>
        /// <returns>Number of configs added</returns>
        public static int EnsureSystemConfigs(SmDbContext db)
        {
            var existKeys = db.SystemConfigs.Select(x => x.Key).ToList();
            var missing = DefaultSystemConfigs().Where(x => !existKeys.Contains(x.Key)).ToList();
            if (missing.Any())
            {
                //Until now this database has kept all logs. Do not delete them just because it was upgraded.
                foreach (var item in missing.Where(x => x.Key == "System_LogRetentionDays")) item.Value = "0";
                db.SystemConfigs.AddRange(missing);
                db.SaveChanges();
            }
            return missing.Count;
        }

        //PostgreSQL and SQL Server end a call on a connection that hangs by themselves
        private static readonly CallTimeoutInterceptor MySqlTimeout = new CallTimeoutInterceptor(limitRows: false);
        internal static readonly CallTimeoutInterceptor OracleTimeout = new CallTimeoutInterceptor(limitRows: true);

        /// <summary>
        /// Configure the database provider
        /// </summary>
        /// <param name="builder"></param>
        /// <returns></returns>
        public static DbContextOptionsBuilder UseDatabase(this DbContextOptionsBuilder builder)
        {
            var conn = ConfigurationCache.DbConnector.ConnectionString;
            var ver = ConfigurationCache.DbConnector.Version;
            switch (ConfigurationCache.DbConnector.Provider)
            {
                case DbProvider.SQLServer:
                    builder.UseSqlServer(conn);
                    break;
                case DbProvider.PostgreSQL:
                    builder.UseNpgsql(conn);
                    break;
                case DbProvider.Oracle:
                    //The other drivers have this timeout by default
                    builder.UseOracle(conn, b => b.UseOracleSQLCompatibility(GetOracleCompatibility(ver)).CommandTimeout(30)).AddInterceptors(OracleTimeout)
                        .ReplaceService<IRelationalTransactionFactory, OracleTransactionFactoryWithTimeout>();
                    break;
                case DbProvider.MySQL:
                default:
                    builder.UseMySQL(NormalizeMySqlConnectionString(conn)).AddInterceptors(MySqlTimeout);
                    break;
            }
            return builder;
        }

        /// <summary>
        /// Support MySQL connection strings from older versions (Pomelo driver): the official driver does not support SslMode=None, so convert it to the equivalent SslMode=Disabled
        /// </summary>
        /// <param name="connectionString"></param>
        /// <returns></returns>
        public static string NormalizeMySqlConnectionString(string connectionString)
        {
            if (string.IsNullOrEmpty(connectionString)) return connectionString;
            return System.Text.RegularExpressions.Regex.Replace(
                connectionString,
                @"(?i)(^|;)(\s*ssl\s*-?\s*mode\s*=\s*)none(\s*)(?=;|$)",
                "$1$2Disabled$3");
        }

        /// <summary>
        /// Convert the configured Oracle version to the EF provider compatibility level; Oracle.EntityFrameworkCore 10.x supports only 19c and later
        /// </summary>
        /// <param name="version"></param>
        /// <returns></returns>
        private static OracleSQLCompatibility GetOracleCompatibility(string version)
        {
            var major = (version ?? string.Empty).Split('.')[0].Trim();
            return major switch
            {
                "23" => OracleSQLCompatibility.DatabaseVersion23,
                "21" => OracleSQLCompatibility.DatabaseVersion21,
                _ => OracleSQLCompatibility.DatabaseVersion19,
            };
        }

        /// <summary>
        /// Adapt column types
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="builder"></param>
        /// <returns></returns>
        public static ModelBuilder FixColumnsDataType<T>(this ModelBuilder builder) where T : class
        {
            var dbProvider = ConfigurationCache.DbConnector.Provider;
            var props = typeof(T).GetProperties();
            foreach (var item in props)
            {
                if (item.PropertyType == typeof(string))
                {
                    builder.Entity<T>(builer =>
                    {
                        var att = item.GetCustomAttributes().FirstOrDefault(att => att.GetType() == typeof(ColumnAttribute));
                        if (att != null)
                        {
                            var columnAtt = att as ColumnAttribute;
                            var type = columnAtt.TypeName;
                            if (!string.IsNullOrEmpty(type))
                            {
                                if (dbProvider == DbProvider.MySQL)
                                {
                                    builer.Property(item.Name).HasColumnType(type.Replace("varchar(max)", "longtext"));
                                }
                                if (dbProvider == DbProvider.PostgreSQL)
                                {
                                    builer.Property(item.Name).HasColumnType(type.Replace("varchar(max)", "text"));
                                }
                                if (dbProvider == DbProvider.Oracle)
                                {
                                    builer.Property(item.Name).HasColumnType(type.Replace("varchar(max)", "clob"));
                                }
                            }
                        }
                    });
                }
            }
            return builder;
        }

        /// <summary>
        /// Adapt date/time columns: the system uses local time (DateTime.Now) everywhere,
        /// but since Npgsql 6.0 the PostgreSQL driver maps DateTime to timestamp with time zone by default and refuses to write local time,
        /// so use timestamp without time zone here, matching MySQL datetime and Oracle TIMESTAMP
        /// </summary>
        /// <param name="builder"></param>
        /// <returns></returns>
        public static ModelBuilder FixDateTimeColumns(this ModelBuilder builder)
        {
            if (ConfigurationCache.DbConnector.Provider != DbProvider.PostgreSQL)
            {
                return builder;
            }
            foreach (var entity in builder.Model.GetEntityTypes())
            {
                foreach (var property in entity.GetProperties())
                {
                    if (property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?))
                    {
                        property.SetColumnType("timestamp without time zone");
                    }
                }
            }
            return builder;
        }

        /// <summary>
        /// Create indexes
        /// </summary>
        /// <param name="builder"></param>
        /// <returns></returns>
        public static ModelBuilder CreateIndexes(this ModelBuilder builder)
        {
            builder.Entity<ScheduleTraceEntity>().HasIndex(p => new { p.ScheduleId, p.StartTime }).HasDatabaseName("scheduletraces_schedule_time_index");
            builder.Entity<ScheduleTraceEntity>().HasIndex(p => p.StartTime).HasDatabaseName("scheduletraces_starttime_index");
            builder.Entity<ScheduleTraceEntity>().HasIndex(p => p.Result).HasDatabaseName("scheduletraces_result_index");

            builder.Entity<SystemLogEntity>().HasIndex(p => p.TraceId).HasDatabaseName("systemlogs_traceid_index");
            builder.Entity<SystemLogEntity>().HasIndex(p => p.CreateTime).HasDatabaseName("systemlogs_createtime_index");
            builder.Entity<SystemLogEntity>().HasIndex(p => new { p.ScheduleId, p.CreateTime }).HasDatabaseName("systemlogs_scheduleid_index");

            builder.Entity<ScheduleDelayedEntity>().HasIndex(p => p.CreateTime).HasDatabaseName("scheduledelayeds_createtime_index");
            builder.Entity<ScheduleDelayedEntity>().HasIndex(p => p.ContentKey).HasDatabaseName("scheduledelayeds_contentkey_index");
            //The workers ask every second for the tasks that are due
            builder.Entity<ScheduleDelayedEntity>().HasIndex(p => new { p.Status, p.DueTime }).HasDatabaseName("scheduledelayeds_due_index");

            builder.Entity<ScheduleExecutorEntity>().HasIndex(p => p.ScheduleId).HasDatabaseName("scheduleexecutors_schedule_index");

            return builder;
        }
    }
}

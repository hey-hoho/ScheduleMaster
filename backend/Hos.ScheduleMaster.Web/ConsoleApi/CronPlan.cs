using Quartz;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    /// <summary>
    /// The run times of a cron expression, read the way the worker reads them
    /// </summary>
    public class CronPlan
    {
        private readonly CronExpression _cron;

        private CronPlan(CronExpression cron)
        {
            _cron = cron;
        }

        public static bool IsValid(string expression)
        {
            return !string.IsNullOrWhiteSpace(expression) && CronExpression.IsValidExpression(expression.Trim());
        }

        /// <summary>
        /// Null when the expression is not valid
        /// </summary>
        public static CronPlan Parse(string expression)
        {
            return IsValid(expression) ? new CronPlan(new CronExpression(expression.Trim()) { TimeZone = TimeZoneInfo.Local }) : null;
        }

        /// <summary>
        /// First run after the given time
        /// </summary>
        public DateTime? Next(DateTime after)
        {
            return _cron.GetTimeAfter(new DateTimeOffset(after, TimeZoneInfo.Local.GetUtcOffset(after)))?.LocalDateTime;
        }

        /// <summary>
        /// First runs after a time and before another
        /// </summary>
        public List<DateTime> Take(int count, DateTime after, DateTime? before = null)
        {
            var times = new List<DateTime>();
            var next = Next(after);
            while (next.HasValue && times.Count < count && (before == null || next < before))
            {
                times.Add(next.Value);
                next = Next(next.Value);
            }
            return times;
        }

        /// <summary>
        /// The slots of a day, each a number of minutes long, that contain a run after a time and before another
        /// </summary>
        public List<int> Slots(DateTime after, DateTime before, int slotMinutes)
        {
            var slots = new List<int>();
            var next = Next(after);
            while (next.HasValue && next < before)
            {
                int slot = (int)next.Value.TimeOfDay.TotalMinutes / slotMinutes;
                slots.Add(slot);
                //The other runs in this slot add nothing, so jump to its end
                var end = next.Value.Date.AddMinutes((slot + 1) * slotMinutes);
                next = Next(end.AddSeconds(-1));
            }
            return slots;
        }

        /// <summary>
        /// Number of runs after a time and before another on the same day.
        /// The second and minute fields repeat every minute and hour, so one minute and one hour are enough to count the rest:
        /// a task that runs every second is not walked through second by second.
        /// </summary>
        public int CountInDay(DateTime after, DateTime before)
        {
            if (before <= after) return 0;
            int count = 0;
            int? perMinute = null, perHour = null;
            var next = Next(after);
            while (next.HasValue && next < before)
            {
                var hour = next.Value.Date.AddHours(next.Value.Hour);
                var minute = hour.AddMinutes(next.Value.Minute);
                bool startsHour = after < hour, startsMinute = after < minute;
                if (startsHour && hour.AddHours(1) <= before)
                {
                    perHour ??= CountHour(hour, ref perMinute);
                    count += perHour.Value;
                    after = hour.AddHours(1).AddSeconds(-1);
                }
                else if (startsMinute && minute.AddMinutes(1) <= before)
                {
                    perMinute ??= Walk(minute.AddSeconds(-1), minute.AddMinutes(1));
                    count += perMinute.Value;
                    after = minute.AddMinutes(1).AddSeconds(-1);
                }
                else
                {
                    var end = minute.AddMinutes(1) < before ? minute.AddMinutes(1) : before;
                    count += Walk(after, end);
                    after = end.AddSeconds(-1);
                }
                next = Next(after);
            }
            return count;
        }

        private int CountHour(DateTime hour, ref int? perMinute)
        {
            var end = hour.AddHours(1);
            int minutes = 0;
            var next = Next(hour.AddSeconds(-1));
            while (next.HasValue && next < end)
            {
                minutes++;
                var minute = hour.AddMinutes(next.Value.Minute);
                perMinute ??= Walk(minute.AddSeconds(-1), minute.AddMinutes(1));
                next = Next(minute.AddMinutes(1).AddSeconds(-1));
            }
            return minutes * (perMinute ?? 0);
        }

        private int Walk(DateTime after, DateTime before)
        {
            int count = 0;
            var next = Next(after);
            while (next.HasValue && next < before)
            {
                count++;
                next = Next(next.Value);
            }
            return count;
        }
    }
}

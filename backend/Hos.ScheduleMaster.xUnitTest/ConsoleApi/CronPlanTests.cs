using Hos.ScheduleMaster.Web.ConsoleApi;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.ConsoleApi
{
    public class CronPlanTests
    {
        private static readonly DateTime Day = new DateTime(2026, 12, 22);

        [Theory]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData("0 0 25 * * ?", false)]
        [InlineData("*/5 * * * *", false)]
        [InlineData(" 0 0/5 * * * ? ", true)]
        public void Parse_AcceptsOnlyValidExpressions(string expression, bool valid)
        {
            Assert.Equal(valid, CronPlan.IsValid(expression));
            Assert.Equal(valid, CronPlan.Parse(expression) != null);
        }

        [Fact]
        public void Take_StopsAtTheCountOrTheEnd()
        {
            var plan = CronPlan.Parse("0 0/15 * * * ?");

            Assert.Equal(new[] { Day.AddMinutes(15), Day.AddMinutes(30) }, plan.Take(2, Day));
            Assert.Equal(new[] { Day.AddMinutes(15) }, plan.Take(5, Day, Day.AddMinutes(30)));
        }

        [Fact]
        public void Slots_ListsEachSlotOnce()
        {
            //Every second from 01:00 to 01:06 falls into two slots of five minutes
            Assert.Equal(new[] { 12, 13 }, CronPlan.Parse("* 0-6 1 * * ?").Slots(Day, Day.AddDays(1), 5));
            Assert.Equal(Enumerable.Range(0, 288), CronPlan.Parse("0/5 * * * * ?").Slots(Day.AddSeconds(-1), Day.AddDays(1), 5));
            Assert.Empty(CronPlan.Parse("0 0 1 * * ?").Slots(Day.AddHours(1), Day.AddDays(1), 5));
        }

        [Theory]
        [InlineData("* * * * * ?")]
        [InlineData("0/7 * * * * ?")]
        [InlineData("5,50 0/7 * * * ?")]
        [InlineData("0 0/5 * * * ?")]
        [InlineData("0 30 1 * * ?")]
        [InlineData("0 0 9,18 * * ?")]
        [InlineData("10-20/3 15-40/5 8-20/2 * * ?")]
        [InlineData("0 0 2 ? * SUN")]
        public void CountInDay_EqualsWalkingThroughEveryRun(string expression)
        {
            var plan = CronPlan.Parse(expression);
            foreach (var after in new[] { Day.AddSeconds(-1), Day.AddHours(14).AddMinutes(32).AddSeconds(17), Day.AddHours(15).AddSeconds(-1), Day.AddDays(1).AddSeconds(-40) })
            {
                foreach (var before in new[] { Day.AddDays(1), Day.AddHours(19).AddMinutes(16).AddSeconds(23) })
                {
                    Assert.Equal(plan.Take(int.MaxValue, after, before).Count, plan.CountInDay(after, before));
                }
            }
        }
    }
}

using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.EntityFramework;
using Hos.ScheduleMaster.Core.Models;
using System.Linq.Expressions;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Utils
{
    public class SecurityHelperTests
    {
        [Theory]
        [InlineData(false, "4F0D-AB12\n", "4f0dab12")]
        [InlineData(true, "4F0D-AB12", "03de1d929275")]
        [InlineData(false, null, "03de1d929275")]
        [InlineData(false, "", "03de1d929275")]
        [InlineData(false, "denied", "03de1d929275")]
        public void HostId_IsThatOfTheSystemOrOfTheContainer(bool inContainer, string systemId, string expected)
        {
            Assert.Equal(expected, HostInfo.FindId(inContainer, () => systemId == "denied" ? throw new UnauthorizedAccessException() : systemId, "03de1d929275"));
        }

        [Theory]
        [InlineData("111111", "96e79218965eb72c92a549dd5a330112")]
        [InlineData("", "d41d8cd98f00b204e9800998ecf8427e")]
        [InlineData("中文", "a7bac2239fcdcb3a067903d8077c4a07")]
        public void MD5_IsLowerCaseHexOfUtf8(string input, string expected)
        {
            Assert.Equal(expected, SecurityHelper.MD5(input));
        }

        [Theory]
        [InlineData("hello")]
        [InlineData("")]
        [InlineData("密码 with ünïcode & symbols !@#")]
        [InlineData("a string that is longer than one sixteen byte AES block")]
        public void AES_RoundTrips(string text)
        {
            string encrypted = SecurityHelper.EncryptAES(text);

            Assert.Equal(text, SecurityHelper.DecryptAES(encrypted));
        }

        [Fact]
        public void AES_IsStableBase64()
        {
            string a = SecurityHelper.EncryptAES("value");

            Assert.Equal(a, SecurityHelper.EncryptAES("value"));
            Assert.NotEqual("value", a);
            Assert.Equal(16, Convert.FromBase64String(a).Length);
        }
    }

    public class ObjectMapperTests
    {
        public class Source
        {
            public int Id { get; set; }
            public string Name { get; set; }
            [MapperSetting(BindField = "Title")]
            public string Caption { get; set; }
            [MapperSetting(Ignore = true)]
            public string Secret { get; set; }
            public string[] Tags { get; set; }
            public string Extra { get; set; }
        }

        public class Target
        {
            public int Id { get; set; }
            public string Name { get; set; } = "default";
            public string Title { get; set; }
            public string Secret { get; set; }
            public string Tags { get; set; }
        }

        [Fact]
        public void Convert_CopiesByNameAndAttributes()
        {
            var target = ObjectMapper<Source, Target>.Convert(new Source { Id = 3, Name = "n", Caption = "c", Secret = "s", Tags = new[] { "a" }, Extra = "e" });

            Assert.Equal(3, target.Id);
            Assert.Equal("n", target.Name);
            Assert.Equal("c", target.Title);
            Assert.Null(target.Secret);
            //string[] and string do not map to each other
            Assert.Null(target.Tags);
        }

        [Fact]
        public void Convert_NullValuesKeepTheTargetsValue()
        {
            var target = ObjectMapper<Source, Target>.Convert(new Source { Id = 1, Name = null });

            Assert.Equal("default", target.Name);
        }

        [Fact]
        public void Convert_IntoExistingObject_KeepsUnmappedFields()
        {
            var existing = new Target { Secret = "keep" };

            var target = ObjectMapper<Source, Target>.Convert(new Source { Id = 5 }, existing);

            Assert.Same(existing, target);
            Assert.Equal("keep", target.Secret);
            Assert.Equal(5, target.Id);
        }

        [Fact]
        public void Convert_NullSource_ReturnsAnEmptyTarget()
        {
            //Callers that expect null for a missing source get an empty object instead
            Assert.NotNull(ObjectMapper<Source, Target>.Convert(null));
        }
    }

    public class EnumHelperTests
    {
        public enum Plain { One = 1, Two = 2 }

        [Fact]
        public void Description_ComesFromTheAttribute_OrTheName()
        {
            Assert.Equal("运行中", EnumHelper.GetEnumDescription(ScheduleStatus.Running));
            Assert.Equal("One", EnumHelper.GetEnumDescription(Plain.One));
            Assert.Equal("执行成功", EnumHelper.GetEnumDescription(typeof(ScheduleDelayStatus), (int)ScheduleDelayStatus.Successed));
            Assert.Equal("Two", EnumHelper.GetEnumDescription(typeof(Plain), 2));
            Assert.Equal(string.Empty, EnumHelper.GetEnumDescription(typeof(Plain), 99));
        }

        [Fact]
        public void GetEnumData_MapsDescriptionsToValues()
        {
            var data = EnumHelper.GetEnumData(typeof(ScheduleStatus));

            Assert.Equal(Enum.GetValues(typeof(ScheduleStatus)).Length, data.Count);
            Assert.Equal((int)ScheduleStatus.Stop, data["已停止"]);
            Assert.Equal((int)ScheduleStatus.Deleted, data["已删除"]);
        }
    }

    public class ExtensionsTests
    {
        [Fact]
        public void DateFormats()
        {
            var time = new DateTime(2024, 3, 5, 14, 7, 9);

            Assert.Equal("2024-03-05 14:07:09", time.StringFormat());
            Assert.Equal("2024-03-05", time.DateFormat());
            Assert.Equal("2024-03-05 14:07:09", ((DateTime?)time).StringFormat());
            Assert.Equal(string.Empty, ((DateTime?)null).StringFormat());
            Assert.Equal(string.Empty, ((DateTime?)null).DateFormat());
        }

        [Fact]
        public void ToTimeStamp_IsMillisecondsSince1970()
        {
            Assert.Equal(0, new DateTime(1970, 1, 1).ToTimeStamp());
            Assert.Equal(86_400_000, new DateTime(1970, 1, 2).ToTimeStamp());
            Assert.Equal(1_700_000_000_123, new DateTime(1970, 1, 1).AddMilliseconds(1_700_000_000_123).ToTimeStamp());
        }

        [Fact]
        public void ToPhysicalPath_IsUnderTheCurrentDirectory()
        {
            string path = "\\plugins\\demo".ToPhysicalPath();

            Assert.StartsWith(Directory.GetCurrentDirectory(), path);
            Assert.EndsWith($"{Path.DirectorySeparatorChar}plugins{Path.DirectorySeparatorChar}demo", path);
        }
    }

    public class ListPagerTests
    {
        [Theory]
        [InlineData(1, 10, 0)]
        [InlineData(3, 20, 40)]
        [InlineData(0, 10, 0)]
        [InlineData(-5, 10, 0)]
        [InlineData(2, 0, 10)]
        [InlineData(int.MaxValue, int.MaxValue, int.MaxValue)]
        public void SkipCount_ClampsBadInput(int pageIndex, int pageSize, int skip)
        {
            var pager = new ListPager<object>(pageIndex, pageSize);

            Assert.Equal(skip, pager.SkipCount);
            Assert.True(pager.PageIndex >= 1);
            Assert.True(pager.PageSize >= 1);
        }
    }

    public class PredicateExtensionsTests
    {
        private static int[] Apply(Expression<Func<int, bool>> predicate) => Enumerable.Range(1, 10).AsQueryable().Where(predicate).ToArray();

        [Fact]
        public void TrueAndFalse()
        {
            Assert.Equal(10, Apply(PredicateExtensions.True<int>()).Length);
            Assert.Empty(Apply(PredicateExtensions.False<int>()));
        }

        [Fact]
        public void AndOr_Combine()
        {
            Expression<Func<int, bool>> even = x => x % 2 == 0;

            Assert.Equal(new[] { 6, 8, 10 }, Apply(even.And(x => x > 5)));
            Assert.Equal(new[] { 1, 2, 4, 6, 8, 10 }, Apply(even.Or(x => x == 1)));
            Assert.Equal(new[] { 2, 4 }, Apply(PredicateExtensions.True<int>().And(even).And(x => x < 5)));
            Assert.Equal(new[] { 3 }, Apply(PredicateExtensions.False<int>().Or(x => x == 3)));
        }
    }

    public class ConnectionStringTests
    {
        [Theory]
        [InlineData("Server=a;SslMode=None;", "Server=a;SslMode=Disabled;")]
        [InlineData("Server=a;sslmode=none", "Server=a;sslmode=Disabled")]
        [InlineData("SSL Mode = None ;Server=a", "SSL Mode = Disabled ;Server=a")]
        [InlineData("Server=a;Ssl-Mode=NONE;Port=3306", "Server=a;Ssl-Mode=Disabled;Port=3306")]
        [InlineData("Server=a;SslMode=Required", "Server=a;SslMode=Required")]
        [InlineData("Server=a;Database=nonessential;SslMode=Preferred", "Server=a;Database=nonessential;SslMode=Preferred")]
        [InlineData("Server=a;Password=SslMode=None", "Server=a;Password=SslMode=None")]
        [InlineData("", "")]
        [InlineData(null, null)]
        public void NormalizeMySqlConnectionString_RewritesOnlySslModeNone(string input, string expected)
        {
            Assert.Equal(expected, ModelBuilderExtensions.NormalizeMySqlConnectionString(input));
        }

        [Fact]
        public void DefaultSystemConfigs_HaveUniqueKeysAndRetentionDefaults()
        {
            var configs = ModelBuilderExtensions.DefaultSystemConfigs().ToList();

            Assert.Equal(configs.Count, configs.Select(x => x.Key).Distinct().Count());
            Assert.Equal("90", configs.Single(x => x.Key == "System_LogRetentionDays").Value);
            Assert.Equal("0", configs.Single(x => x.Key == "System_TraceRetentionDays").Value);
        }
    }
}

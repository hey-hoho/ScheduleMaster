using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest
{
    /// <summary>
    /// Plugin package updates (#83 #59)
    /// </summary>
    public class PluginPackageTest
    {
        [Theory]
        [InlineData("Hos.ScheduleMaster.Demo", true)]
        [InlineData("My-Task_v2", true)]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData("../appsettings", false)]
        [InlineData("..\\appsettings", false)]
        [InlineData("sub/name", false)]
        [InlineData("C:name", false)]
        public void IsValidName(string name, bool expected)
        {
            Assert.Equal(expected, PluginPackage.IsValidName(name));
        }

        [Fact]
        public async Task ReplaceDirectory_RemovesStaleFiles()
        {
            var root = Path.Combine(Path.GetTempPath(), "sm-test-" + Guid.NewGuid().ToString("n"));
            var target = Path.Combine(root, "plugin");
            var source = Path.Combine(root, "plugin.new");
            try
            {
                Directory.CreateDirectory(target);
                File.WriteAllText(Path.Combine(target, "Task.dll"), "v1");
                File.WriteAllText(Path.Combine(target, "Stale.Dependency.dll"), "v1");
                Directory.CreateDirectory(source);
                File.WriteAllText(Path.Combine(source, "Task.dll"), "v2");

                await HosScheduleFactory.ReplaceDirectory(source, target);

                Assert.Equal("v2", File.ReadAllText(Path.Combine(target, "Task.dll")));
                Assert.False(File.Exists(Path.Combine(target, "Stale.Dependency.dll")));
                Assert.False(Directory.Exists(source));
                Assert.Single(Directory.GetDirectories(root));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task ReplaceDirectory_WhenTargetMissing()
        {
            var root = Path.Combine(Path.GetTempPath(), "sm-test-" + Guid.NewGuid().ToString("n"));
            var target = Path.Combine(root, "plugin");
            var source = Path.Combine(root, "plugin.new");
            try
            {
                Directory.CreateDirectory(source);
                File.WriteAllText(Path.Combine(source, "Task.dll"), "v1");

                await HosScheduleFactory.ReplaceDirectory(source, target);

                Assert.Equal("v1", File.ReadAllText(Path.Combine(target, "Task.dll")));
                Assert.False(Directory.Exists(source));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void DownloadPluginFile_ReturnsETagAndChangesWithContent()
        {
            var name = "sm-test-" + Guid.NewGuid().ToString("n");
            var dir = $"{Core.ConfigurationCache.PluginPathPrefix}".ToPhysicalPath();
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, name + ".zip");
            try
            {
                File.WriteAllText(path, "v1");
                var controller = new StaticController();
                var first = Assert.IsType<PhysicalFileResult>(controller.DownloadPluginFile(name));
                Assert.NotNull(first.EntityTag);

                File.WriteAllText(path, "version2");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
                var second = Assert.IsType<PhysicalFileResult>(controller.DownloadPluginFile(name));
                Assert.NotEqual(first.EntityTag, second.EntityTag);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData("Data Source=localhost;sslmode=none;port=3306", "Data Source=localhost;sslmode=Disabled;port=3306")]
        [InlineData("Server=x;SslMode=None", "Server=x;SslMode=Disabled")]
        [InlineData("Server=x;Ssl Mode = none ;Pooling=true", "Server=x;Ssl Mode = Disabled ;Pooling=true")]
        [InlineData("Server=x;SslMode=Required", "Server=x;SslMode=Required")]
        [InlineData("Server=x;Password=sslmode=none1", "Server=x;Password=sslmode=none1")]
        public void NormalizeMySqlConnectionString(string source, string expected)
        {
            Assert.Equal(expected, Core.EntityFramework.ModelBuilderExtensions.NormalizeMySqlConnectionString(source));
        }

        [Theory]
        [InlineData("../appsettings")]
        [InlineData("not-exists-" + "0f1e2d")]
        public void DownloadPluginFile_NotFound(string name)
        {
            Assert.IsType<NotFoundResult>(new StaticController().DownloadPluginFile(name));
        }
    }
}

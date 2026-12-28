using System.Collections.Concurrent;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    /// <summary>
    /// The passwords that everybody can read in the documents and settings: the one of a new installation and the one that a reset sets.
    /// Whoever signs in with one of them has to change it before doing anything else.
    /// </summary>
    public static class InitialPassword
    {
        /// <summary>
        /// The result by saved hash and password: the hash is slow, and every request asks
        /// </summary>
        private static readonly ConcurrentDictionary<(string Hash, string Password), bool> _known = new();

        /// <summary>
        /// The password that a reset sets
        /// </summary>
        public static string ForReset(IConfiguration config) => config.GetValue<string>("AppSettings:AdminDefaultPwd");

        public static bool Is(IConfiguration config, string password) => All(config).Contains(password);

        public static bool IsUsedBy(IConfiguration config, SystemUserEntity user) =>
            All(config).Any(password => _known.GetOrAdd((user.Password, password), _ => PasswordHasher.VerifyPassword(user, password)));

        private static IEnumerable<string> All(IConfiguration config) =>
            new[] { PasswordHasher.InitialPassword, ForReset(config) }.Where(x => !string.IsNullOrEmpty(x)).Distinct();
    }

    /// <summary>
    /// Marks what a user can still do before changing the initial password
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class InitialPasswordAllowedAttribute : Attribute
    {
    }
}

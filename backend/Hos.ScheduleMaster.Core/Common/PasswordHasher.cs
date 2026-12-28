using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// Salted, slow hashes for the passwords of the users and for the secrets of the open API.
    /// Both are made from the MD5 of the password, which is all that versions before 3.0.0 saved: so every user can be upgraded at once,
    /// without waiting for the next login, and the secrets that API clients calculate stay the same.
    /// </summary>
    public static class PasswordHasher
    {
        /// <summary>
        /// The password of the user that a new database starts with
        /// </summary>
        public const string InitialPassword = "111111";

        private const string Prefix = "pbkdf2$";
        private const int Iterations = 600_000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        /// <summary>
        /// The secret that belongs to a saved hash, as a fast hash, so that not every API request has to calculate the slow one
        /// </summary>
        private static readonly ConcurrentDictionary<string, byte[]> _knownSecrets = new();

        /// <summary>
        /// Set the password of a user and the API secret that belongs to it
        /// </summary>
        public static void SetPassword(SystemUserEntity user, string password) => SetMD5(user, SecurityHelper.MD5(password));

        private static void SetMD5(SystemUserEntity user, string md5)
        {
            user.Password = Hash(md5);
            user.ApiSecret = Hash(ApiSecret(user.UserName, md5));
        }

        public static bool VerifyPassword(SystemUserEntity user, string password)
        {
            string md5 = SecurityHelper.MD5(password);
            return IsOld(user) ? Same(user.Password, md5) : Verify(user.Password, md5);
        }

        /// <summary>
        /// Check the secret in the header of an API request
        /// </summary>
        public static bool VerifyApiSecret(SystemUserEntity user, string secret)
        {
            if (IsOld(user)) return Same(ApiSecret(user.UserName, user.Password), secret);
            if (string.IsNullOrEmpty(user.ApiSecret)) return false;
            var fast = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
            if (_knownSecrets.TryGetValue(user.ApiSecret, out var known)) return CryptographicOperations.FixedTimeEquals(known, fast);
            if (!Verify(user.ApiSecret, secret)) return false;
            _knownSecrets[user.ApiSecret] = fast;
            return true;
        }

        /// <summary>
        /// Whether only the MD5 of the password is saved
        /// </summary>
        public static bool IsOld(SystemUserEntity user) => !user.Password.StartsWith(Prefix);

        /// <summary>
        /// Replace the MD5 hashes that older versions saved
        /// </summary>
        /// <returns>Number of users changed</returns>
        public static int UpgradeUsers(SmDbContext db)
        {
            var users = db.SystemUsers.AsNoTracking().Where(x => !x.Password.StartsWith(Prefix)).ToList();
            var old = users.ToDictionary(x => x.Id, x => x.Password);
            Parallel.ForEach(users, x => SetMD5(x, x.Password));
            //A password that was changed in the meantime stays
            return users.Sum(user =>
            {
                string before = old[user.Id];
                return db.SystemUsers.Where(x => x.Id == user.Id && x.Password == before)
                    .ExecuteUpdate(s => s.SetProperty(x => x.Password, user.Password).SetProperty(x => x.ApiSecret, user.ApiSecret));
            });
        }

        /// <summary>
        /// What an API client sends, see the documents
        /// </summary>
        private static string ApiSecret(string userName, string md5) => SecurityHelper.MD5($"{userName}{md5}{userName}");

        private static string Hash(string value)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            return $"{Prefix}{Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(Derive(value, salt, Iterations))}";
        }

        private static bool Verify(string saved, string value)
        {
            var parts = saved.Split('$');
            return parts.Length == 4 && int.TryParse(parts[1], out int iterations)
                && CryptographicOperations.FixedTimeEquals(Derive(value, Convert.FromBase64String(parts[2]), iterations), Convert.FromBase64String(parts[3]));
        }

        private static byte[] Derive(string value, byte[] salt, int iterations) =>
            Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(value), salt, iterations, HashAlgorithmName.SHA256, HashSize);

        private static bool Same(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    }
}

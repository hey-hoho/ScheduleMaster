using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    public class AccountServiceTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        private SystemUserEntity AddUser(string name, SystemUserStatus status = SystemUserStatus.Available, string password = "pwd")
        {
            var user = new SystemUserEntity
            {
                UserName = name,
                RealName = name,
                Password = SecurityHelper.MD5(password),
                Status = (int)status,
                CreateTime = DateTime.Now
            };
            _m.Database.Seed(user);
            return user;
        }

        private SystemUserEntity User(int id) => _m.Database.Query(db => db.SystemUsers.Single(x => x.Id == id));

        [Fact]
        public void LoginCheck_SeededAdmin_LogsInWithDefaultPassword()
        {
            var user = _m.Accounts.LoginCheck("admin", "111111");

            Assert.NotNull(user);
            Assert.NotNull(User(1).LastLoginTime);
        }

        [Fact]
        public void LoginCheck_RejectsWrongPasswordAndUnavailableUsers()
        {
            AddUser("disabled", SystemUserStatus.Disabled);
            AddUser("deleted", SystemUserStatus.Deleted);

            Assert.Null(_m.Accounts.LoginCheck("admin", "wrong"));
            Assert.Null(_m.Accounts.LoginCheck("nobody", "pwd"));
            Assert.Null(_m.Accounts.LoginCheck("disabled", "pwd"));
            Assert.Null(_m.Accounts.LoginCheck("deleted", "pwd"));
        }

        [Fact]
        public void AddUser_HashesPasswordAndEnablesUser()
        {
            var user = new SystemUserEntity { UserName = "tom", RealName = "Tom", Password = "secret" };

            Assert.True(_m.Accounts.AddUser(user));

            var saved = User(user.Id);
            Assert.StartsWith("pbkdf2$", saved.Password);
            Assert.DoesNotContain(SecurityHelper.MD5("secret"), saved.Password + saved.ApiSecret);
            Assert.Equal((int)SystemUserStatus.Available, saved.Status);
            Assert.NotNull(_m.Accounts.LoginCheck("tom", "secret"));
        }

        [Fact]
        public void CheckUserName_IsCaseInsensitive_AndAllowsTheUsersOwnName()
        {
            var tom = AddUser("Tom");

            Assert.False(_m.Accounts.CheckUserName("tom"));
            Assert.False(_m.Accounts.CheckUserName("ADMIN"));
            Assert.True(_m.Accounts.CheckUserName("jerry"));
            Assert.True(_m.Accounts.CheckUserName("TOM", tom.Id));
            Assert.False(_m.Accounts.CheckUserName("admin", tom.Id));
        }

        [Fact]
        public void EditUser_ChangesProfileButNotUserName()
        {
            var tom = AddUser("tom");

            _m.Accounts.EditUser(new SystemUserEntity { Id = tom.Id, UserName = "hacked", RealName = "Tom Cat", Email = "tom@example.com", Phone = "123" });

            var saved = User(tom.Id);
            Assert.Equal("tom", saved.UserName);
            Assert.Equal("Tom Cat", saved.RealName);
            Assert.Equal("tom@example.com", saved.Email);
            Assert.Equal("123", saved.Phone);
        }

        [Fact]
        public void UpdateStatusAndPassword()
        {
            var tom = AddUser("tom");

            Assert.True(_m.Accounts.UpdateUserStatus(tom.Id, (int)SystemUserStatus.Disabled));
            Assert.Null(_m.Accounts.LoginCheck("tom", "pwd"));

            _m.Accounts.UpdateUserStatus(tom.Id, (int)SystemUserStatus.Available);
            Assert.True(_m.Accounts.UpdateUserPassword(tom.Id, "new"));
            Assert.Null(_m.Accounts.LoginCheck("tom", "pwd"));
            Assert.NotNull(_m.Accounts.LoginCheck("tom", "new"));
        }

        [Fact]
        public void UpgradeUsers_KeepsPasswordsAndApiSecrets()
        {
            var tom = AddUser("tom");
            string secret = SecurityHelper.MD5($"tom{SecurityHelper.MD5("pwd")}tom");
            Assert.True(PasswordHasher.VerifyApiSecret(User(tom.Id), secret));

            //The seeded admin too
            Assert.Equal(2, _m.Database.Query(PasswordHasher.UpgradeUsers));
            Assert.Equal(0, _m.Database.Query(PasswordHasher.UpgradeUsers));

            var saved = User(tom.Id);
            Assert.False(PasswordHasher.IsOld(saved));
            Assert.InRange(saved.Password.Length, 60, 200);
            Assert.NotNull(_m.Accounts.LoginCheck("tom", "pwd"));
            Assert.NotNull(_m.Accounts.LoginCheck("admin", "111111"));
            Assert.Null(_m.Accounts.LoginCheck("tom", "wrong"));
            //The saved hashes are no use for signing in
            Assert.Null(_m.Accounts.LoginCheck("tom", saved.Password));
            for (int i = 0; i < 2; i++)
            {
                Assert.True(PasswordHasher.VerifyApiSecret(saved, secret));
                Assert.False(PasswordHasher.VerifyApiSecret(saved, saved.ApiSecret));
                Assert.False(PasswordHasher.VerifyApiSecret(saved, "wrong"));
            }

            _m.Accounts.UpdateUserPassword(tom.Id, "new");
            Assert.False(PasswordHasher.VerifyApiSecret(User(tom.Id), secret));
            Assert.True(PasswordHasher.VerifyApiSecret(User(tom.Id), SecurityHelper.MD5($"tom{SecurityHelper.MD5("new")}tom")));
        }

        [Fact]
        public void Queries_HideDeletedUsers()
        {
            AddUser("a");
            AddUser("b", SystemUserStatus.Disabled);
            var deleted = AddUser("c", SystemUserStatus.Deleted);

            Assert.Equal(3, _m.Accounts.QueryUserCount(null));
            Assert.Equal(1, _m.Accounts.QueryUserCount((int)SystemUserStatus.Disabled));
            Assert.Equal(3, _m.Accounts.GetUserAll().Count);
            Assert.Equal(3, _m.Accounts.GetUserPager(new ListPager<SystemUserEntity>(1, 10)).Total);
            Assert.Null(_m.Accounts.GetUserById(deleted.Id));
            Assert.Null(_m.Accounts.GetUserbyUserName("c"));
            Assert.Equal("a", _m.Accounts.GetUserbyUserName("a").UserName);
        }
    }
}

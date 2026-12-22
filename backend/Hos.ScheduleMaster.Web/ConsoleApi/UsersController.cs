using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class UserForm
    {
        public string UserName { get; set; }

        public string Password { get; set; }

        public string RealName { get; set; }

        public string Phone { get; set; }

        public string Email { get; set; }

        public Dictionary<string, string> Validate(bool isNew)
        {
            var errors = new Dictionary<string, string>();
            UserName = UserName?.Trim();
            RealName = RealName?.Trim();
            Phone = Phone?.Trim();
            Email = Email?.Trim();
            if (isNew)
            {
                if (string.IsNullOrEmpty(UserName)) errors["userName"] = "请填写用户名";
                else if (UserName.Length > UsersController.MaxLength) errors["userName"] = $"最多 {UsersController.MaxLength} 个字符";
                if (string.IsNullOrEmpty(Password)) errors["password"] = "请填写密码";
                else if (Password.Length > UsersController.MaxLength) errors["password"] = $"最多 {UsersController.MaxLength} 个字符";
            }
            if (string.IsNullOrEmpty(RealName)) errors["realName"] = "请填写姓名";
            else if (RealName.Length > 50) errors["realName"] = "最多 50 个字符";
            if (Phone?.Length > 15) errors["phone"] = "最多 15 个字符";
            if (!string.IsNullOrEmpty(Email) && (Email.Length > 500 || !MailServerSetting.IsEmailAddress(Email))) errors["email"] = "邮箱格式不正确";
            return errors;
        }
    }

    [Route(Prefix + "/users")]
    public class UsersController : ConsoleApiController
    {
        /// <summary>
        /// Longest user name and password
        /// </summary>
        public const int MaxLength = 20;

        [Autowired]
        public IConfiguration _config { get; set; }

        [HttpGet]
        public ActionResult List(string name, int page = 1, int size = 10)
        {
            var pager = new ListPager<SystemUserEntity>(PageOf(page), SizeOf(size));
            if (!string.IsNullOrWhiteSpace(name))
            {
                name = name.Trim();
                pager.AddFilter(x => x.UserName.Contains(name) || x.RealName.Contains(name));
            }
            pager = _accountService.GetUserPager(pager);
            return Done(new
            {
                pager.Total,
                All = _accountService.QueryUserCount(null),
                Locked = _accountService.QueryUserCount((int)SystemUserStatus.Disabled),
                Rows = pager.Rows.Select(View)
            });
        }

        private static object View(SystemUserEntity user) => new
        {
            user.Id,
            user.UserName,
            user.RealName,
            user.Phone,
            user.Email,
            user.Status,
            user.CreateTime,
            LastLogin = user.LastLoginTime
        };

        [HttpGet("{id:int}")]
        public ActionResult Get(int id)
        {
            var user = _accountService.GetUserById(id);
            return user == null ? Missing("用户不存在或已删除") : Done(View(user));
        }

        [HttpPost]
        public ActionResult Add([FromBody] UserForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = form.Validate(isNew: true);
            if (!errors.ContainsKey("userName") && !_accountService.CheckUserName(form.UserName)) errors["userName"] = "用户名已存在，已删除的用户名也不能再用";
            if (errors.Count > 0) return Invalid(errors);
            var user = new SystemUserEntity { UserName = form.UserName, Password = form.Password, RealName = form.RealName, Phone = form.Phone, Email = form.Email };
            return _accountService.AddUser(user) ? Done(new { user.Id }) : Fail("用户创建失败");
        }

        [HttpPut("{id:int}")]
        public ActionResult Edit(int id, [FromBody] UserForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = form.Validate(isNew: false);
            if (errors.Count > 0) return Invalid(errors);
            if (_accountService.GetUserById(id) == null) return Missing("用户不存在或已删除");
            //Nothing to write when nothing changed, so the result does not tell whether it worked
            _accountService.EditUser(new SystemUserEntity { Id = id, RealName = form.RealName, Phone = form.Phone, Email = form.Email });
            return Done();
        }

        [HttpPost("{id:int}/enable")]
        public ActionResult Enable(int id) => SetStatus(id, SystemUserStatus.Available);

        [HttpPost("{id:int}/disable")]
        public ActionResult Disable(int id) => id == CurrentUser.Id ? Fail("不能禁用自己的账号") : SetStatus(id, SystemUserStatus.Disabled);

        [HttpDelete("{id:int}")]
        public ActionResult Delete(int id) => id == CurrentUser.Id ? Fail("不能删除自己的账号") : SetStatus(id, SystemUserStatus.Deleted);

        private ActionResult SetStatus(int id, SystemUserStatus status)
        {
            if (_accountService.GetUserById(id) == null) return Missing("用户不存在或已删除");
            _accountService.UpdateUserStatus(id, (int)status);
            return Done();
        }

        [HttpPost("{id:int}/reset-password")]
        public ActionResult ResetPassword(int id)
        {
            if (_accountService.GetUserById(id) == null) return Missing("用户不存在或已删除");
            string password = _config.GetValue<string>("AppSettings:AdminDefaultPwd");
            if (string.IsNullOrEmpty(password)) return Fail("没有配置默认密码（AppSettings:AdminDefaultPwd）");
            _accountService.UpdateUserPassword(id, password);
            return Done();
        }
    }
}

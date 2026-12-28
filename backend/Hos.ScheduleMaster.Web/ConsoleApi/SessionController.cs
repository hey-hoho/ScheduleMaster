using System.Security.Claims;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class LoginForm
    {
        public string UserName { get; set; }

        public string Password { get; set; }
    }

    public class PasswordForm
    {
        public string Current { get; set; }

        public string Password { get; set; }
    }

    [Route(Prefix + "/session")]
    public class SessionController : ConsoleApiController
    {
        [Autowired]
        public IConfiguration _config { get; set; }

        /// <summary>
        /// Who is signed in
        /// </summary>
        [HttpGet, InitialPasswordAllowed]
        public ActionResult Get() => Done(View(CurrentUser));

        [HttpPost, AllowAnonymous]
        public async Task<ActionResult> Login([FromBody] LoginForm form)
        {
            if (string.IsNullOrWhiteSpace(form?.UserName) || string.IsNullOrEmpty(form.Password))
            {
                return Fail("请输入用户名和密码");
            }
            var user = _accountService.LoginCheck(form.UserName.Trim(), form.Password);
            if (user == null)
            {
                return Fail("用户名或密码错误");
            }
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Name, user.UserName),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ConsoleLoginAttribute.StampClaim, ConsoleLoginAttribute.Stamp(user))
            }, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            return Done(View(user));
        }

        [HttpDelete, AllowAnonymous]
        public async Task<ActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Done();
        }

        /// <summary>
        /// Change the password of the signed-in user; every login made with the old one ends
        /// </summary>
        [HttpPost("password"), InitialPasswordAllowed]
        public async Task<ActionResult> ChangePassword([FromBody] PasswordForm form)
        {
            var errors = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(form?.Current)) errors["current"] = "请填写当前密码";
            else if (!PasswordHasher.VerifyPassword(CurrentUser, form.Current)) errors["current"] = "当前密码不正确";
            if (string.IsNullOrEmpty(form?.Password)) errors["password"] = "请填写新密码";
            else if (form.Password.Length > UsersController.MaxLength) errors["password"] = $"最多 {UsersController.MaxLength} 个字符";
            else if (form.Password == form.Current) errors["password"] = "不能和当前密码相同";
            else if (InitialPassword.Is(_config, form.Password)) errors["password"] = "不能使用初始密码";
            if (errors.Count > 0) return Invalid(errors);

            _accountService.UpdateUserPassword(CurrentUser.Id, form.Password);
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Done();
        }

        private object View(SystemUserEntity user) => new
        {
            user.Id,
            user.UserName,
            user.RealName,
            user.Email,
            MustChangePassword = InitialPassword.IsUsedBy(_config, user),
            Version = AppVersion
        };

        /// <summary>
        /// All projects of a release share the version of the Base package
        /// </summary>
        public static readonly string AppVersion = typeof(Base.TaskBase).Assembly.GetName().Version?.ToString(3);
    }
}

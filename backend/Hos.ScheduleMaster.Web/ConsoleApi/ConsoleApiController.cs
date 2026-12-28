using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Web.Extension;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    /// <summary>
    /// The body of every console API response
    /// </summary>
    public class ConsoleResult
    {
        public bool Success { get; set; }

        public string Message { get; set; }

        public object Data { get; set; }

        /// <summary>
        /// Messages to show next to the form fields, by field name
        /// </summary>
        public Dictionary<string, string> Errors { get; set; }

        /// <summary>
        /// Time on the server, so that the page can tell how far away a run is even when its own clock is off
        /// </summary>
        public DateTime Now { get; set; } = DateTime.Now;
    }

    public static class ConsoleJson
    {
        public static readonly JsonSerializerOptions Options = CreateOptions();

        private static JsonSerializerOptions CreateOptions()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            options.Converters.Add(new DateTimeConverter());
            return options;
        }

        public static JsonResult Result(ConsoleResult result, int statusCode = 200)
        {
            return new JsonResult(result, Options) { StatusCode = statusCode };
        }
    }

    /// <summary>
    /// Base of the controllers behind the console pages. They use the login cookie;
    /// the open API under /api uses the request headers instead (see AccessControlFilter), so these are not marked as [ApiController].
    /// </summary>
    [ConsoleLogin]
    public abstract class ConsoleApiController : ControllerBase
    {
        public const string Prefix = "console-api";

        [Autowired]
        public IAccountService _accountService { get; set; }

        /// <summary>
        /// The signed-in user, set by ConsoleLoginAttribute
        /// </summary>
        protected SystemUserEntity CurrentUser => HttpContext.Items[ConsoleLoginAttribute.UserKey] as SystemUserEntity;

        protected ActionResult Done(object data = null, string message = null)
        {
            return ConsoleJson.Result(new ConsoleResult { Success = true, Message = message, Data = data });
        }

        protected ActionResult Fail(string message)
        {
            return ConsoleJson.Result(new ConsoleResult { Success = false, Message = message });
        }

        protected ActionResult Invalid(Dictionary<string, string> errors)
        {
            return ConsoleJson.Result(new ConsoleResult { Success = false, Message = errors.Values.First(), Errors = errors });
        }

        protected ActionResult Missing(string message)
        {
            return ConsoleJson.Result(new ConsoleResult { Success = false, Message = message }, StatusCodes.Status404NotFound);
        }

        protected ActionResult From(ServiceResponseMessage result)
        {
            //Messages of the services end with a half-width exclamation mark
            string message = result.Message?.TrimEnd('!', '！');
            return result.Success ? Done(result.Data, message) : Fail(message);
        }

        protected static int PageOf(int page) => Math.Max(page, 1);

        protected static int SizeOf(int size) => Math.Clamp(size, 1, 100);
    }

    /// <summary>
    /// Answers 401 unless the request comes from a signed-in user whose account is still active,
    /// and 403 while that user still has an initial password
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class ConsoleLoginAttribute : Attribute, IAuthorizationFilter
    {
        public const string UserKey = "console-user";

        public const string StampClaim = "smc:stamp";

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (context.ActionDescriptor.EndpointMetadata.Any(x => x is IAllowAnonymous)) return;
            var service = context.HttpContext.RequestServices.GetRequiredService<SmDbContext>();
            var user = FindUser(context.HttpContext.User, id => service.SystemUsers.FirstOrDefault(x => x.Id == id));
            if (user == null)
            {
                context.Result = ConsoleJson.Result(new ConsoleResult { Success = false, Message = "登录已失效，请重新登录" }, StatusCodes.Status401Unauthorized);
                return;
            }
            if (!context.ActionDescriptor.EndpointMetadata.Any(x => x is InitialPasswordAllowedAttribute)
                && InitialPassword.IsUsedBy(context.HttpContext.RequestServices.GetRequiredService<IConfiguration>(), user))
            {
                context.Result = ConsoleJson.Result(new ConsoleResult { Success = false, Message = "正在使用初始密码，请先修改密码" }, StatusCodes.Status403Forbidden);
                return;
            }
            context.HttpContext.Items[UserKey] = user;
        }

        public static SystemUserEntity FindUser(ClaimsPrincipal principal, Func<int, SystemUserEntity> find)
        {
            if (principal?.Identity?.IsAuthenticated != true) return null;
            if (!int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out int id)) return null;
            var user = find(id);
            if (user == null || user.Status != (int)SystemUserStatus.Available) return null;
            //A login made before the password was changed is no longer valid
            return principal.FindFirstValue(StampClaim) == Stamp(user) ? user : null;
        }

        /// <summary>
        /// Changes with the password without revealing its hash
        /// </summary>
        public static string Stamp(SystemUserEntity user)
        {
            return SecurityHelper.MD5($"{user.Id}:{user.Password}:console")[..16];
        }
    }
}

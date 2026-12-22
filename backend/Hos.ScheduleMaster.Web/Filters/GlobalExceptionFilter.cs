using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Web.ConsoleApi;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Hos.ScheduleMaster.Web.Filters
{
    public class GlobalExceptionFilter : IExceptionFilter
    {
        private const string Message = "服务出现异常请稍后再试！";

        public void OnException(ExceptionContext context)
        {
            LogHelper.Error(context.HttpContext.Request.Path, context.Exception);
            if (context.HttpContext.Request.Path.StartsWithSegments("/" + ConsoleApiController.Prefix))
            {
                context.Result = ConsoleJson.Result(new ConsoleResult { Success = false, Message = "服务出现异常，请稍后再试。原因可以在系统日志里查看" }, StatusCodes.Status500InternalServerError);
            }
            else
            {
                context.Result = new ObjectResult(new { Success = false, Message }) { StatusCode = StatusCodes.Status500InternalServerError };
            }
            context.ExceptionHandled = true;
        }
    }
}

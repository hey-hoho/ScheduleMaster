using Hos.ScheduleMaster.Core.Log;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.QuartzHost.Filters
{
    public class ApiValidationFilter : IActionFilter
    {
        private readonly Lease.NodeLease _lease;

        public ApiValidationFilter(Lease.NodeLease lease)
        {
            _lease = lease;
        }

        public void OnActionExecuted(ActionExecutedContext context)
        {
        }

        public void OnActionExecuting(ActionExecutingContext context)
        {
            var anonymous = (context.ActionDescriptor as ControllerActionDescriptor).MethodInfo.GetCustomAttributes(typeof(AllowAnonymousAttribute), false);
            if (anonymous.Any())
            {
                return;
            }
            var secret = context.HttpContext.Request.Headers["sm_secret"].FirstOrDefault();
            if (!IsValidSecret(_lease.Secret, secret))
            {
                LogHelper.Warn($"worker api unauthorized request: {context.HttpContext.Request.Path}");
                context.Result = new UnauthorizedResult();
            }
        }

        /// <summary>
        /// Validate the access key; reject every request while this process does not hold the node (empty key), and use a fixed-time comparison to avoid timing attacks
        /// </summary>
        private static bool IsValidSecret(string expected, string actual)
        {
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(actual))
            {
                return false;
            }
            return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(expected),
                System.Text.Encoding.UTF8.GetBytes(actual));
        }
    }
}

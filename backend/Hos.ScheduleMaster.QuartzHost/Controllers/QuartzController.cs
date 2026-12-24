using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.QuartzHost.Controllers
{
    [ApiController]
    [Route("api/[controller]/[action]")]
    public class QuartzController : ControllerBase
    {
        private readonly ScheduleReconciler _reconciler;

        public QuartzController(ScheduleReconciler reconciler)
        {
            _reconciler = reconciler;
        }

        /// <summary>
        /// The master has changed this task: bring it to what the database says now
        /// </summary>
        /// <returns>400 with the reason when the task cannot be loaded, 503 while this node does not run tasks</returns>
        [HttpPost]
        public async Task<IActionResult> Sync([FromForm]Guid sid)
        {
            var result = await _reconciler.Sync(sid);
            return result.Outcome switch
            {
                SyncOutcome.Done => Ok(),
                SyncOutcome.Failed => new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = result.Message, ContentType = "text/plain; charset=utf-8" },
                _ => StatusCode(StatusCodes.Status503ServiceUnavailable)
            };
        }

        /// <param name="sid"></param>
        /// <param name="triggerType"></param>
        /// <param name="triggerId">The task that triggers it</param>
        /// <param name="triggerName">The title of that task, or the user who runs it by hand</param>
        /// <param name="previousResult">Result of the task that triggers it, as JSON; empty when it is run by hand</param>
        [HttpPost]
        public async Task<IActionResult> RunOnce([FromForm]Guid sid, [FromForm]ScheduleTriggerType triggerType = ScheduleTriggerType.Manual, [FromForm]Guid? triggerId = null,
            [FromForm]string triggerName = null, [FromForm]string previousResult = null)
        {
            object previous = string.IsNullOrEmpty(previousResult) ? null : System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(previousResult);
            bool success = await QuartzManager.RunOnce(sid, new RunTrigger(triggerType, triggerName, triggerId), previous);
            if (success) return Ok();
            return BadRequest();
        }

        [HttpGet, AllowAnonymous]
        public IActionResult Get()
        {
            return Ok("");
        }
    }
}

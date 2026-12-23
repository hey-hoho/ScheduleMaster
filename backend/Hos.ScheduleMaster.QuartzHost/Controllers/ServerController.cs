using Hos.ScheduleMaster.QuartzHost.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.QuartzHost.Controllers
{
    [ApiController]
    [Route("api/[controller]/[action]")]
    public class ServerController : ControllerBase
    {
        private readonly Lease.NodeLifecycle _lifecycle;

        public ServerController(Lease.NodeLifecycle lifecycle)
        {
            _lifecycle = lifecycle;
        }

        /// <summary>
        /// The master has changed the row of this node: read it now. Waiting for running tasks may take long, so this does not wait for the end of it.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> Sync()
        {
            await Task.WhenAny(_lifecycle.Sync(), Task.Delay(TimeSpan.FromSeconds(5)));
            return Ok();
        }

        private static readonly DateTime StartTime = System.Diagnostics.Process.GetCurrentProcess().StartTime;

        /// <summary>
        /// What the home page shows. Anyone who can reach the worker can read it, so it has no addresses, task names or settings,
        /// and it is answered from memory without asking the database.
        /// </summary>
        [HttpGet, AllowAnonymous]
        public async Task<IActionResult> Status()
        {
            var (_, running, tasks) = await QuartzManager.GetSummary();
            return Ok(new
            {
                Name = Core.ConfigurationCache.NodeSetting?.IdentityName,
                _lifecycle.State,
                Running = running,
                Tasks = tasks,
                Delayed = DelayedTask.DelayPlanManager.Count,
                StartTime = StartTime.ToString("yyyy-MM-dd HH:mm:ss"),
                Now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Version = typeof(Base.TaskBase).Assembly.GetName().Version?.ToString(3)
            });
        }
    }
}

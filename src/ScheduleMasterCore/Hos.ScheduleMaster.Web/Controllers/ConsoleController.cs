using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Web.Extension;
using Microsoft.AspNetCore.Mvc;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;

namespace Hos.ScheduleMaster.Web.Controllers
{
    public class ConsoleController : AdminController
    {
        [Autowired]
        public IScheduleService _scheduleService { get; set; }

        [Autowired]
        public INodeService _nodeService { get; set; }

        public IActionResult Index()
        {
            ViewBag.CurrentAdmin = CurrentAdmin;
            return View();
        }

        public IActionResult MySchedule()
        {
            ViewBag.PagerQueryUrl = Url.Action("QueryCurrentUserPager", "Schedule");
            return View("../Schedule/Index");
        }

        public ActionResult Home()
        {
            //Top tasks I am responsible for, newest first
            var pager = new ListPager<ScheduleInfo>(1, 7);
            ViewBag.MySchedule = _scheduleService.QueryPager(pager, CurrentAdmin.Id).Rows;
            return View();
        }

        [HttpGet]
        public ActionResult GetHomeSummary()
        {
            //Total tasks
            int task_total = _scheduleService.QueryScheduleCount(null);
            //Running tasks
            int task_running = _scheduleService.QueryScheduleCount((int)ScheduleStatus.Running);
            //Total users
            int user_total = _accountService.QueryUserCount(null);
            //Total runs
            int trace_total = _scheduleService.QueryTraceCount(null);
            //Total successful runs
            int trace_success = _scheduleService.QueryTraceCount(1);
            //Total failed runs
            int trace_failed = _scheduleService.QueryTraceCount(2);
            //Total nodes
            int worker_total = _nodeService.QueryWorkerCount(null);
            //Working nodes
            int worker_running = _nodeService.QueryWorkerCount(2);
            //Idle nodes
            int worker_ready = _nodeService.QueryWorkerCount(1);
            //Successful runs in the last week
            object weekly_success = _scheduleService.QueryTraceWeeklyReport(1);
            //Failed runs in the last week
            object weekly_failed = _scheduleService.QueryTraceWeeklyReport(2);
            return this.JsonNet(true, data: new { task_total, task_running, user_total, trace_total, trace_success, trace_failed, worker_total, worker_running, worker_ready, weekly_success, weekly_failed });
        }
    }
}
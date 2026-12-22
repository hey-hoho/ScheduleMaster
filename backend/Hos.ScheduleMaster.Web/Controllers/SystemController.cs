using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Web.Extension;
using Hos.ScheduleMaster.Web.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Web.Controllers
{
    public class SystemController : AdminController
    {
        [Autowired]
        public ISystemService _systemService { get; set; }

        [Autowired]
        public INodeService _nodeService { get; set; }

        [Autowired]
        public IScheduleService _scheduleService { get; set; }

        // GET: System
        public ActionResult Index()
        {
            return View();
        }

        /// <summary>
        /// Node list page
        /// </summary>
        /// <returns></returns>
        public ActionResult Node()
        {
            return View();
        }

        /// <summary>
        /// Paged node data
        /// </summary>
        /// <returns></returns>
        public ActionResult QueryNodePager(string keyword)
        {
            var pager = new ListPager<ServerNodeEntity>(PageIndex, PageSize);
            if (!string.IsNullOrEmpty(keyword))
            {
                pager.AddFilter(x => x.MachineName.Contains(keyword) || x.NodeName.Contains(keyword) || x.Host.Contains(keyword));
            }
            pager = _nodeService.QueryNodePager(pager);
            return GridData(pager.Total, pager.Rows);
        }

        /// <summary>
        /// Node edit page
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public ActionResult NodeEdit(string name = "")
        {
            if (string.IsNullOrEmpty(name))
            {
                return View();
            }
            var entity = _nodeService.GetNodeByName(name);
            if (entity == null)
            {
                return PageNotFound();
            }
            return View(entity);
        }

        /// <summary>
        /// Save node information
        /// </summary>
        /// <param name="entity"></param>
        /// <returns></returns>
        [HttpPost, AjaxRequestOnly]
        public ActionResult NodeSave(ServerNodeEntity entity)
        {
            if (ModelState.IsValid)
            {
                string savetype = Request.Form["savetype"].ToString();
                if (savetype == "edit")
                {
                    var result = _nodeService.EditNode(entity);
                    if (result)
                    {
                        return SuccessTip("编辑节点成功！", Url.Action("Node"));
                    }
                    return DangerTip("编辑节点失败！");
                }
                else if (savetype == "add")
                {
                    if (_nodeService.GetNodeByName(entity.NodeName) != null)
                    {
                        return DangerTip("节点名称已存在！");
                    }
                    var result = _nodeService.AddNode(entity);
                    if (result)
                    {
                        return SuccessTip("新增节点成功！", Url.Action("Node"));
                    }
                    return DangerTip("新增节点失败！");
                }
            }
            return DangerTip("数据验证失败！");
        }

        /// <summary>
        /// Connect a node
        /// </summary>
        /// <returns></returns>
        [HttpPost, AjaxRequestOnly]
        public async Task<ActionResult> NodeConnect(string name)
        {
            var result = await _nodeService.NodeSwich(name, 1);
            if (result)
            {
                return this.JsonNet(true, "操作成功！");
            }
            return this.JsonNet(false, "操作失败！");
        }

        /// <summary>
        /// Enable a node
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost, AjaxRequestOnly]
        public async Task<ActionResult> NodeEnable(string name)
        {
            var result = await _nodeService.NodeSwich(name, 3);
            if (result)
            {
                return this.JsonNet(true, "操作成功！");
            }
            return this.JsonNet(false, "操作失败！");
        }

        /// <summary>
        /// Shut down a node
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost, AjaxRequestOnly]
        public async Task<ActionResult> NodeDisable(string name)
        {
            var result = await _nodeService.NodeSwich(name, 2);
            if (result)
            {
                return this.JsonNet(true, "操作成功！");
            }
            return this.JsonNet(false, "操作失败！");
        }

        /// <summary>
        /// Delete a node
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        [HttpPost, AjaxRequestOnly]
        public ActionResult NodeDelete(string name)
        {
            var result = _nodeService.DeleteNode(name);
            if (result)
            {
                return this.JsonNet(true, "删除成功！");
            }
            return this.JsonNet(false, "删除失败！");
        }

        /// <summary>
        /// Parameter configuration page
        /// </summary>
        /// <returns></returns>
        public ActionResult Config()
        {
            var data = _systemService.GetConfigList();
            //Default recipient of the test email
            ViewBag.AdminEmail = CurrentAdmin?.Email;
            return View(data);
        }

        /// <summary>
        /// Send a test email with the email settings as they are in the form, saved or not
        /// </summary>
        [HttpPost]
        public async Task<ActionResult> TestEmail(
            [FromForm(Name = ConfigurationCache.Email_SmtpServer)] string server,
            [FromForm(Name = ConfigurationCache.Email_SmtpPort)] string port,
            [FromForm(Name = ConfigurationCache.Email_FromAccount)] string account,
            [FromForm(Name = ConfigurationCache.Email_FromAccountPwd)] string password,
            string to)
        {
            var setting = new MailServerSetting
            {
                Server = server?.Trim(),
                Port = int.TryParse(port?.Trim(), out int p) ? p : 0,
                Account = account?.Trim(),
                Password = password
            };
            string invalid = setting.Validate();
            if (invalid != null)
            {
                return this.JsonNet(false, invalid);
            }
            to = to?.Trim();
            var admin = CurrentAdmin;
            if (string.IsNullOrEmpty(to) || !MailServerSetting.IsEmailAddress(to))
            {
                return this.JsonNet(false, "请填写有效的收件人邮箱");
            }

            string content = $"<p>这是一封来自ScheduleMaster的测试邮件，收到说明告警邮件配置正确。</p>"
                + $"<p>发送时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}<br/>发送节点：{System.Net.WebUtility.HtmlEncode(ConfigurationCache.NodeSetting?.IdentityName)}<br/>操作人：{System.Net.WebUtility.HtmlEncode(admin?.UserName)}</p>";
            try
            {
                await Task.Run(() => MailKitHelper.SendMail(setting,
                    new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(to, to) },
                    "ScheduleMaster 测试邮件", content));
            }
            catch (Exception ex)
            {
                return this.JsonNet(false, MailKitHelper.DescribeError(ex));
            }
            return this.JsonNet(true, $"测试邮件已发送到{to}，请查收。");
        }

        /// <summary>
        /// Save parameter configuration
        /// </summary>
        /// <param name="form"></param>
        /// <returns></returns>
        [HttpPost]
        public ActionResult SaveConfig(IFormCollection form)
        {
            Dictionary<string, string> items = new Dictionary<string, string>();
            foreach (string key in form.Keys)
            {
                items.Add(key, form[key]);
            }
            bool result = _systemService.SaveConfig(items, CurrentAdmin.UserName);
            if (result)
            {
                ConfigurationCache.Reload();
                return SuccessTip("保存成功！");
            }
            return DangerTip("保存失败！");
        }

        /// <summary>
        /// Log list page
        /// </summary>
        /// <returns></returns>
        public ActionResult Log()
        {
            return View();
        }

        /// <summary>
        /// Query log records
        /// </summary>
        /// <param name="enddate"></param>
        /// <param name="sid"></param>
        /// <param name="startdate"></param>
        /// <param name="category"></param>
        /// <returns></returns>
        [HttpGet]
        public ActionResult QueryLogPager(DateTime? startdate, DateTime? enddate, Guid? sid, int? category)
        {
            var pager = new ListPager<SystemLogEntity>(PageIndex, PageSize);
            if (sid.HasValue)
            {
                pager.AddFilter(m => m.ScheduleId == sid);
            }
            if (category.HasValue && category.Value > 0)
            {
                pager.AddFilter(m => m.Category == category);
            }
            if (startdate.HasValue)
            {
                pager.AddFilter(m => m.CreateTime >= startdate);
            }
            if (enddate.HasValue)
            {
                pager.AddFilter(m => m.CreateTime <= enddate);
            }
            pager = _systemService.QueryLogPager(pager);
            return GridData(pager.Total, pager.Rows);
        }

        /// <summary>
        /// Clear logs page
        /// </summary>
        /// <returns></returns>
        public ActionResult ClearLog()
        {
            List<SelectListItem> selectData = new List<SelectListItem>();
            selectData.Add(new SelectListItem() { Text = "系统日志", Value = "0" });
            selectData.AddRange(_scheduleService.QueryAll().Select(row => new SelectListItem
            {
                Text = row.Title,
                Value = row.Id.ToString(),
                Selected = false
            }));
            ViewBag.TaskList = selectData;
            return View();
        }


        /// <summary>
        /// Clear logs
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="category"></param>
        /// <param name="startdate"></param>
        /// <param name="enddate"></param>
        /// <returns></returns>
        [HttpPost, AjaxRequestOnly]
        public async Task<ActionResult> ClearLog(Guid? sid, int? category, DateTime? startdate, DateTime? enddate)
        {
            var result = await _systemService.DeleteLog(sid, category, startdate, enddate);
            if (result > 0)
            {
                return this.JsonNet(true, $"清理成功！本次清理【{result}】条");
            }
            return this.JsonNet(false, "没有符合条件的记录！");
        }
    }
}

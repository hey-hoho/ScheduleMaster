using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace Hos.ScheduleMaster.Core.Dto
{
    [Serializable]
    public class ScheduleDelayedInfo: ScheduleDelayedEntity
    {

        /// <summary>
        /// Workers that run the task
        /// </summary>
        public List<string> Executors { get; set; }
    }
}

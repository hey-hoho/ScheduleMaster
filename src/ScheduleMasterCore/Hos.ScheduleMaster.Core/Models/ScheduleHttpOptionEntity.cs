using Hos.ScheduleMaster.Core.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("schedulehttpoptions")]
    public class ScheduleHttpOptionEntity : IEntity
    {
        /// <summary>
        /// Task id
        /// </summary>
        [Key]
        [Column("scheduleid"), Required]
        public Guid ScheduleId { get; set; }

        /// <summary>
        /// Request URL
        /// </summary>
        [Column("requesturl"), MaxLength(500), Required]
        [MapperSetting(BindField = "HttpRequestUrl")]
        public string RequestUrl { get; set; }

        /// <summary>
        /// HTTP method
        /// </summary>
        [Column("method"), MaxLength(10), Required]        
        [MapperSetting(BindField = "HttpMethod")]
        public string Method { get; set; }

        /// <summary>
        /// Content type
        /// </summary>
        [Column("contenttype"), MaxLength(50), Required]
        [MapperSetting(BindField = "HttpContentType")]
        public string ContentType { get; set; }

        /// <summary>
        /// Custom headers (JSON)
        /// </summary>
        [Column("headers")]
        [MapperSetting(BindField = "HttpHeaders")]
        public string Headers { get; set; }

        /// <summary>
        /// Request body (JSON)
        /// </summary>
        [Column("body")]
        [MapperSetting(BindField = "HttpBody")]
        public string Body { get; set; }
    }
}

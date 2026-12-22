using System.ComponentModel;

namespace Hos.ScheduleMaster.Core
{
    public class ServiceResponseMessage
    {
        public ServiceResponseMessage() { }

        /// <summary>
        /// Constructor
        /// </summary>
        /// <param name="status"></param>
        /// <param name="msg"></param>
        /// <param name="data"></param>
        public ServiceResponseMessage(ResultStatus status, string msg = "", object data = null)
        {
            this.Status = status;
            this.Message = msg;
            this.Data = data;
        }

        /// <summary>
        /// Whether the call succeeded
        /// </summary>
        public bool Success { get => (int)Status == 1; set { } }

        /// <summary>
        /// Status code
        /// </summary>
        public ResultStatus Status { get; set; }

        /// <summary>
        /// Message
        /// </summary>
        public string Message { get; set; }

        /// <summary>
        /// Returned data
        /// </summary>
        public object Data { get; set; }
    }

    public enum ResultStatus
    {
        /// <summary>
        /// Service error
        /// </summary>
        [Description("服务异常")]
        ServiceError = -2,

        /// <summary>
        /// Illegal request
        /// </summary>
        [Description("非法请求")]
        Illegal = -1,

        /// <summary>
        /// Request failed
        /// </summary>
        [Description("请求失败")]
        Failed = 0,

        /// <summary>
        /// Request succeeded
        /// </summary>
        [Description("请求成功")]
        Success = 1,

        /// <summary>
        /// Login failed
        /// </summary>
        [Description("登录失败")]
        UnAuthorize = 2,

        /// <summary>
        /// Invalid parameters
        /// </summary>
        [Description("参数异常")]
        ParamError = 3,

        /// <summary>
        /// Invalid data
        /// </summary>
        [Description("数据异常")]
        DataException = 4,

        /// <summary>
        /// Validation failed
        /// </summary>
        [Description("验证失败")]
        ValidateError = 5
    }
}

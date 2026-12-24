using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("systemusers")]
    public class SystemUserEntity : IEntity
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required, MaxLength(50)]
        [Column("username")]
        public string UserName { get; set; }

        /// <summary>
        /// Hash of the password, see <see cref="Common.PasswordHasher"/>
        /// </summary>
        [Required, MaxLength(200)]
        [Column("password")]
        public string Password { get; set; }

        /// <summary>
        /// Hash of the secret for the open API
        /// </summary>
        [MaxLength(200)]
        [Column("apisecret")]
        public string ApiSecret { get; set; }

        [Required, MaxLength(50)]
        [Column("realname")]
        public string RealName { get; set; }

        [MaxLength(15)]
        [Column("phone")]
        public string Phone { get; set; }

        [MaxLength(500), EmailAddress(ErrorMessage = "邮箱格式错误")]
        [Column("email")]
        public string Email { get; set; }

        [Required]
        [Column("status")]
        public int Status { get; set; }

        [Column("createtime")]
        public DateTime CreateTime { get; set; }

        [Column("lastlogintime")]
        public DateTime? LastLoginTime { get; set; }
    }

    public enum SystemUserStatus
    {
        /// <summary>
        /// Deleted
        /// </summary>
        [Description("已删除")]
        Deleted = -1,

        /// <summary>
        /// Locked
        /// </summary>
        [Description("已锁定")]
        Disabled = 0,

        /// <summary>
        /// Active
        /// </summary>
        [Description("有效")]
        Available = 1
    }
}

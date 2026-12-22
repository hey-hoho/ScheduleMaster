using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Hos.ScheduleMaster.Core.Interface
{
    public interface IAccountService
    {
        /// <summary>
        /// Log in with an account
        /// </summary>
        /// <param name="userName"></param>
        /// <param name="password"></param>
        /// <returns></returns>
        SystemUserEntity LoginCheck(string userName, string password);

        /// <summary>
        /// Get a user by id
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        SystemUserEntity GetUserById(int id);

        /// <summary>
        /// Find a user by user name
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        SystemUserEntity GetUserbyUserName(string name);

        /// <summary>
        /// Get a page of users
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        ListPager<SystemUserEntity> GetUserPager(ListPager<SystemUserEntity> pager);

        /// <summary>
        /// Get all users that are not deleted
        /// </summary>
        /// <returns></returns>
        List<SystemUserEntity> GetUserAll();

        /// <summary>
        /// Check whether a user name already exists
        /// </summary>
        /// <param name="userName"></param>
        /// <param name="id"></param>
        /// <returns></returns>
        bool CheckUserName(string userName, int id = 0);

        /// <summary>
        /// Add a user
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        bool AddUser(SystemUserEntity model);

        /// <summary>
        /// Edit user details
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        bool EditUser(SystemUserEntity model);

        /// <summary>
        /// Update user status
        /// </summary>
        /// <param name="id"></param>
        /// <param name="status"></param>
        /// <returns></returns>
        bool UpdateUserStatus(int id, int status);

        /// <summary>
        /// Change a user's password
        /// </summary>
        /// <param name="id"></param>
        /// <param name="password"></param>
        /// <returns></returns>
        bool UpdateUserPassword(int id, string password);

        /// <summary>
        /// Count users with the given status
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        int QueryUserCount(int? status);
    }
}

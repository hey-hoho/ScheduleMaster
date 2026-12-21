namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// 程序集任务的程序包（.zip）相关的辅助方法
    /// </summary>
    public static class PluginPackage
    {
        /// <summary>
        /// 校验程序包名称（不含扩展名），只允许单纯的文件名，不能包含路径
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public static bool IsValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Contains(".."))
            {
                return false;
            }
            return name.IndexOfAny(new[] { '/', '\\', ':' }) < 0
                && name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0;
        }
    }
}

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// Helpers for the packages (.zip) of assembly tasks
    /// </summary>
    public static class PluginPackage
    {
        /// <summary>
        /// Validate a package name (without extension): only a plain file name is allowed, no path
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

using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// What a node tells about the machine and the process it runs in
    /// </summary>
    public static class HostInfo
    {
        /// <summary>
        /// When this process started
        /// </summary>
        public static readonly DateTime StartTime = ReadStartTime();

        /// <summary>
        /// Id of the machine: the one that the operating system got when it was installed, or in a container the id of the container.
        /// Unlike the name, it stays the same when the machine is renamed.
        /// </summary>
        public static readonly string Id = FindId(InContainer(), ReadSystemId, Environment.MachineName);

        /// <summary>
        /// A container has no id of its own in the system files, but Docker uses the container id as its host name
        /// </summary>
        public static string FindId(bool inContainer, Func<string> systemId, string machineName)
        {
            string id = null;
            try
            {
                if (!inContainer) id = systemId()?.Trim().Replace("-", "").ToLowerInvariant();
            }
            catch (Exception)
            {
                //No right to read it: the name is still useful
            }
            if (string.IsNullOrEmpty(id)) id = machineName;
            return id.Length > 64 ? id[..64] : id;
        }

        private static bool InContainer() => Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true" || File.Exists("/.dockerenv");

        private static string ReadSystemId()
        {
            if (OperatingSystem.IsWindows())
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                return key?.GetValue("MachineGuid") as string;
            }
            return File.Exists("/etc/machine-id") ? File.ReadAllText("/etc/machine-id") : null;
        }

        private static DateTime ReadStartTime()
        {
            using var process = Process.GetCurrentProcess();
            return process.StartTime;
        }
    }
}

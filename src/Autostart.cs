using System;
using System.IO;
using Microsoft.Win32;

namespace ClashTaskbarStatus
{
    internal static class Autostart
    {
        internal const string ValueName = "ClashTaskbarStatus";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal static string Command(string executable)
        {
            if (string.IsNullOrEmpty(executable) || executable.IndexOf('"') >= 0)
                throw new InvalidOperationException("程序路径无效，无法设置开机启动。");
            return "\"" + Path.GetFullPath(executable) + "\" --background";
        }

        internal static bool IsEnabled(string executable)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false)) {
                string value = key == null ? null : key.GetValue(ValueName) as string;
                return Matches(value, executable) || ManagedExecutable(value) != null;
            }
        }

        internal static void SetEnabled(string executable, bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true)) {
                if (key == null) throw new InvalidOperationException("无法打开当前用户的开机启动设置。");
                SetForKey(key, executable, enabled);
            }
        }

        internal static void SetForKey(RegistryKey key, string executable, bool enabled)
        {
            object raw = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            string existing = raw as string;
            if (enabled) {
                if (raw != null && !Matches(existing, executable) && ManagedExecutable(existing) == null)
                    throw new InvalidOperationException("注册表中已有其他同名开机启动项，请先手动移除。");
                key.SetValue(ValueName, Command(executable), RegistryValueKind.String);
            } else if (existing != null && (Matches(existing, executable) || ManagedExecutable(existing) != null)) {
                key.DeleteValue(ValueName, false);
            }
        }

        private static bool Matches(string value, string executable)
        {
            return string.Equals(value, Command(executable), StringComparison.OrdinalIgnoreCase);
        }

        private static string ManagedExecutable(string value)
        {
            if (string.IsNullOrEmpty(value) || value[0] != '"') return null;
            int end = value.IndexOf('"', 1);
            if (end < 0 || !string.Equals(value.Substring(end + 1).Trim(), "--background", StringComparison.OrdinalIgnoreCase))
                return null;
            string path = value.Substring(1, end - 1);
            if (!Path.IsPathRooted(path)) return null;
            string file = Path.GetFileName(path);
            if (!file.StartsWith("ClashTaskbarStatus", StringComparison.OrdinalIgnoreCase) ||
                !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return null;
            return path;
        }
    }
}

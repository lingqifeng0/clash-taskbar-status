using System;
using Microsoft.Win32;
using ClashTaskbarStatus;

internal static class AutostartTests
{
    private static void Check(bool cond, string msg)
    {
        if (!cond) throw new Exception("FAIL: " + msg);
    }

    private static void Main()
    {
        string exeA = @"C:\Tools\ClashTaskbarStatus.exe";
        string exeB = @"D:\Apps\ClashTaskbarStatus.exe";
        Check(Autostart.Command(exeA) == "\"" + exeA + "\" --background", "command format");

        string tempKeyName = @"Software\ClashTaskbarStatusTest_" + Guid.NewGuid().ToString("N");
        try {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(tempKeyName)) {
                Check(key != null, "created isolated test key");

                Autostart.SetForKey(key, exeA, true);
                string val = key.GetValue(Autostart.ValueName) as string;
                Check(val == "\"" + exeA + "\" --background", "autostart command written");

                // Moving exe path should update cleanly
                Autostart.SetForKey(key, exeB, true);
                val = key.GetValue(Autostart.ValueName) as string;
                Check(val == "\"" + exeB + "\" --background", "moved exe updates cleanly");

                // Disable deletes value
                Autostart.SetForKey(key, exeB, false);
                Check(key.GetValue(Autostart.ValueName) == null, "disable removes value");

                // Foreign value with same name must not be overwritten
                key.SetValue(Autostart.ValueName, "\"C:\\Other\\ForeignApp.exe\"", RegistryValueKind.String);
                bool threw = false;
                try { Autostart.SetForKey(key, exeA, true); }
                catch (InvalidOperationException) { threw = true; }
                Check(threw, "foreign autostart entry protected");

                // Disable should not delete foreign entry
                Autostart.SetForKey(key, exeA, false);
                Check(key.GetValue(Autostart.ValueName) as string == "\"C:\\Other\\ForeignApp.exe\"", "foreign entry preserved on disable");
            }
        } finally {
            try { Registry.CurrentUser.DeleteSubKeyTree(tempKeyName, false); } catch (Exception) { }
        }

        Console.WriteLine("PASS: autostart_test");
    }
}

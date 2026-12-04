using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ClashTaskbarStatus
{
    internal sealed class AppSettings
    {
        public bool ShowOnAllMonitors = false;
        public bool PreferExitLocation = true;

        internal static string DefaultPath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "ClashTaskbarStatus", "config.json");
        }

        internal static AppSettings Load()
        {
            return LoadFrom(DefaultPath());
        }

        internal static AppSettings LoadFrom(string path)
        {
            AppSettings settings = new AppSettings();
            try {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return settings;
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> map = serializer.Deserialize<Dictionary<string, object>>(json);
                if (map == null) return settings;

                object allMon;
                if (map.TryGetValue("showOnAllMonitors", out allMon) && allMon != null)
                    settings.ShowOnAllMonitors = Convert.ToBoolean(allMon);

                object preferLoc;
                if (map.TryGetValue("preferExitLocation", out preferLoc) && preferLoc != null)
                    settings.PreferExitLocation = Convert.ToBoolean(preferLoc);
            } catch (Exception) { }
            return settings;
        }

        internal void Save()
        {
            SaveTo(DefaultPath());
        }

        internal void SaveTo(string path)
        {
            try {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var payload = new Dictionary<string, object> {
                    { "showOnAllMonitors", ShowOnAllMonitors },
                    { "preferExitLocation", PreferExitLocation }
                };
                string json = new JavaScriptSerializer().Serialize(payload);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            } catch (Exception) { }
        }
    }
}

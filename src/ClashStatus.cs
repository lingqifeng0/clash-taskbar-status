using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ClashTaskbarStatus
{
    internal enum ClashStatusKind
    {
        Stopped,
        Starting,
        Active,
        Standby,
        Direct,
        Error
    }

    internal sealed class MihomoConfigInfo
    {
        public bool Reachable;
        public string Mode = "";
        public int MixedPort;
        public bool TunEnabled;
        public string TunDevice = "";
    }

    internal sealed class ActiveProxyInfo
    {
        public string GroupName = "";
        public string NodeName = "";
    }

    internal sealed class GeoIpInfo
    {
        public bool Resolved;
        public string CountryCode = "";
        public string Country = "";
        public string City = "";
        public string DisplayLocation = "";
    }

    internal sealed class ClashRawSnapshot
    {
        public bool UiRunning = false;
        public bool CoreRunning = false;
        public bool ServiceRunning = false;

        public bool ApiReachable = false;
        public string Mode = "";
        public int MixedPort = 0;
        public bool TunEnabledInCore = false;
        public string TunDeviceName = "";

        public bool SystemProxyEnabled = false;
        public string SystemProxyServer = "";
        public string SystemProxyHost = "";
        public int SystemProxyPort = 0;
        public bool LocalProxyPortOpen = false;

        public bool TunAdapterUp = false;
        public string TunAdapterName = "";

        public int ConfiguredMixedPort = 0;
        public bool CoreStartingGrace = false;

        public string ActiveGroup = "";
        public string ActiveNode = "";

        public string ExitCountryCode = "";
        public string ExitCountryName = "";
        public string ExitCity = "";
        public long DownBytesPerSec = 0;
        public long UpBytesPerSec = 0;
        public bool HasTrafficSample = false;

        public bool PreferExitLocation = true;
    }

    internal sealed class ClashDisplayState
    {
        public ClashStatusKind Kind;
        public Color DotColor;
        public string FlagCountryCode = "";
        public string Line1 = "";
        public string Line2 = "";
        public string CompactText = "";
        public string StatusSummary = "";
        public string LocationSummary = "";
        public string MetricsSummary = "";
        public string TrayTooltip = "";

        internal bool SameVisualAs(ClashDisplayState other)
        {
            if (other == null) return false;
            return Kind == other.Kind &&
                DotColor.ToArgb() == other.DotColor.ToArgb() &&
                string.Equals(FlagCountryCode, other.FlagCountryCode, StringComparison.Ordinal) &&
                string.Equals(Line1, other.Line1, StringComparison.Ordinal) &&
                string.Equals(Line2, other.Line2, StringComparison.Ordinal) &&
                string.Equals(CompactText, other.CompactText, StringComparison.Ordinal);
        }
    }

    internal static class GeoLocationFormatter
    {
        private static readonly Dictionary<string, string> EnglishCountryByCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "US", "United States" }, { "CN", "China" }, { "JP", "Japan" }, { "HK", "Hong Kong" },
            { "TW", "Taiwan" }, { "SG", "Singapore" }, { "KR", "South Korea" }, { "GB", "United Kingdom" },
            { "UK", "United Kingdom" }, { "DE", "Germany" }, { "FR", "France" }, { "NL", "Netherlands" },
            { "CA", "Canada" }, { "AU", "Australia" }, { "RU", "Russia" }, { "IN", "India" },
            { "MY", "Malaysia" }, { "TH", "Thailand" }, { "VN", "Vietnam" }, { "PH", "Philippines" },
            { "ID", "Indonesia" }, { "TR", "Turkey" }, { "CH", "Switzerland" }, { "SE", "Sweden" },
            { "FI", "Finland" }, { "NO", "Norway" }, { "IE", "Ireland" }, { "IT", "Italy" },
            { "ES", "Spain" }, { "PL", "Poland" }, { "BR", "Brazil" }, { "AR", "Argentina" },
            { "MX", "Mexico" }, { "AE", "UAE" }, { "IL", "Israel" }, { "ZA", "South Africa" },
            { "NZ", "New Zealand" }, { "MO", "Macao" }, { "UA", "Ukraine" }, { "AT", "Austria" },
            { "BE", "Belgium" }, { "LU", "Luxembourg" }
        };

        internal static string NormalizeCountryName(string countryCode, string rawCountry)
        {
            string cc = (countryCode ?? "").Trim().ToUpperInvariant();
            string name = (rawCountry ?? "").Trim();

            if (!string.IsNullOrEmpty(cc)) {
                string canonical;
                if (EnglishCountryByCode.TryGetValue(cc, out canonical)) {
                    // Use clean canonical name when API returns verbose diplomatic forms or empty string.
                    if (string.IsNullOrEmpty(name) ||
                        name.IndexOf(" of ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("SAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Province", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Federation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Republic", StringComparison.OrdinalIgnoreCase) >= 0) {
                        return canonical;
                    }
                    return name;
                }
            }
            return !string.IsNullOrEmpty(name) ? name : cc;
        }

        internal static GeoIpInfo ParseGeoJson(string json)
        {
            GeoIpInfo info = new GeoIpInfo();
            if (string.IsNullOrWhiteSpace(json)) return info;
            try {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> map = serializer.Deserialize<Dictionary<string, object>>(json);
                if (map == null) return info;

                object successObj;
                if (map.TryGetValue("success", out successObj) && successObj is bool && !(bool)successObj)
                    return info;

                string status = ReadString(map, "status");
                if (!string.IsNullOrEmpty(status) && string.Equals(status, "fail", StringComparison.OrdinalIgnoreCase))
                    return info;

                string cc = ReadString(map, "country_code");
                if (string.IsNullOrEmpty(cc)) cc = ReadString(map, "countryCode");
                string country = ReadString(map, "country");
                string city = ReadString(map, "city");
                string normalized = NormalizeCountryName(cc, country);
                if (string.IsNullOrEmpty(normalized)) return info;

                info.Resolved = true;
                info.CountryCode = cc.ToUpperInvariant();
                info.Country = normalized;
                info.City = city;
                info.DisplayLocation = normalized;
            } catch (Exception) {
                return new GeoIpInfo();
            }
            return info;
        }

        private static string ReadString(Dictionary<string, object> map, string key)
        {
            object v;
            return map.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : "";
        }
    }

    internal static class ClashStatusEvaluator
    {
        internal static readonly Color GreenDot = Color.FromArgb(255, 34, 197, 94);
        internal static readonly Color AmberDot = Color.FromArgb(255, 245, 158, 11);
        internal static readonly Color BlueDot = Color.FromArgb(255, 96, 165, 250);
        internal static readonly Color RedDot = Color.FromArgb(255, 239, 68, 68);
        internal static readonly Color GrayDot = Color.FromArgb(255, 156, 163, 175);

        private static readonly string[] PreferredProxyGroups = {
            "PROXY", "Proxy", "节点选择", "🚀 节点选择", "🔰 节点选择", "代理", "默认代理", "国外流量", "Final", "Match"
        };

        internal static string FormatSpeed(long bytesPerSec)
        {
            if (bytesPerSec <= 0) return "0 B/s";
            if (bytesPerSec < 1024)
                return bytesPerSec.ToString(CultureInfo.InvariantCulture) + " B/s";
            double kb = bytesPerSec / 1024.0;
            if (kb < 100.0)
                return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB/s";
            if (kb < 1024.0)
                return Math.Round(kb).ToString("0", CultureInfo.InvariantCulture) + " KB/s";
            double mb = kb / 1024.0;
            if (mb < 100.0)
                return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB/s";
            if (mb < 1024.0)
                return Math.Round(mb).ToString("0", CultureInfo.InvariantCulture) + " MB/s";
            double gb = mb / 1024.0;
            return gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB/s";
        }

        internal static string FormatSpeedPair(long downBps, long upBps)
        {
            return "↓" + FormatSpeed(downBps) + "  ↑" + FormatSpeed(upBps);
        }

        internal static string ShortenLabel(string text, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string s = text.Trim();
            if (s.Length <= maxChars) return s;
            return s.Substring(0, Math.Max(1, maxChars - 1)) + "…";
        }

        internal static bool TryParseProxyEndpoint(string rawServer, out string host, out int port)
        {
            host = "";
            port = 0;
            if (string.IsNullOrWhiteSpace(rawServer)) return false;

            string trimmed = rawServer.Trim();
            string candidate = trimmed;

            if (trimmed.IndexOf('=') >= 0) {
                string[] entries = trimmed.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                string fallback = null;
                foreach (string entry in entries) {
                    int eq = entry.IndexOf('=');
                    if (eq <= 0 || eq >= entry.Length - 1) continue;
                    string proto = entry.Substring(0, eq).Trim().ToLowerInvariant();
                    string value = entry.Substring(eq + 1).Trim();
                    if (proto == "http" || proto == "https") {
                        candidate = value;
                        fallback = value;
                        break;
                    }
                    if (fallback == null) fallback = value;
                }
                if (fallback != null) candidate = fallback;
            }

            if (candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring(7);
            else if (candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring(8);
            else if (candidate.StartsWith("socks5://", StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring(9);
            else if (candidate.StartsWith("socks://", StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring(8);

            int slash = candidate.IndexOf('/');
            if (slash >= 0) candidate = candidate.Substring(0, slash);

            if (candidate.StartsWith("[", StringComparison.Ordinal)) {
                int close = candidate.IndexOf(']');
                if (close <= 1 || close + 2 > candidate.Length || candidate[close + 1] != ':') return false;
                string h = candidate.Substring(1, close - 1).Trim();
                int p;
                if (!int.TryParse(candidate.Substring(close + 2).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out p)) return false;
                if (p <= 0 || p > 65535) return false;
                host = h;
                port = p;
                return true;
            }

            int colon = candidate.LastIndexOf(':');
            if (colon <= 0 || colon >= candidate.Length - 1) return false;
            string parsedHost = candidate.Substring(0, colon).Trim();
            int parsedPort;
            if (!int.TryParse(candidate.Substring(colon + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedPort)) return false;
            if (string.IsNullOrEmpty(parsedHost) || parsedPort <= 0 || parsedPort > 65535) return false;

            host = parsedHost;
            port = parsedPort;
            return true;
        }

        internal static bool IsLoopbackHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            string h = host.Trim().ToLowerInvariant();
            return h == "127.0.0.1" || h == "localhost" || h == "::1" || h == "0.0.0.0";
        }

        internal static bool IsClashProxyPort(ClashRawSnapshot s)
        {
            if (!s.SystemProxyEnabled || !IsLoopbackHost(s.SystemProxyHost) || s.SystemProxyPort <= 0)
                return false;
            if (s.MixedPort > 0 && s.SystemProxyPort == s.MixedPort)
                return true;
            if (s.ConfiguredMixedPort > 0 && s.SystemProxyPort == s.ConfiguredMixedPort)
                return true;
            return s.SystemProxyPort == 7897 || s.SystemProxyPort == 7890;
        }

        internal static bool IsClashTunAdapter(string adapterName, string adapterDescription, string expectedDevice)
        {
            string name = (adapterName ?? "").Trim();
            string desc = (adapterDescription ?? "").Trim();

            if (!string.IsNullOrWhiteSpace(expectedDevice)) {
                string expected = expectedDevice.Trim();
                if (string.Equals(name, expected, StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(desc, expected, StringComparison.OrdinalIgnoreCase)) return true;
                if (desc.StartsWith(expected + " ", StringComparison.OrdinalIgnoreCase)) return true;
            }

            if (string.Equals(name, "Meta", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Mihomo", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Clash", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Clash Verge", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "ClashMeta", StringComparison.OrdinalIgnoreCase))
                return true;

            if (desc.IndexOf("Meta Tunnel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("Mihomo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("Clash", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return false;
        }

        internal static string ExtractHttpBodyBytes(byte[] raw)
        {
            if (raw == null || raw.Length == 0) return "";
            int sep = FindBytes(raw, 0, new byte[] { 13, 10, 13, 10 });
            int bodyStart = 0;
            string headers = "";
            if (sep >= 0) {
                headers = Encoding.ASCII.GetString(raw, 0, sep);
                bodyStart = sep + 4;
            } else {
                sep = FindBytes(raw, 0, new byte[] { 10, 10 });
                if (sep >= 0) {
                    headers = Encoding.ASCII.GetString(raw, 0, sep);
                    bodyStart = sep + 2;
                }
            }

            if (headers.IndexOf("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase) >= 0) {
                byte[] decoded = DecodeChunkedBytes(raw, bodyStart);
                return Encoding.UTF8.GetString(decoded).Trim();
            }

            return Encoding.UTF8.GetString(raw, bodyStart, raw.Length - bodyStart).Trim();
        }

        internal static string ExtractHttpBody(string httpResponse)
        {
            if (string.IsNullOrEmpty(httpResponse)) return "";
            return ExtractHttpBodyBytes(Encoding.UTF8.GetBytes(httpResponse));
        }

        private static byte[] DecodeChunkedBytes(byte[] raw, int start)
        {
            using (MemoryStream output = new MemoryStream()) {
                int pos = start;
                byte[] crlf = { 13, 10 };
                while (pos < raw.Length) {
                    int lineEnd = FindBytes(raw, pos, crlf);
                    if (lineEnd < 0) break;
                    string sizeLine = Encoding.ASCII.GetString(raw, pos, lineEnd - pos).Trim();
                    int semi = sizeLine.IndexOf(';');
                    if (semi >= 0) sizeLine = sizeLine.Substring(0, semi).Trim();
                    int chunkLen;
                    if (!int.TryParse(sizeLine, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chunkLen) || chunkLen <= 0)
                        break;
                    int dataStart = lineEnd + 2;
                    int available = raw.Length - dataStart;
                    if (available <= 0) break;
                    int take = Math.Min(chunkLen, available);
                    output.Write(raw, dataStart, take);
                    pos = dataStart + take;
                    if (pos + 1 < raw.Length && raw[pos] == 13 && raw[pos + 1] == 10)
                        pos += 2;
                }
                return output.ToArray();
            }
        }

        private static int FindBytes(byte[] haystack, int start, byte[] needle)
        {
            int limit = haystack.Length - needle.Length;
            for (int i = start; i <= limit; i++) {
                bool match = true;
                for (int j = 0; j < needle.Length; j++) {
                    if (haystack[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return i;
            }
            return -1;
        }

        internal static MihomoConfigInfo ParseMihomoConfigsJson(string json)
        {
            MihomoConfigInfo info = new MihomoConfigInfo();
            if (string.IsNullOrWhiteSpace(json)) return info;
            try {
                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return info;

                info.Reachable = true;
                info.Mode = ReadString(root, "mode").Trim().ToLowerInvariant();

                int mixedPort = ReadInt(root, "mixed-port");
                if (mixedPort <= 0) mixedPort = ReadInt(root, "port");
                if (mixedPort <= 0) mixedPort = ReadInt(root, "socks-port");
                info.MixedPort = mixedPort;

                object tunObj;
                if (root.TryGetValue("tun", out tunObj)) {
                    Dictionary<string, object> tun = tunObj as Dictionary<string, object>;
                    if (tun != null) {
                        info.TunEnabled = ReadBool(tun, "enable");
                        info.TunDevice = ReadString(tun, "device").Trim();
                    }
                }
            } catch (Exception) {
                return new MihomoConfigInfo();
            }
            return info;
        }

        internal static ActiveProxyInfo ParseActiveProxyFromProxiesJson(string json, string mode)
        {
            ActiveProxyInfo info = new ActiveProxyInfo();
            if (string.IsNullOrWhiteSpace(json)) return info;
            try {
                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return info;
                object proxiesObj;
                if (!root.TryGetValue("proxies", out proxiesObj)) return info;
                Dictionary<string, object> proxies = proxiesObj as Dictionary<string, object>;
                if (proxies == null || proxies.Count == 0) return info;

                string m = (mode ?? "").Trim().ToLowerInvariant();
                string startGroup = null;

                if (m == "global") {
                    if (proxies.ContainsKey("GLOBAL")) startGroup = "GLOBAL";
                } else {
                    foreach (string preferred in PreferredProxyGroups) {
                        if (proxies.ContainsKey(preferred) && IsSelectorGroup(proxies[preferred] as Dictionary<string, object>)) {
                            string now = ReadString(proxies[preferred] as Dictionary<string, object>, "now");
                            if (!IsBuiltInSpecial(now)) {
                                startGroup = preferred;
                                break;
                            }
                        }
                    }

                    if (startGroup == null) {
                        foreach (KeyValuePair<string, object> kv in proxies) {
                            if (string.Equals(kv.Key, "GLOBAL", StringComparison.OrdinalIgnoreCase)) continue;
                            Dictionary<string, object> group = kv.Value as Dictionary<string, object>;
                            if (!IsSelectorGroup(group)) continue;
                            string leaf = ResolveLeafNode(proxies, kv.Key);
                            if (!string.IsNullOrEmpty(leaf) && !IsBuiltInSpecial(leaf)) {
                                startGroup = kv.Key;
                                break;
                            }
                        }
                    }

                    if (startGroup == null && proxies.ContainsKey("GLOBAL"))
                        startGroup = "GLOBAL";
                }

                if (string.IsNullOrEmpty(startGroup)) return info;

                string resolvedNode = ResolveLeafNode(proxies, startGroup);
                if (string.IsNullOrEmpty(resolvedNode)) return info;

                info.GroupName = startGroup;
                info.NodeName = resolvedNode;
            } catch (Exception) {
                return new ActiveProxyInfo();
            }
            return info;
        }

        internal static bool TryParseTrafficLine(string jsonLine, out long upBps, out long downBps)
        {
            upBps = 0;
            downBps = 0;
            if (string.IsNullOrWhiteSpace(jsonLine)) return false;
            string s = jsonLine.Trim();
            if (!s.StartsWith("{", StringComparison.Ordinal)) return false;
            try {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(s);
                if (root == null || (!root.ContainsKey("up") && !root.ContainsKey("down"))) return false;
                upBps = ReadLong(root, "up");
                downBps = ReadLong(root, "down");
                if (upBps < 0) upBps = 0;
                if (downBps < 0) downBps = 0;
                return true;
            } catch (Exception) {
                return false;
            }
        }

        private static bool IsSelectorGroup(Dictionary<string, object> entry)
        {
            if (entry == null) return false;
            string type = ReadString(entry, "type");
            return string.Equals(type, "Selector", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "URLTest", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "Fallback", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "LoadBalance", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsBuiltInSpecial(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string n = name.Trim().ToUpperInvariant();
            return n == "DIRECT" || n == "REJECT" || n == "REJECT-DROP" || n == "PASS" || n == "COMPATIBLE";
        }

        private static string ResolveLeafNode(Dictionary<string, object> proxies, string startKey)
        {
            string current = startKey;
            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int depth = 0; depth < 10; depth++) {
                if (!visited.Add(current)) break;
                object obj;
                if (!proxies.TryGetValue(current, out obj)) break;
                Dictionary<string, object> entry = obj as Dictionary<string, object>;
                if (entry == null) break;
                string now = ReadString(entry, "now");
                if (string.IsNullOrEmpty(now)) return current;
                current = now;
            }
            return current;
        }

        internal static ClashDisplayState Evaluate(ClashRawSnapshot s)
        {
            if (s == null) s = new ClashRawSnapshot();

            bool sysProxyMatchesClash = IsClashProxyPort(s);
            string mode = (s.Mode ?? "").Trim().ToLowerInvariant();
            bool isGlobal = mode == "global";
            bool isDirect = mode == "direct";

            if (s.ApiReachable) {
                bool tunActive = s.TunEnabledInCore && (s.TunAdapterUp || string.IsNullOrEmpty(s.TunDeviceName));
                bool sysProxyActive = sysProxyMatchesClash;

                if (isDirect) {
                    string line1 = !string.IsNullOrWhiteSpace(s.ExitCountryName)
                        ? ShortenLabel(s.ExitCountryName, 16)
                        : "Clash 直连中";
                    return BuildNonActiveState(
                        s,
                        ClashStatusKind.Direct,
                        AmberDot,
                        s.ExitCountryCode,
                        line1,
                        "直连模式",
                        string.IsNullOrEmpty(s.ExitCountryCode) ? "直连" : s.ExitCountryCode,
                        BuildStatusSummary(s, "直连模式", sysProxyActive, tunActive));
                }

                if (sysProxyActive || tunActive) {
                    return BuildActiveState(s, isGlobal, sysProxyActive, tunActive);
                }

                string standbyLine1 = !string.IsNullOrWhiteSpace(s.ExitCountryName)
                    ? ShortenLabel(s.ExitCountryName, 16)
                    : "Clash 待机";
                return BuildNonActiveState(
                    s,
                    ClashStatusKind.Standby,
                    AmberDot,
                    s.ExitCountryCode,
                    standbyLine1,
                    "代理未开启",
                    string.IsNullOrEmpty(s.ExitCountryCode) ? "待机" : s.ExitCountryCode,
                    BuildStatusSummary(s, isGlobal ? "全局模式" : "规则模式", false, false));
            }

            if (s.CoreRunning) {
                bool sysProxyLive = sysProxyMatchesClash && s.LocalProxyPortOpen;
                bool tunLive = s.TunAdapterUp;
                if (sysProxyLive || tunLive) {
                    return BuildActiveState(s, false, sysProxyLive, tunLive);
                }

                if (s.CoreStartingGrace) {
                    return BuildNonActiveState(
                        s,
                        ClashStatusKind.Starting,
                        BlueDot,
                        "",
                        "Clash 启动中",
                        "连接内核中",
                        "启动中",
                        "Clash 内核进程已启动，正在等待接口就绪");
                }

                string standbyCore = !string.IsNullOrWhiteSpace(s.ExitCountryName)
                    ? ShortenLabel(s.ExitCountryName, 16)
                    : "Clash 待机";
                return BuildNonActiveState(
                    s,
                    ClashStatusKind.Standby,
                    AmberDot,
                    s.ExitCountryCode,
                    standbyCore,
                    "代理未开启",
                    string.IsNullOrEmpty(s.ExitCountryCode) ? "待机" : s.ExitCountryCode,
                    "Clash 内核运行中，但未检测到系统代理或 TUN");
            }

            if (s.UiRunning) {
                if (s.CoreStartingGrace) {
                    return BuildNonActiveState(
                        s,
                        ClashStatusKind.Starting,
                        BlueDot,
                        "",
                        "Clash 启动中",
                        "连接内核中",
                        "启动中",
                        "Clash Verge 已启动，正在等待内核就绪");
                }

                if (sysProxyMatchesClash && !s.LocalProxyPortOpen) {
                    return BuildNonActiveState(
                        s,
                        ClashStatusKind.Error,
                        RedDot,
                        "",
                        "Clash 异常",
                        "代理端口不可用",
                        "异常",
                        string.Format(CultureInfo.InvariantCulture, "系统代理指向 {0}:{1}，但内核未运行", s.SystemProxyHost, s.SystemProxyPort));
                }

                return BuildNonActiveState(
                    s,
                    ClashStatusKind.Error,
                    RedDot,
                    "",
                    "Clash 异常",
                    "内核未运行",
                    "异常",
                    "Clash Verge 界面运行中，但未检测到 verge-mihomo 内核");
            }

            if (sysProxyMatchesClash && !s.LocalProxyPortOpen) {
                return BuildNonActiveState(
                    s,
                    ClashStatusKind.Error,
                    RedDot,
                    "",
                    "Clash 异常",
                    "代理端口不可用",
                    "异常",
                    string.Format(CultureInfo.InvariantCulture, "Clash 未运行，但系统代理仍指向 {0}:{1}", s.SystemProxyHost, s.SystemProxyPort));
            }

            string stoppedLine1 = !string.IsNullOrWhiteSpace(s.ExitCountryName)
                ? ShortenLabel(s.ExitCountryName, 16)
                : "Clash 未开启";
            return BuildNonActiveState(
                s,
                ClashStatusKind.Stopped,
                GrayDot,
                s.ExitCountryCode,
                stoppedLine1,
                "直连网络",
                string.IsNullOrEmpty(s.ExitCountryCode) ? "未开启" : s.ExitCountryCode,
                "Clash Verge 未运行，当前为直连网络");
        }

        private static ClashDisplayState BuildActiveState(ClashRawSnapshot s, bool isGlobal, bool sysProxy, bool tun)
        {
            string primaryLabel;
            if (s.PreferExitLocation && !string.IsNullOrWhiteSpace(s.ExitCountryName)) {
                primaryLabel = ShortenLabel(s.ExitCountryName, 16);
            } else if (!string.IsNullOrWhiteSpace(s.ActiveNode)) {
                primaryLabel = ShortenLabel(s.ActiveNode, 18);
            } else if (!string.IsNullOrWhiteSpace(s.ExitCountryName)) {
                primaryLabel = ShortenLabel(s.ExitCountryName, 16);
            } else {
                primaryLabel = "Clash 已开启";
            }

            if (isGlobal) primaryLabel = primaryLabel + " · 全局";

            string line2 = s.HasTrafficSample
                ? FormatSpeedPair(s.DownBytesPerSec, s.UpBytesPerSec)
                : (sysProxy && tun ? "系统代理 · TUN" : (sysProxy ? "系统代理" : "TUN 接管"));

            string compact = !string.IsNullOrWhiteSpace(s.ExitCountryCode)
                ? s.ExitCountryCode
                : (!string.IsNullOrWhiteSpace(s.ActiveNode) ? ShortenLabel(s.ActiveNode, 7) : "已开启");

            string statusSummary = BuildStatusSummary(s, isGlobal ? "全局模式" : "规则模式", sysProxy, tun);
            string locSummary = BuildLocationSummary(s);
            string metricsSummary = "网速：" + FormatSpeedPair(s.DownBytesPerSec, s.UpBytesPerSec);

            string tip = primaryLabel + "\n" + line2;
            if (tip.Length > 63) tip = tip.Substring(0, 63);

            return new ClashDisplayState {
                Kind = ClashStatusKind.Active,
                DotColor = GreenDot,
                FlagCountryCode = s.ExitCountryCode ?? "",
                Line1 = primaryLabel,
                Line2 = line2,
                CompactText = compact,
                StatusSummary = "已开启 · " + statusSummary,
                LocationSummary = locSummary,
                MetricsSummary = metricsSummary,
                TrayTooltip = tip
            };
        }

        private static ClashDisplayState BuildNonActiveState(
            ClashRawSnapshot s,
            ClashStatusKind kind,
            Color dot,
            string flagCode,
            string line1,
            string line2,
            string compact,
            string detail)
        {
            string tooltip = "Clash 任务栏状态\n" + line1 + "（" + line2 + "）";
            if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
            string locSummary = !string.IsNullOrWhiteSpace(s.ExitCountryName)
                ? BuildLocationSummary(s)
                : detail;
            return new ClashDisplayState {
                Kind = kind,
                DotColor = dot,
                FlagCountryCode = flagCode ?? "",
                Line1 = line1,
                Line2 = line2,
                CompactText = compact,
                StatusSummary = (kind == ClashStatusKind.Error ? line1 : (kind == ClashStatusKind.Starting ? line1 : line2)) + " · " + detail,
                LocationSummary = locSummary,
                MetricsSummary = "网速：↓0 B/s  ↑0 B/s",
                TrayTooltip = tooltip
            };
        }

        private static string BuildLocationSummary(ClashRawSnapshot s)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(s.ExitCountryName)) {
                string loc = s.ExitCountryName;
                if (!string.IsNullOrWhiteSpace(s.ExitCity) &&
                    !string.Equals(s.ExitCity, s.ExitCountryName, StringComparison.OrdinalIgnoreCase)) {
                    loc += " (" + s.ExitCity + ")";
                }
                parts.Add("IP 位置：" + loc);
            } else {
                parts.Add("IP 位置：检测中");
            }
            if (!string.IsNullOrWhiteSpace(s.ActiveNode))
                parts.Add("节点：" + s.ActiveNode);
            return string.Join(" | ", parts.ToArray());
        }

        private static string BuildStatusSummary(ClashRawSnapshot s, string modeLabel, bool sysProxy, bool tun)
        {
            List<string> parts = new List<string>();
            parts.Add(modeLabel);
            if (sysProxy) parts.Add("系统代理:" + s.SystemProxyPort.ToString(CultureInfo.InvariantCulture));
            if (tun) parts.Add("TUN:" + (string.IsNullOrEmpty(s.TunAdapterName) ? (string.IsNullOrEmpty(s.TunDeviceName) ? "已启用" : s.TunDeviceName) : s.TunAdapterName));
            if (!sysProxy && !tun) parts.Add("未启用系统代理或 TUN");
            return string.Join(" | ", parts.ToArray());
        }

        private static string ReadString(Dictionary<string, object> map, string key)
        {
            object val;
            return map.TryGetValue(key, out val) && val != null ? Convert.ToString(val, CultureInfo.InvariantCulture) : "";
        }

        private static int ReadInt(Dictionary<string, object> map, string key)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null) return 0;
            try { return Convert.ToInt32(val, CultureInfo.InvariantCulture); }
            catch (Exception) { return 0; }
        }

        private static long ReadLong(Dictionary<string, object> map, string key)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null) return 0;
            try { return Convert.ToInt64(val, CultureInfo.InvariantCulture); }
            catch (Exception) { return 0; }
        }

        private static bool ReadBool(Dictionary<string, object> map, string key)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null) return false;
            try { return Convert.ToBoolean(val, CultureInfo.InvariantCulture); }
            catch (Exception) { return false; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ClashTaskbarStatus
{
    internal sealed class TrafficStreamWorker : IDisposable
    {
        private readonly object sync = new object();
        private readonly Action onUpdated;
        private Thread thread;
        private NamedPipeClientStream activePipe;
        private volatile bool stopping;

        private long upBps;
        private long downBps;
        private DateTime lastSampleUtc = DateTime.MinValue;

        internal TrafficStreamWorker(Action onTrafficUpdated)
        {
            onUpdated = onTrafficUpdated;
        }

        internal void Start()
        {
            if (thread != null) return;
            thread = new Thread(RunLoop) { IsBackground = true, Name = "ClashTrafficStream" };
            thread.Start();
        }

        internal void ReadLatest(out long down, out long up, out bool hasSample)
        {
            lock (sync) {
                bool fresh = lastSampleUtc != DateTime.MinValue && (DateTime.UtcNow - lastSampleUtc).TotalSeconds <= 4.0;
                if (fresh) {
                    down = downBps;
                    up = upBps;
                    hasSample = true;
                } else {
                    down = 0;
                    up = 0;
                    hasSample = false;
                }
            }
        }

        private void ClearSample()
        {
            bool changed;
            lock (sync) {
                changed = lastSampleUtc != DateTime.MinValue;
                upBps = 0;
                downBps = 0;
                lastSampleUtc = DateTime.MinValue;
            }
            if (changed && onUpdated != null) onUpdated();
        }

        private void RunLoop()
        {
            while (!stopping) {
                string pipeName = ClashProbe.FindMihomoPipeName();
                if (string.IsNullOrEmpty(pipeName)) {
                    ClearSample();
                    SleepInterruptible(1500);
                    continue;
                }

                NamedPipeClientStream pipe = null;
                try {
                    pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);
                    lock (sync) { activePipe = pipe; }
                    pipe.Connect(1000);

                    byte[] req = Encoding.ASCII.GetBytes("GET /traffic HTTP/1.1\r\nHost: localhost\r\n\r\n");
                    pipe.Write(req, 0, req.Length);
                    pipe.Flush();

                    using (StreamReader reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true)) {
                        while (!stopping) {
                            string line = reader.ReadLine();
                            if (line == null) break;
                            long up, down;
                            if (ClashStatusEvaluator.TryParseTrafficLine(line, out up, out down)) {
                                lock (sync) {
                                    upBps = up;
                                    downBps = down;
                                    lastSampleUtc = DateTime.UtcNow;
                                }
                                if (onUpdated != null) onUpdated();
                            }
                        }
                    }
                } catch (Exception) {
                } finally {
                    lock (sync) {
                        if (ReferenceEquals(activePipe, pipe)) activePipe = null;
                    }
                    if (pipe != null) {
                        try { pipe.Dispose(); } catch (Exception) { }
                    }
                }

                ClearSample();
                SleepInterruptible(1500);
            }
        }

        private void SleepInterruptible(int ms)
        {
            int slept = 0;
            while (!stopping && slept < ms) {
                int step = Math.Min(150, ms - slept);
                Thread.Sleep(step);
                slept += step;
            }
        }

        public void Dispose()
        {
            stopping = true;
            NamedPipeClientStream pipe;
            lock (sync) { pipe = activePipe; }
            if (pipe != null) {
                try { pipe.Dispose(); } catch (Exception) { }
            }
        }
    }

    internal sealed class ClashProbe : IDisposable
    {
        private const string InternetSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        private readonly object metricsSync = new object();
        private readonly Action onAsyncMetricsUpdated;
        private readonly TrafficStreamWorker trafficWorker;

        private DateTime firstProcessSeenUtc = DateTime.MinValue;
        private int cachedConfiguredPort;
        private DateTime lastConfigReadUtc = DateTime.MinValue;

        private string cachedGeoKey = "";
        private string cachedCountryCode = "";
        private string cachedCountryName = "";
        private string cachedCity = "";
        private DateTime lastGeoCheckUtc = DateTime.MinValue;
        private DateTime nextGeoRetryUtc = DateTime.MinValue;
        private int geoProbeRunning;

        private volatile bool disposed;

        internal ClashProbe(Action onMetricsUpdated = null, Action onTrafficUpdated = null, bool enableTrafficStream = false)
        {
            onAsyncMetricsUpdated = onMetricsUpdated;
            if (enableTrafficStream) {
                trafficWorker = new TrafficStreamWorker(onTrafficUpdated ?? onMetricsUpdated);
                trafficWorker.Start();
            }
        }

        internal void ReadLiveTraffic(out long down, out long up, out bool hasSample)
        {
            if (trafficWorker == null) {
                down = 0;
                up = 0;
                hasSample = false;
                return;
            }
            trafficWorker.ReadLatest(out down, out up, out hasSample);
        }

        internal ClashRawSnapshot Probe(bool preferExitLocation = true, bool forceRefreshLocation = false)
        {
            ClashRawSnapshot snapshot = ProbeCoreSnapshot(preferExitLocation);

            bool deadClashProxy = IsDeadClashProxy(snapshot);
            if (!deadClashProxy) {
                ApplyCachedGeo(snapshot, forceRefreshLocation);
            } else {
                ResetGeoCache();
            }

            bool proxyActive = IsProxyActive(snapshot);
            if (trafficWorker != null && proxyActive) {
                long down, up;
                bool hasSample;
                trafficWorker.ReadLatest(out down, out up, out hasSample);
                snapshot.DownBytesPerSec = down;
                snapshot.UpBytesPerSec = up;
                snapshot.HasTrafficSample = hasSample;
            }

            return snapshot;
        }

        internal ClashRawSnapshot ProbeSyncWithMetrics(bool preferExitLocation = true)
        {
            ClashRawSnapshot snapshot = ProbeCoreSnapshot(preferExitLocation);

            if (!IsDeadClashProxy(snapshot)) {
                bool useSysProxy = snapshot.SystemProxyEnabled && !string.IsNullOrEmpty(snapshot.SystemProxyHost) && snapshot.SystemProxyPort > 0;
                GeoIpInfo geo = QueryRealRouteGeoIp(useSysProxy, snapshot.SystemProxyHost, snapshot.SystemProxyPort);
                if (geo.Resolved) {
                    snapshot.ExitCountryCode = geo.CountryCode;
                    snapshot.ExitCountryName = geo.Country;
                    snapshot.ExitCity = geo.City;
                }
            }

            if (IsProxyActive(snapshot)) {
                string pipeName = FindMihomoPipeName();
                if (!string.IsNullOrEmpty(pipeName)) {
                    long down, up;
                    if (QuerySingleTrafficSample(pipeName, 2000, out down, out up)) {
                        snapshot.DownBytesPerSec = down;
                        snapshot.UpBytesPerSec = up;
                        snapshot.HasTrafficSample = true;
                    }
                }
            }

            return snapshot;
        }

        private ClashRawSnapshot ProbeCoreSnapshot(bool preferExitLocation)
        {
            ClashRawSnapshot snapshot = new ClashRawSnapshot { PreferExitLocation = preferExitLocation };
            ProbeProcesses(snapshot);
            ProbeConfiguredPort(snapshot);

            string pipeName = FindMihomoPipeName();
            if (!string.IsNullOrEmpty(pipeName)) {
                ProbeMihomoConfigs(pipeName, snapshot);
                if (snapshot.ApiReachable)
                    ProbeMihomoProxies(pipeName, snapshot);
            }

            ProbeSystemProxy(snapshot);
            ProbeTunAdapter(snapshot);

            if ((snapshot.UiRunning || snapshot.CoreRunning) && !snapshot.ApiReachable) {
                if (firstProcessSeenUtc == DateTime.MinValue) firstProcessSeenUtc = DateTime.UtcNow;
                snapshot.CoreStartingGrace = (DateTime.UtcNow - firstProcessSeenUtc).TotalSeconds < 12.0;
            } else {
                firstProcessSeenUtc = DateTime.MinValue;
                snapshot.CoreStartingGrace = false;
            }

            if (snapshot.SystemProxyEnabled && ClashStatusEvaluator.IsLoopbackHost(snapshot.SystemProxyHost) && snapshot.SystemProxyPort > 0) {
                if (snapshot.ApiReachable && snapshot.MixedPort == snapshot.SystemProxyPort)
                    snapshot.LocalProxyPortOpen = true;
                else
                    snapshot.LocalProxyPortOpen = IsLoopbackPortListening(snapshot.SystemProxyPort, 180);
            }

            return snapshot;
        }

        private static bool IsProxyActive(ClashRawSnapshot s)
        {
            if (s.ApiReachable) {
                if (string.Equals(s.Mode, "direct", StringComparison.OrdinalIgnoreCase)) return false;
                bool sysProxy = ClashStatusEvaluator.IsClashProxyPort(s);
                bool tun = s.TunEnabledInCore && (s.TunAdapterUp || string.IsNullOrEmpty(s.TunDeviceName));
                return sysProxy || tun;
            }
            if (s.CoreRunning) {
                bool sysProxyLive = ClashStatusEvaluator.IsClashProxyPort(s) && s.LocalProxyPortOpen;
                return sysProxyLive || s.TunAdapterUp;
            }
            return false;
        }

        private static bool IsDeadClashProxy(ClashRawSnapshot s)
        {
            return !s.ApiReachable && ClashStatusEvaluator.IsClashProxyPort(s) && !s.LocalProxyPortOpen;
        }

        private static string BuildGeoCacheKey(ClashRawSnapshot s)
        {
            return string.Join("|", new[] {
                s.SystemProxyEnabled ? "1" : "0",
                s.SystemProxyServer ?? "",
                s.TunEnabledInCore ? "1" : "0",
                s.TunAdapterUp ? "1" : "0",
                s.Mode ?? "",
                s.ActiveNode ?? "",
                s.ApiReachable ? "1" : "0"
            });
        }

        private void ApplyCachedGeo(ClashRawSnapshot snapshot, bool forceRefresh)
        {
            string geoKey = BuildGeoCacheKey(snapshot);
            bool useSysProxy = snapshot.SystemProxyEnabled && !string.IsNullOrEmpty(snapshot.SystemProxyHost) && snapshot.SystemProxyPort > 0;
            string proxyHost = snapshot.SystemProxyHost;
            int proxyPort = snapshot.SystemProxyPort;

            bool needRefresh;
            lock (metricsSync) {
                if (!string.Equals(cachedGeoKey, geoKey, StringComparison.Ordinal)) {
                    cachedGeoKey = geoKey;
                    cachedCountryCode = "";
                    cachedCountryName = "";
                    cachedCity = "";
                    lastGeoCheckUtc = DateTime.MinValue;
                    nextGeoRetryUtc = DateTime.MinValue;
                }

                snapshot.ExitCountryCode = cachedCountryCode;
                snapshot.ExitCountryName = cachedCountryName;
                snapshot.ExitCity = cachedCity;

                DateTime now = DateTime.UtcNow;
                // Auto-refresh every 120s (matching Clash Verge's IP Info card) and immediately on any route change.
                bool expired = lastGeoCheckUtc == DateTime.MinValue || (now - lastGeoCheckUtc).TotalSeconds >= 120.0;
                bool retryAllowed = now >= nextGeoRetryUtc;
                needRefresh = forceRefresh || (expired && retryAllowed);
            }

            if (needRefresh && !disposed)
                StartGeoProbeAsync(geoKey, useSysProxy, proxyHost, proxyPort);
        }

        private void StartGeoProbeAsync(string geoKey, bool useSysProxy, string proxyHost, int proxyPort)
        {
            if (disposed) return;
            if (Interlocked.CompareExchange(ref geoProbeRunning, 1, 0) != 0) return;

            Thread t = new Thread(delegate() {
                try {
                    GeoIpInfo geo = QueryRealRouteGeoIp(useSysProxy, proxyHost, proxyPort);
                    bool updated = false;
                    lock (metricsSync) {
                        if (string.Equals(cachedGeoKey, geoKey, StringComparison.Ordinal)) {
                            if (geo.Resolved) {
                                cachedCountryCode = geo.CountryCode;
                                cachedCountryName = geo.Country;
                                cachedCity = geo.City;
                                lastGeoCheckUtc = DateTime.UtcNow;
                                nextGeoRetryUtc = DateTime.UtcNow.AddSeconds(120);
                                updated = true;
                            } else {
                                nextGeoRetryUtc = DateTime.UtcNow.AddSeconds(15);
                            }
                        }
                    }
                    if (updated && !disposed && onAsyncMetricsUpdated != null) onAsyncMetricsUpdated();
                } catch (Exception) {
                    lock (metricsSync) { nextGeoRetryUtc = DateTime.UtcNow.AddSeconds(15); }
                } finally {
                    Interlocked.Exchange(ref geoProbeRunning, 0);
                }
            }) { IsBackground = true, Name = "ClashGeoProbe" };
            t.Start();
        }

        private void ResetGeoCache()
        {
            lock (metricsSync) {
                cachedGeoKey = "";
                cachedCountryCode = "";
                cachedCountryName = "";
                cachedCity = "";
                lastGeoCheckUtc = DateTime.MinValue;
                nextGeoRetryUtc = DateTime.MinValue;
            }
        }

        private static void ProbeProcesses(ClashRawSnapshot snapshot)
        {
            try {
                Process[] all = Process.GetProcesses();
                foreach (Process p in all) {
                    try {
                        string name = (p.ProcessName ?? "").Trim();
                        if (string.Equals(name, "clash-verge", StringComparison.OrdinalIgnoreCase)) {
                            snapshot.UiRunning = true;
                        } else if (string.Equals(name, "clash-verge-service", StringComparison.OrdinalIgnoreCase)) {
                            snapshot.ServiceRunning = true;
                        } else if (string.Equals(name, "verge-mihomo", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "mihomo", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "clash-meta", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "clash", StringComparison.OrdinalIgnoreCase)) {
                            snapshot.CoreRunning = true;
                        }
                    } catch (Exception) {
                    } finally {
                        p.Dispose();
                    }
                }
            } catch (Exception) { }
        }

        private void ProbeConfiguredPort(ClashRawSnapshot snapshot)
        {
            if ((DateTime.UtcNow - lastConfigReadUtc).TotalSeconds < 30 && cachedConfiguredPort > 0) {
                snapshot.ConfiguredMixedPort = cachedConfiguredPort;
                return;
            }
            lastConfigReadUtc = DateTime.UtcNow;
            try {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData)) return;
                string vergeYaml = Path.Combine(appData, @"io.github.clash-verge-rev.clash-verge-rev\verge.yaml");
                if (!File.Exists(vergeYaml)) return;
                string content = File.ReadAllText(vergeYaml, Encoding.UTF8);
                Match m = Regex.Match(content, @"(?m)^\s*verge_mixed_port\s*:\s*(\d+)\s*$");
                int port;
                if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out port) && port > 0 && port <= 65535) {
                    cachedConfiguredPort = port;
                    snapshot.ConfiguredMixedPort = port;
                }
            } catch (Exception) { }
        }

        private static void ProbeMihomoConfigs(string pipeName, ClashRawSnapshot snapshot)
        {
            byte[] raw = QueryNamedPipeHttpBytes(pipeName, "/configs", 250, 600, 256 * 1024);
            if (raw == null || raw.Length == 0) return;

            string body = ClashStatusEvaluator.ExtractHttpBodyBytes(raw);
            MihomoConfigInfo cfg = ClashStatusEvaluator.ParseMihomoConfigsJson(body);
            if (!cfg.Reachable) return;

            snapshot.ApiReachable = true;
            snapshot.Mode = cfg.Mode;
            snapshot.MixedPort = cfg.MixedPort;
            snapshot.TunEnabledInCore = cfg.TunEnabled;
            snapshot.TunDeviceName = cfg.TunDevice;
        }

        private static void ProbeMihomoProxies(string pipeName, ClashRawSnapshot snapshot)
        {
            byte[] raw = QueryNamedPipeHttpBytes(pipeName, "/proxies", 250, 1200, 4 * 1024 * 1024);
            if (raw == null || raw.Length == 0) return;

            string body = ClashStatusEvaluator.ExtractHttpBodyBytes(raw);
            ActiveProxyInfo active = ClashStatusEvaluator.ParseActiveProxyFromProxiesJson(body, snapshot.Mode);
            if (string.IsNullOrEmpty(active.NodeName)) return;

            snapshot.ActiveGroup = active.GroupName;
            snapshot.ActiveNode = active.NodeName;
        }

        private static bool QuerySingleTrafficSample(string pipeName, int timeoutMs, out long downBps, out long upBps)
        {
            downBps = 0;
            upBps = 0;
            try {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous)) {
                    pipe.Connect(500);
                    byte[] req = Encoding.ASCII.GetBytes("GET /traffic HTTP/1.1\r\nHost: localhost\r\n\r\n");
                    pipe.Write(req, 0, req.Length);
                    pipe.Flush();

                    DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    StringBuilder acc = new StringBuilder();
                    byte[] buf = new byte[1024];
                    while (DateTime.UtcNow < deadline) {
                        int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                        if (remaining <= 0) break;
                        IAsyncResult ar = pipe.BeginRead(buf, 0, buf.Length, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(remaining)) break;
                        int n = pipe.EndRead(ar);
                        if (n <= 0) break;
                        acc.Append(Encoding.UTF8.GetString(buf, 0, n));
                        string[] lines = acc.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (string line in lines) {
                            long up, down;
                            if (ClashStatusEvaluator.TryParseTrafficLine(line, out up, out down)) {
                                downBps = down;
                                upBps = up;
                                return true;
                            }
                        }
                    }
                }
            } catch (Exception) { }
            return false;
        }

        // Follows the OS's real current routing:
        // - If Windows System Proxy is enabled: sends via that proxy.
        // - Otherwise: sends direct (routed via Meta TUN if TUN is on, or ISP direct if TUN is off).
        private static GeoIpInfo QueryRealRouteGeoIp(bool useSystemProxy, string proxyHost, int proxyPort)
        {
            try {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            } catch (Exception) { }

            string[] endpoints = {
                "https://api.ip.sb/geoip",
                "https://ipwho.is/",
                "http://ip-api.com/json/?fields=status,country,countryCode,city"
            };

            IWebProxy webProxy = useSystemProxy
                ? (IWebProxy)new WebProxy("http://" + proxyHost + ":" + proxyPort.ToString(CultureInfo.InvariantCulture))
                : null;

            foreach (string url in endpoints) {
                try {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Proxy = webProxy;
                    req.Method = "GET";
                    req.Timeout = 3500;
                    req.ReadWriteTimeout = 3500;
                    req.UserAgent = "ClashTaskbarStatus/1.3";
                    req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream stream = resp.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8)) {
                        string body = reader.ReadToEnd();
                        GeoIpInfo info = GeoLocationFormatter.ParseGeoJson(body);
                        if (info.Resolved) return info;
                    }
                } catch (Exception) { }
            }

            return new GeoIpInfo();
        }

        internal static string FindMihomoPipeName()
        {
            string preferred = null;
            string fallback = null;
            try {
                foreach (string fullPath in EnumerateNamedPipes()) {
                    if (string.IsNullOrEmpty(fullPath)) continue;
                    string name = fullPath.StartsWith(@"\\.\pipe\", StringComparison.OrdinalIgnoreCase)
                        ? fullPath.Substring(9)
                        : fullPath;
                    if (!name.StartsWith("verge-mihomo", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.IndexOf("production", StringComparison.OrdinalIgnoreCase) >= 0) {
                        preferred = name;
                        break;
                    }
                    if (fallback == null) fallback = name;
                }
            } catch (Exception) { }
            return preferred ?? fallback;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFile(string lpFileName, out WIN32_FIND_DATA lpFindFileData);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFile(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        private static List<string> EnumerateNamedPipes()
        {
            List<string> result = new List<string>();
            WIN32_FIND_DATA data;
            IntPtr handle = FindFirstFile(@"\\.\pipe\*", out data);
            if (handle == new IntPtr(-1)) return result;
            try {
                do {
                    if (!string.IsNullOrEmpty(data.cFileName))
                        result.Add(data.cFileName);
                } while (FindNextFile(handle, out data));
            } finally {
                FindClose(handle);
            }
            return result;
        }

        private static byte[] QueryNamedPipeHttpBytes(string pipeName, string path, int connectTimeoutMs, int readTimeoutMs, int maxBytes)
        {
            try {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous)) {
                    pipe.Connect(connectTimeoutMs);
                    byte[] req = Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
                    IAsyncResult writeAsync = pipe.BeginWrite(req, 0, req.Length, null, null);
                    if (!writeAsync.AsyncWaitHandle.WaitOne(readTimeoutMs)) return null;
                    pipe.EndWrite(writeAsync);
                    pipe.Flush();

                    using (MemoryStream ms = new MemoryStream()) {
                        byte[] buffer = new byte[8192];
                        DateTime deadline = DateTime.UtcNow.AddMilliseconds(readTimeoutMs);
                        while (ms.Length < maxBytes) {
                            int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                            if (remaining <= 0) break;
                            IAsyncResult readAsync = pipe.BeginRead(buffer, 0, buffer.Length, null, null);
                            if (!readAsync.AsyncWaitHandle.WaitOne(remaining)) break;
                            int read = pipe.EndRead(readAsync);
                            if (read <= 0) break;
                            ms.Write(buffer, 0, read);
                        }
                        return ms.ToArray();
                    }
                }
            } catch (Exception) {
                return null;
            }
        }

        private static void ProbeSystemProxy(ClashRawSnapshot snapshot)
        {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, false)) {
                    if (key == null) return;
                    object enableObj = key.GetValue("ProxyEnable");
                    if (enableObj != null) {
                        int enabled = Convert.ToInt32(enableObj, CultureInfo.InvariantCulture);
                        snapshot.SystemProxyEnabled = enabled != 0;
                    }
                    string server = key.GetValue("ProxyServer") as string;
                    snapshot.SystemProxyServer = server ?? "";
                    string host;
                    int port;
                    if (ClashStatusEvaluator.TryParseProxyEndpoint(snapshot.SystemProxyServer, out host, out port)) {
                        snapshot.SystemProxyHost = host;
                        snapshot.SystemProxyPort = port;
                    }
                }
            } catch (Exception) { }
        }

        private static void ProbeTunAdapter(ClashRawSnapshot snapshot)
        {
            try {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface nic in interfaces) {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (ClashStatusEvaluator.IsClashTunAdapter(nic.Name, nic.Description, snapshot.TunDeviceName)) {
                        snapshot.TunAdapterUp = true;
                        snapshot.TunAdapterName = nic.Name;
                        return;
                    }
                }
            } catch (Exception) { }
        }

        private static bool IsLoopbackPortListening(int port, int timeoutMs)
        {
            try {
                using (TcpClient client = new TcpClient()) {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!ok) return false;
                    client.EndConnect(ar);
                    return true;
                }
            } catch (Exception) {
                return false;
            }
        }

        public void Dispose()
        {
            disposed = true;
            if (trafficWorker != null) trafficWorker.Dispose();
        }
    }
}

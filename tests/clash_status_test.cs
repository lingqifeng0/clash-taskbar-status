using System;
using System.Text;
using ClashTaskbarStatus;

internal static class ClashStatusTests
{
    private static void Check(bool cond, string msg)
    {
        if (!cond) throw new Exception("FAIL: " + msg);
    }

    private static void Main()
    {
        string host;
        int port;
        Check(ClashStatusEvaluator.TryParseProxyEndpoint("127.0.0.1:7897", out host, out port) && host == "127.0.0.1" && port == 7897, "plain host:port");
        Check(ClashStatusEvaluator.TryParseProxyEndpoint("http=127.0.0.1:7897;https=127.0.0.1:7897", out host, out port) && host == "127.0.0.1" && port == 7897, "per-protocol map");
        Check(ClashStatusEvaluator.TryParseProxyEndpoint("[::1]:7897", out host, out port) && host == "::1" && port == 7897, "ipv6 loopback");
        Check(!ClashStatusEvaluator.TryParseProxyEndpoint("", out host, out port), "empty proxy rejected");

        Check(ClashStatusEvaluator.IsClashTunAdapter("Meta", "Meta Tunnel", "Meta"), "Meta exact match");
        Check(!ClashStatusEvaluator.IsClashTunAdapter("Tailscale", "Tailscale Tunnel", "Meta"), "Tailscale rejected");

        // Byte-level chunked UTF-8 decode
        string utf8Json = "{\"proxies\":{\"WebRTC防护\":{\"type\":\"Selector\",\"now\":\"REJECT-DROP\"},\"PROXY\":{\"type\":\"Selector\",\"now\":\"US-LA-01\"},\"US-LA-01\":{\"type\":\"Vless\"}}}";
        byte[] jsonBytes = Encoding.UTF8.GetBytes(utf8Json);
        int split = 25;
        byte[] part1 = new byte[split];
        byte[] part2 = new byte[jsonBytes.Length - split];
        Array.Copy(jsonBytes, 0, part1, 0, split);
        Array.Copy(jsonBytes, split, part2, 0, part2.Length);

        using (var ms = new System.IO.MemoryStream()) {
            byte[] hdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n");
            byte[] h1 = Encoding.ASCII.GetBytes(part1.Length.ToString("x") + "\r\n");
            byte[] h2 = Encoding.ASCII.GetBytes("\r\n" + part2.Length.ToString("x") + "\r\n");
            byte[] tail = Encoding.ASCII.GetBytes("\r\n0\r\n\r\n");
            ms.Write(hdr, 0, hdr.Length);
            ms.Write(h1, 0, h1.Length);
            ms.Write(part1, 0, part1.Length);
            ms.Write(h2, 0, h2.Length);
            ms.Write(part2, 0, part2.Length);
            ms.Write(tail, 0, tail.Length);

            string decoded = ClashStatusEvaluator.ExtractHttpBodyBytes(ms.ToArray());
            ActiveProxyInfo active = ClashStatusEvaluator.ParseActiveProxyFromProxiesJson(decoded, "rule");
            Check(active.GroupName == "PROXY" && active.NodeName == "US-LA-01", "chunked UTF-8 active node");
        }

        // GeoIP parsers (api.ip.sb, ipwho.is, ip-api.com)
        GeoIpInfo geoUs = GeoLocationFormatter.ParseGeoJson("{\"country_code\":\"US\",\"country\":\"United States\",\"city\":\"Los Angeles\"}");
        Check(geoUs.Resolved && geoUs.CountryCode == "US" && geoUs.Country == "United States" && geoUs.City == "Los Angeles", "ip.sb US");

        GeoIpInfo geoCn = GeoLocationFormatter.ParseGeoJson("{\"status\":\"success\",\"countryCode\":\"CN\",\"country\":\"China\",\"city\":\"Shanghai\"}");
        Check(geoCn.Resolved && geoCn.CountryCode == "CN" && geoCn.Country == "China", "ip-api CN");

        GeoIpInfo geoVerbose = GeoLocationFormatter.ParseGeoJson("{\"country_code\":\"US\",\"country\":\"United States of America\"}");
        Check(geoVerbose.Resolved && geoVerbose.Country == "United States", "verbose US normalized");

        GeoIpInfo geoFail = GeoLocationFormatter.ParseGeoJson("{\"status\":\"fail\",\"message\":\"private range\"}");
        Check(!geoFail.Resolved, "failed ip-api rejected");

        // Active state: US flag + United States + live speed
        ClashDisplayState st = ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
            UiRunning = true, CoreRunning = true, ApiReachable = true,
            Mode = "rule", MixedPort = 7897, TunEnabledInCore = true, TunDeviceName = "Meta",
            SystemProxyEnabled = true, SystemProxyHost = "127.0.0.1", SystemProxyPort = 7897, LocalProxyPortOpen = true,
            TunAdapterUp = true, TunAdapterName = "Meta",
            ActiveGroup = "PROXY", ActiveNode = "US-LA-01",
            ExitCountryCode = "US", ExitCountryName = "United States", ExitCity = "Los Angeles",
            HasTrafficSample = true, DownBytesPerSec = 1280 * 1024, UpBytesPerSec = 48 * 1024,
            PreferExitLocation = true
        });
        Check(st.Kind == ClashStatusKind.Active, "active kind");
        Check(st.FlagCountryCode == "US", "US flag code");
        Check(st.Line1 == "United States", "line1 United States");
        Check(st.Line2 == "↓1.3 MB/s  ↑48.0 KB/s", "line2 live speed");
        Check(st.CompactText == "US", "compact US");

        // Standby with resolved real-route CN IP -> CN flag + China + 代理未开启
        st = ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
            UiRunning = true, CoreRunning = true, ApiReachable = true,
            Mode = "rule", MixedPort = 7897, TunEnabledInCore = false, SystemProxyEnabled = false,
            ExitCountryCode = "CN", ExitCountryName = "China"
        });
        Check(st.Kind == ClashStatusKind.Standby && st.FlagCountryCode == "CN" && st.Line1 == "China" && st.Line2 == "代理未开启", "standby shows CN China");

        // Stopped with resolved real-route CN IP -> CN flag + China + 直连网络
        st = ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
            ExitCountryCode = "CN", ExitCountryName = "China"
        });
        Check(st.Kind == ClashStatusKind.Stopped && st.FlagCountryCode == "CN" && st.Line1 == "China" && st.Line2 == "直连网络", "stopped shows CN China");

        // Dead proxy error -> clears flag to show red warning dot clearly
        st = ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
            SystemProxyEnabled = true, SystemProxyHost = "127.0.0.1", SystemProxyPort = 7897, LocalProxyPortOpen = false
        });
        Check(st.Kind == ClashStatusKind.Error && st.FlagCountryCode == "" && st.Line1 == "Clash 异常", "dead proxy error");

        Console.WriteLine("PASS: clash_status_test");
    }
}

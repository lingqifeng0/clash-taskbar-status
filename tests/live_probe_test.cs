using System;
using ClashTaskbarStatus;

internal static class LiveProbeTests
{
    private static void Main(string[] args)
    {
        bool live = args.Length > 0 && args[0] == "--live";
        using (ClashProbe probe = new ClashProbe()) {
            ClashRawSnapshot snap = live ? probe.ProbeSyncWithMetrics(true) : probe.Probe(true, false);
            ClashDisplayState state = ClashStatusEvaluator.Evaluate(snap);

            Console.WriteLine("UiRunning          : " + snap.UiRunning);
            Console.WriteLine("CoreRunning        : " + snap.CoreRunning);
            Console.WriteLine("ServiceRunning     : " + snap.ServiceRunning);
            Console.WriteLine("ApiReachable       : " + snap.ApiReachable);
            Console.WriteLine("Mode               : " + snap.Mode);
            Console.WriteLine("MixedPort          : " + snap.MixedPort);
            Console.WriteLine("SystemProxyEnabled : " + snap.SystemProxyEnabled + " (" + snap.SystemProxyServer + ")");
            Console.WriteLine("TunAdapterUp       : " + snap.TunAdapterUp + " (" + snap.TunAdapterName + ")");
            Console.WriteLine("ActiveGroup        : " + snap.ActiveGroup);
            Console.WriteLine("ActiveNode         : " + snap.ActiveNode);
            Console.WriteLine("ExitCountry        : [" + snap.ExitCountryCode + "] " + snap.ExitCountryName + (string.IsNullOrEmpty(snap.ExitCity) ? "" : (" (" + snap.ExitCity + ")")));
            Console.WriteLine("LiveTraffic        : has=" + snap.HasTrafficSample + " down=" + snap.DownBytesPerSec + " up=" + snap.UpBytesPerSec);
            Console.WriteLine("=> Flag            : " + state.FlagCountryCode);
            Console.WriteLine("=> Line1           : " + state.Line1);
            Console.WriteLine("=> Line2           : " + state.Line2);
            Console.WriteLine("=> Compact         : " + state.CompactText);
            Console.WriteLine("=> StatusSummary   : " + state.StatusSummary);
            Console.WriteLine("=> LocationSummary : " + state.LocationSummary);
            Console.WriteLine("=> MetricsSummary  : " + state.MetricsSummary);

            if (live && snap.ApiReachable) {
                if (string.IsNullOrEmpty(snap.ExitCountryName))
                    throw new Exception("FAIL: real-route exit country not resolved");
            }
        }
        Console.WriteLine("PASS: live_probe_test");
    }
}

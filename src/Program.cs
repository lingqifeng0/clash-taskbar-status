using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClashTaskbarStatus
{
    internal static class NativeDpi
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool DestroyIcon(IntPtr hIcon);

        internal static void EnablePerMonitorV2()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }
            catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }
    }

    internal sealed class ShellEventWindow : NativeWindow, IDisposable
    {
        private const int WM_SETTINGCHANGE = 0x001A;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private readonly uint taskbarCreatedMsg;
        private readonly Action onTaskbarCreated;
        private readonly Action onEnvironmentChanged;

        internal ShellEventWindow(Action taskbarCreated, Action environmentChanged)
        {
            onTaskbarCreated = taskbarCreated;
            onEnvironmentChanged = environmentChanged;
            taskbarCreatedMsg = NativeDpi.RegisterWindowMessage("TaskbarCreated");
            CreateParams cp = new CreateParams();
            cp.Caption = "ClashTaskbarStatusShellListener";
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (taskbarCreatedMsg != 0 && (uint)m.Msg == taskbarCreatedMsg) {
                if (onTaskbarCreated != null) onTaskbarCreated();
            } else if (m.Msg == WM_SETTINGCHANGE || m.Msg == WM_DISPLAYCHANGE) {
                if (onEnvironmentChanged != null) onEnvironmentChanged();
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    internal static class TrayIconFactory
    {
        internal static Icon CreateStatusIcon(Color dotColor)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp)) {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(240, 28, 34, 44)))
                    g.FillEllipse(bg, 2f, 2f, 28f, 28f);

                using (Pen ring = new Pen(Color.FromArgb(140, dotColor.R, dotColor.G, dotColor.B), 2.2f))
                    g.DrawEllipse(ring, 3.2f, 3.2f, 25.6f, 25.6f);

                using (SolidBrush halo = new SolidBrush(Color.FromArgb(65, dotColor.R, dotColor.G, dotColor.B)))
                    g.FillEllipse(halo, 7f, 7f, 18f, 18f);

                using (SolidBrush core = new SolidBrush(Color.FromArgb(255, dotColor.R, dotColor.G, dotColor.B)))
                    g.FillEllipse(core, 10f, 10f, 12f, 12f);

                IntPtr hIcon = bmp.GetHicon();
                try {
                    using (Icon temp = Icon.FromHandle(hIcon))
                        return (Icon)temp.Clone();
                } finally {
                    NativeDpi.DestroyIcon(hIcon);
                }
            }
        }
    }

    internal sealed class ClashTaskbarApp : ApplicationContext
    {
        private readonly Control dispatcher;
        private readonly ShellEventWindow shellListener;
        private readonly NotifyIcon trayIcon;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem locationItem;
        private readonly ToolStripMenuItem metricsItem;
        private readonly ToolStripMenuItem preferLocationItem;
        private readonly ToolStripMenuItem autostartItem;
        private readonly ToolStripMenuItem allMonitorsItem;
        private readonly System.Windows.Forms.Timer uiTimer;
        private readonly ClashProbe probe;
        private readonly Dictionary<IntPtr, StatusOverlayWindow> overlays = new Dictionary<IntPtr, StatusOverlayWindow>();
        private readonly Dictionary<IntPtr, int> confirmedCrowdedCounts = new Dictionary<IntPtr, int>();
        private readonly AppSettings settings;
        private readonly EventWaitHandle wakeEvent;
        private readonly Thread wakeThread;

        private ClashRawSnapshot lastSnapshot;
        private ClashDisplayState currentState;
        private List<TaskbarSlot> currentSlots = new List<TaskbarSlot>();
        private bool lightTaskbar;
        private Color lastTrayDotColor = Color.Empty;
        private DateTime nextStatusProbeUtc = DateTime.MinValue;
        private DateTime nextLayoutProbeUtc = DateTime.MinValue;
        private int statusProbeRunning;
        private int layoutProbeRunning;
        private volatile bool disposed;

        internal ClashTaskbarApp(EventWaitHandle existingWakeEvent, bool backgroundStart)
        {
            settings = AppSettings.Load();
            wakeEvent = existingWakeEvent;
            lightTaskbar = TaskbarTheme.IsLightTaskbar();
            lastSnapshot = new ClashRawSnapshot { PreferExitLocation = settings.PreferExitLocation };
            currentState = ClashStatusEvaluator.Evaluate(lastSnapshot);

            dispatcher = new Control();
            IntPtr _ = dispatcher.Handle;

            probe = new ClashProbe(OnAsyncMetricsUpdated, OnTrafficUpdated, true);

            statusItem = new ToolStripMenuItem("状态：正在检测...") { Enabled = false };
            locationItem = new ToolStripMenuItem("位置：等待内核信息...") { Enabled = false };
            metricsItem = new ToolStripMenuItem("网速：↓0 B/s  ↑0 B/s") { Enabled = false };

            preferLocationItem = new ToolStripMenuItem("显示出口国家（取消则显示节点名）") { Checked = settings.PreferExitLocation };
            preferLocationItem.Click += delegate { TogglePreferLocation(); };

            autostartItem = new ToolStripMenuItem("登录 Windows 时自动启动") { CheckOnClick = false };
            autostartItem.Click += delegate { ToggleAutostart(); };

            allMonitorsItem = new ToolStripMenuItem("在所有显示器任务栏显示") { Checked = settings.ShowOnAllMonitors };
            allMonitorsItem.Click += delegate { ToggleAllMonitors(); };

            ToolStripMenuItem refreshItem = new ToolStripMenuItem("立即刷新状态与 IP 位置");
            refreshItem.Click += delegate { TriggerImmediateRefresh(true, true); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApp(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(locationItem);
            menu.Items.Add(metricsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(preferLocationItem);
            menu.Items.Add(autostartItem);
            menu.Items.Add(allMonitorsItem);
            menu.Items.Add(refreshItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            menu.Opening += delegate { SyncMenuChecks(); };

            trayIcon = new NotifyIcon {
                Visible = true,
                ContextMenuStrip = menu,
                Text = "Clash 任务栏状态"
            };
            UpdateTrayVisuals(currentState);
            SyncMenuChecks();

            shellListener = new ShellEventWindow(OnTaskbarCreated, OnEnvironmentChanged);
            SystemEvents.DisplaySettingsChanged += OnSystemPreferenceChanged;
            SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

            if (wakeEvent != null) {
                wakeThread = new Thread(WatchWakeEvent) { IsBackground = true };
                wakeThread.Start();
            }

            // Fast 200ms lightweight Z-order & occlusion guard keeps the overlay glued above the taskbar.
            uiTimer = new System.Windows.Forms.Timer { Interval = 200 };
            uiTimer.Tick += delegate { OnTick(); };
            uiTimer.Start();

            TriggerImmediateRefresh(false, true);

            if (!backgroundStart) {
                nextStatusProbeUtc = DateTime.MinValue;
                nextLayoutProbeUtc = DateTime.MinValue;
            }
        }

        private void OnTrafficUpdated()
        {
            BeginUi(delegate {
                if (lastSnapshot != null && currentState != null && currentState.Kind == ClashStatusKind.Active) {
                    long down, up;
                    bool hasSample;
                    probe.ReadLiveTraffic(out down, out up, out hasSample);
                    lastSnapshot.DownBytesPerSec = down;
                    lastSnapshot.UpBytesPerSec = up;
                    lastSnapshot.HasTrafficSample = hasSample;
                    lastSnapshot.PreferExitLocation = settings.PreferExitLocation;
                    currentState = ClashStatusEvaluator.Evaluate(lastSnapshot);
                    UpdateTrayVisuals(currentState);
                    RenderAllOverlays();
                }
            });
        }

        private void OnAsyncMetricsUpdated()
        {
            BeginUi(delegate {
                nextStatusProbeUtc = DateTime.MinValue;
                StartStatusProbe(false);
            });
        }

        private void WatchWakeEvent()
        {
            while (!disposed) {
                try {
                    if (!wakeEvent.WaitOne(500)) continue;
                    if (disposed) break;
                    BeginUi(delegate {
                        TriggerImmediateRefresh(true, true);
                        trayIcon.ShowBalloonTip(
                            2200,
                            "Clash 任务栏状态正在运行",
                            currentState.StatusSummary + "\n" + currentState.MetricsSummary,
                            ToolTipIcon.Info);
                    });
                } catch (ObjectDisposedException) {
                    break;
                } catch (Exception) {
                    break;
                }
            }
        }

        private void OnTaskbarCreated()
        {
            BeginUi(delegate {
                ClearOverlays();
                currentSlots = new List<TaskbarSlot>();
                confirmedCrowdedCounts.Clear();
                lightTaskbar = TaskbarTheme.IsLightTaskbar();
                nextLayoutProbeUtc = DateTime.MinValue;
                StartLayoutProbe();
            });
        }

        private void OnEnvironmentChanged()
        {
            BeginUi(delegate {
                lightTaskbar = TaskbarTheme.IsLightTaskbar();
                nextLayoutProbeUtc = DateTime.MinValue;
                StartLayoutProbe();
                RenderAllOverlays();
            });
        }

        private void OnSystemPreferenceChanged(object sender, EventArgs e)
        {
            OnEnvironmentChanged();
        }

        private void TriggerImmediateRefresh(bool clearSlots, bool forceMetrics)
        {
            lightTaskbar = TaskbarTheme.IsLightTaskbar();
            if (clearSlots) {
                currentSlots = new List<TaskbarSlot>();
                confirmedCrowdedCounts.Clear();
            }
            nextStatusProbeUtc = DateTime.MinValue;
            nextLayoutProbeUtc = DateTime.MinValue;
            StartStatusProbe(forceMetrics);
            StartLayoutProbe();
        }

        private void OnTick()
        {
            if (disposed) return;
            DateTime now = DateTime.UtcNow;

            if (now >= nextStatusProbeUtc)
                StartStatusProbe(false);
            if (now >= nextLayoutProbeUtc)
                StartLayoutProbe();

            RenderAllOverlays();
        }

        private void StartStatusProbe(bool forceMetrics)
        {
            if (disposed || Interlocked.CompareExchange(ref statusProbeRunning, 1, 0) != 0) return;
            nextStatusProbeUtc = DateTime.UtcNow.AddMilliseconds(1800);
            bool preferLocation = settings.PreferExitLocation;

            Thread t = new Thread(delegate() {
                ClashRawSnapshot snap = null;
                ClashDisplayState next = null;
                try {
                    snap = probe.Probe(preferLocation, forceMetrics);
                    next = ClashStatusEvaluator.Evaluate(snap);
                } catch (Exception) {
                } finally {
                    Interlocked.Exchange(ref statusProbeRunning, 0);
                }

                if (next == null || disposed) return;
                BeginUi(delegate {
                    lastSnapshot = snap;
                    currentState = next;
                    UpdateTrayVisuals(next);
                    RenderAllOverlays();
                });
            }) { IsBackground = true };
            t.Start();
        }

        private void StartLayoutProbe()
        {
            if (disposed || Interlocked.CompareExchange(ref layoutProbeRunning, 1, 0) != 0) return;
            bool includeSecondary = settings.ShowOnAllMonitors;
            nextLayoutProbeUtc = DateTime.UtcNow.AddMilliseconds(currentSlots.Count == 0 ? 700 : 3000);

            Thread t = new Thread(delegate() {
                TaskbarProbeOutcome outcome = null;
                bool themeLight = false;
                try {
                    themeLight = TaskbarTheme.IsLightTaskbar();
                    outcome = TaskbarLocator.FindSlots(
                        includeSecondary,
                        StatusRenderer.PreferredWidthAt96Dpi,
                        StatusRenderer.CompactWidthAt96Dpi);
                } catch (Exception) {
                    outcome = new TaskbarProbeOutcome();
                } finally {
                    Interlocked.Exchange(ref layoutProbeRunning, 0);
                }

                if (disposed) return;
                BeginUi(delegate {
                    lightTaskbar = themeLight;
                    currentSlots = MergeSlots(currentSlots, outcome, includeSecondary);
                    RenderAllOverlays();
                });
            }) { IsBackground = true };
            t.Start();
        }

        // Retains previously valid taskbar slots across transient UIA glitches so the overlay
        // never vanishes for seconds when Explorer animates or drops a COM query.
        private List<TaskbarSlot> MergeSlots(List<TaskbarSlot> existing, TaskbarProbeOutcome outcome, bool includeSecondary)
        {
            List<TaskbarSlot> merged = new List<TaskbarSlot>();
            HashSet<IntPtr> added = new HashSet<IntPtr>();

            if (outcome != null) {
                foreach (TaskbarSlot slot in outcome.Slots) {
                    merged.Add(slot);
                    added.Add(slot.TaskbarHwnd);
                    confirmedCrowdedCounts.Remove(slot.TaskbarHwnd);
                }
            }

            if (existing != null) {
                foreach (TaskbarSlot old in existing) {
                    if (added.Contains(old.TaskbarHwnd)) continue;
                    if (!includeSecondary && !old.IsPrimary) continue;
                    if (!TaskbarLocator.IsTaskbarStillUsable(old.TaskbarHwnd)) {
                        confirmedCrowdedCounts.Remove(old.TaskbarHwnd);
                        continue;
                    }

                    bool uiaSucceeded = outcome != null && outcome.InspectedWithValidUia.Contains(old.TaskbarHwnd);
                    if (!uiaSucceeded) {
                        // UIA temporarily failed/returned empty: keep the working slot untouched.
                        merged.Add(old);
                        added.Add(old.TaskbarHwnd);
                        continue;
                    }

                    int misses = 0;
                    confirmedCrowdedCounts.TryGetValue(old.TaskbarHwnd, out misses);
                    misses++;
                    if (misses < 2) {
                        confirmedCrowdedCounts[old.TaskbarHwnd] = misses;
                        merged.Add(old);
                        added.Add(old.TaskbarHwnd);
                    } else {
                        confirmedCrowdedCounts.Remove(old.TaskbarHwnd);
                    }
                }
            }

            return merged;
        }

        private void RenderAllOverlays()
        {
            if (disposed) return;

            HashSet<IntPtr> activeBars = new HashSet<IntPtr>();
            foreach (TaskbarSlot slot in currentSlots) activeBars.Add(slot.TaskbarHwnd);

            List<IntPtr> stale = new List<IntPtr>();
            foreach (IntPtr key in overlays.Keys) {
                if (!activeBars.Contains(key)) stale.Add(key);
            }
            foreach (IntPtr key in stale) {
                overlays[key].Dispose();
                overlays.Remove(key);
            }

            foreach (TaskbarSlot slot in currentSlots) {
                if (!overlays.ContainsKey(slot.TaskbarHwnd))
                    overlays[slot.TaskbarHwnd] = new StatusOverlayWindow();
                overlays[slot.TaskbarHwnd].Apply(slot, currentState, lightTaskbar);
            }
        }

        private void UpdateTrayVisuals(ClashDisplayState state)
        {
            if (state == null || disposed) return;
            statusItem.Text = state.StatusSummary;
            locationItem.Text = state.LocationSummary;
            metricsItem.Text = state.MetricsSummary;
            trayIcon.Text = state.TrayTooltip;

            if (lastTrayDotColor.ToArgb() != state.DotColor.ToArgb()) {
                Icon old = trayIcon.Icon;
                trayIcon.Icon = TrayIconFactory.CreateStatusIcon(state.DotColor);
                if (old != null) old.Dispose();
                lastTrayDotColor = state.DotColor;
            }
        }

        private void SyncMenuChecks()
        {
            try { autostartItem.Checked = Autostart.IsEnabled(Application.ExecutablePath); }
            catch (Exception) { autostartItem.Checked = false; }
            allMonitorsItem.Checked = settings.ShowOnAllMonitors;
            preferLocationItem.Checked = settings.PreferExitLocation;
        }

        private void TogglePreferLocation()
        {
            settings.PreferExitLocation = !settings.PreferExitLocation;
            preferLocationItem.Checked = settings.PreferExitLocation;
            settings.Save();
            if (lastSnapshot != null) {
                lastSnapshot.PreferExitLocation = settings.PreferExitLocation;
                currentState = ClashStatusEvaluator.Evaluate(lastSnapshot);
                UpdateTrayVisuals(currentState);
                RenderAllOverlays();
            }
        }

        private void ToggleAutostart()
        {
            try {
                bool next = !Autostart.IsEnabled(Application.ExecutablePath);
                Autostart.SetEnabled(Application.ExecutablePath, next);
                autostartItem.Checked = next;
            } catch (Exception ex) {
                MessageBox.Show(ex.Message, "Clash 任务栏状态", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ToggleAllMonitors()
        {
            settings.ShowOnAllMonitors = !settings.ShowOnAllMonitors;
            allMonitorsItem.Checked = settings.ShowOnAllMonitors;
            settings.Save();
            TriggerImmediateRefresh(true, false);
        }

        private void ClearOverlays()
        {
            foreach (StatusOverlayWindow w in overlays.Values) w.Dispose();
            overlays.Clear();
        }

        private void BeginUi(Action action)
        {
            if (disposed || dispatcher.IsDisposed) return;
            try {
                dispatcher.BeginInvoke((MethodInvoker)delegate {
                    if (!disposed) action();
                });
            } catch (ObjectDisposedException) {
            } catch (InvalidOperationException) { }
        }

        private void ExitApp()
        {
            if (disposed) return;
            disposed = true;
            uiTimer.Stop();
            uiTimer.Dispose();
            probe.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnSystemPreferenceChanged;
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            shellListener.Dispose();
            ClearOverlays();
            trayIcon.Visible = false;
            if (trayIcon.Icon != null) trayIcon.Icon.Dispose();
            trayIcon.Dispose();
            dispatcher.Dispose();
            ExitThread();
        }
    }

    internal static class Program
    {
        private const string MutexName = @"Local\ClashTaskbarStatus_SingleInstance_v1";
        private const string WakeEventName = @"Local\ClashTaskbarStatus_Wake_v1";

        [STAThread]
        private static int Main(string[] args)
        {
            NativeDpi.EnablePerMonitorV2();

            bool background = false;
            foreach (string arg in args) {
                if (string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase))
                    background = true;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew)) {
                if (!createdNew) {
                    try {
                        using (EventWaitHandle existing = EventWaitHandle.OpenExisting(WakeEventName))
                            existing.Set();
                    } catch (Exception) { }
                    return 0;
                }

                using (EventWaitHandle wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName)) {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (ClashTaskbarApp app = new ClashTaskbarApp(wakeEvent, background)) {
                        Application.Run(app);
                    }
                }
            }
            return 0;
        }
    }
}

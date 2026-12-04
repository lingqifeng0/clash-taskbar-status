using System;
using System.Collections.Generic;
using System.Drawing;
using ClashTaskbarStatus;

internal static class TaskbarLayoutTests
{
    private static void Check(bool cond, string msg)
    {
        if (!cond) throw new Exception("FAIL: " + msg);
    }

    private static void Main()
    {
        Rectangle screen = new Rectangle(0, 0, 1920, 1080);
        Rectangle bar = new Rectangle(0, 1032, 1920, 48);
        IntPtr fakeHwnd = new IntPtr(1001);

        // 1. Standard Win11 centered taskbar with Weather widget on far left
        List<TaskbarItem> centered = new List<TaskbarItem> {
            new TaskbarItem { AutomationId = "WidgetsButton", ClassName = "ToggleButton", Name = "23°C 局部晴朗", Bounds = new Rectangle(8, 1036, 136, 40) },
            new TaskbarItem { AutomationId = "StartButton", ClassName = "ToggleButton", Name = "开始", Bounds = new Rectangle(680, 1036, 44, 40) },
            new TaskbarItem { AutomationId = "SearchButton", ClassName = "Button", Name = "搜索", Bounds = new Rectangle(730, 1036, 160, 40) },
            new TaskbarItem { AutomationId = "SystemTrayIcon", ClassName = "SystemTray.OmniButton", Name = "时钟", Bounds = new Rectangle(1800, 1032, 112, 48) }
        };
        TaskbarSlot slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, bar, screen, 96, centered, 186, 74);
        Check(slot != null, "centered slot found");
        Check(!slot.Compact, "centered slot full size");
        Check(slot.SlotBounds.Left == 154, "placed 10px right of WidgetsButton");
        Check(slot.SlotBounds.Width == 186, "preferred width used");
        Check(slot.SlotBounds.Right < 680, "does not overlap StartButton");

        // 2. Regression: overlapping sub-element inside/protruding from WidgetsButton must NOT collapse gap
        List<TaskbarItem> withWidgetChild = new List<TaskbarItem>(centered);
        withWidgetChild.Add(new TaskbarItem { AutomationId = "WidgetTickerBadge", ClassName = "Button", Bounds = new Rectangle(100, 1036, 62, 40) });
        withWidgetChild.Add(new TaskbarItem { AutomationId = "TaskbarFrameWrapper", ClassName = "Pane", Bounds = new Rectangle(0, 1032, 900, 48) });
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, bar, screen, 96, withWidgetChild, 186, 74);
        Check(slot != null && !slot.Compact && slot.SlotBounds.Left == 154, "overlapping widget child and giant wrapper ignored");

        // 3. Centered taskbar WITHOUT Weather widget
        List<TaskbarItem> noWidgets = new List<TaskbarItem> {
            new TaskbarItem { AutomationId = "StartButton", ClassName = "ToggleButton", Name = "开始", Bounds = new Rectangle(700, 1036, 44, 40) },
            new TaskbarItem { AutomationId = "SystemTrayIcon", ClassName = "SystemTray.OmniButton", Name = "时钟", Bounds = new Rectangle(1800, 1032, 112, 48) }
        };
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, bar, screen, 96, noWidgets, 186, 74);
        Check(slot != null && !slot.Compact && slot.SlotBounds.Left == 12, "no widgets anchors neatly to left edge");

        // 4. Crowded centered taskbar switches to compact mode
        List<TaskbarItem> crowded = new List<TaskbarItem> {
            new TaskbarItem { AutomationId = "WidgetsButton", ClassName = "ToggleButton", Bounds = new Rectangle(8, 1036, 136, 40) },
            new TaskbarItem { AutomationId = "StartButton", ClassName = "ToggleButton", Bounds = new Rectangle(260, 1036, 44, 40) }
        };
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, bar, screen, 96, crowded, 186, 74);
        Check(slot != null && slot.Compact && slot.SlotBounds.Right <= 250, "crowded switches to compact without overlap");

        // 5. Extremely crowded taskbar hides cleanly
        List<TaskbarItem> tooCrowded = new List<TaskbarItem> {
            new TaskbarItem { AutomationId = "WidgetsButton", ClassName = "ToggleButton", Bounds = new Rectangle(8, 1036, 136, 40) },
            new TaskbarItem { AutomationId = "StartButton", ClassName = "ToggleButton", Bounds = new Rectangle(200, 1036, 44, 40) }
        };
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, bar, screen, 96, tooCrowded, 186, 74);
        Check(slot == null, "too crowded hides instead of overlapping");

        // 6. Left-aligned taskbar finds gap between app icons and system tray
        List<TaskbarItem> leftAligned = new List<TaskbarItem> {
            new TaskbarItem { AutomationId = "StartButton", ClassName = "ToggleButton", Bounds = new Rectangle(8, 1036, 44, 40) },
            new TaskbarItem { AutomationId = "App1", ClassName = "Button", Bounds = new Rectangle(58, 1036, 44, 40) },
            new TaskbarItem { AutomationId = "App2", ClassName = "Button", Bounds = new Rectangle(108, 1036, 44, 40) },
            new TaskbarItem { AutomationId = "SystemTrayIcon", ClassName = "SystemTray.OmniButton", Bounds = new Rectangle(1700, 1032, 212, 48) }
        };
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, bar, screen, 96, leftAligned, 186, 74);
        Check(slot != null && !slot.Compact && slot.SlotBounds.Left >= 160 && slot.SlotBounds.Right < 1700, "left-aligned finds open gap");

        // 7. Auto-hidden taskbar rejected
        Rectangle hiddenBar = new Rectangle(0, 1078, 1920, 48);
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, hiddenBar, screen, 96, centered, 186, 74);
        Check(slot == null, "auto-hidden taskbar rejected");

        // 8. Regression: occlusion rules (maximized app vs fullscreen vs centered Start vs left Widgets)
        Rectangle widgetSlot = new Rectangle(154, 1032, 186, 48);
        Check(!TaskbarLocator.IsForegroundOccluding("Chrome_WidgetWin_1", new Rectangle(0, 0, 1920, 1032), screen, widgetSlot), "maximized window does NOT occlude taskbar");
        Check(TaskbarLocator.IsForegroundOccluding("Chrome_WidgetWin_1", new Rectangle(0, 0, 1920, 1080), screen, widgetSlot), "fullscreen video DOES occlude taskbar");
        Check(!TaskbarLocator.IsForegroundOccluding("Windows.UI.Core.CoreWindow", new Rectangle(620, 300, 680, 720), screen, widgetSlot), "centered Start menu does NOT occlude left widget");
        Check(TaskbarLocator.IsForegroundOccluding("Windows.UI.Core.CoreWindow", new Rectangle(0, 0, 820, 1040), screen, widgetSlot), "left Widgets flyout overlapping slot DOES occlude");

        // 9. High DPI (150% = 144 DPI)
        Rectangle screenHi = new Rectangle(0, 0, 2560, 1440);
        Rectangle barHi = new Rectangle(0, 1368, 2560, 72);
        List<TaskbarItem> hiItems = new List<TaskbarItem> {
            new TaskbarItem { AutomationId = "WidgetsButton", ClassName = "ToggleButton", Bounds = new Rectangle(12, 1374, 210, 60) },
            new TaskbarItem { AutomationId = "StartButton", ClassName = "ToggleButton", Bounds = new Rectangle(960, 1374, 66, 60) }
        };
        slot = TaskbarGapPlanner.ComputeSlot(fakeHwnd, true, barHi, screenHi, 144, hiItems, 279, 111);
        Check(slot != null && !slot.Compact && slot.SlotBounds.Left == 237 && slot.SlotBounds.Width == 279, "high-DPI spacing and width scaled");

        Console.WriteLine("PASS: taskbar_layout_test");
    }
}

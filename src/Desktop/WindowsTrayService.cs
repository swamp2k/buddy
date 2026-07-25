using Godot;

namespace DesktopBuddy.Desktop;

/// <summary>Godot-native Windows notification-area service; it shares Godot's event loop in exported builds.</summary>
public sealed class WindowsTrayService : IDisposable
{
    private readonly StatusIndicator _indicator;
    private readonly PopupMenu _menu;
    private readonly Dictionary<DesktopTrayAction, int> _itemIndexes = new();

    private WindowsTrayService(Node parent, Action<DesktopTrayAction> actionRequested)
    {
        _indicator = new StatusIndicator
        {
            Name = "DesktopBuddyTray",
            Tooltip = "Desktop Buddy",
            Icon = ResourceLoader.Load<Texture2D>("res://characters/buddy-01/assets/body.svg")
        };
        _menu = new PopupMenu { Name = "DesktopBuddyTrayMenu", PreferNativeMenu = true };
        parent.AddChild(_indicator);
        _indicator.AddChild(_menu);
        _indicator.Menu = _menu.GetPath();

        Add("Show Character Lab", DesktopTrayAction.ShowLab);
        Add("Pause Buddy", DesktopTrayAction.Pause);
        Add("Resume Buddy", DesktopTrayAction.Resume);
        _menu.AddSeparator();
        Add("Move Buddy", DesktopTrayAction.Move);
        Add("Reset Position", DesktopTrayAction.ResetPosition);
        _menu.AddSeparator("Size");
        Add("Small", DesktopTrayAction.Small);
        Add("Normal", DesktopTrayAction.Normal);
        Add("Large", DesktopTrayAction.Large);
        _menu.AddSeparator();
        Add("Context Mode", DesktopTrayAction.CycleContext);
        Add("Activity Density", DesktopTrayAction.CycleDensity);
        _menu.AddSeparator();
        Add("Exit", DesktopTrayAction.Exit);
        _menu.IdPressed += id => actionRequested((DesktopTrayAction)id);
        _indicator.Visible = true;
    }

    public bool NativeMenu => _menu.IsNativeMenu();

    public Rect2 IndicatorRect => _indicator.GetRect();

    public static WindowsTrayService? TryCreate(Node parent, Action<DesktopTrayAction> actionRequested, out string diagnostic)
    {
        if (!OperatingSystem.IsWindows())
        {
            diagnostic = "notification-area support is Windows-only";
            return null;
        }
        if (!DisplayServer.HasFeature(DisplayServer.Feature.StatusIndicator))
        {
            diagnostic = "DisplayServer.Feature.StatusIndicator is unavailable in this launch context";
            return null;
        }

        try
        {
            var service = new WindowsTrayService(parent, actionRequested);
            diagnostic = $"created native_menu={service.NativeMenu} indicator_rect={service.IndicatorRect}";
            return service;
        }
        catch (Exception exception)
        {
            diagnostic = $"creation failed: {exception.GetType().Name}: {exception.Message}";
            return null;
        }
    }

    public void Update(bool paused, bool moving, DesktopScale scale)
    {
        SetDisabled(DesktopTrayAction.Pause, paused);
        SetDisabled(DesktopTrayAction.Resume, !paused);
        SetChecked(DesktopTrayAction.Move, moving);
        SetChecked(DesktopTrayAction.Small, scale == DesktopScale.Small);
        SetChecked(DesktopTrayAction.Normal, scale == DesktopScale.Normal);
        SetChecked(DesktopTrayAction.Large, scale == DesktopScale.Large);
        _indicator.Tooltip = paused ? "Desktop Buddy (paused)" : "Desktop Buddy";
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_indicator)) _indicator.QueueFree();
    }

    private void Add(string label, DesktopTrayAction action)
    {
        _itemIndexes[action] = _menu.ItemCount;
        _menu.AddItem(label, (int)action);
    }

    private void SetChecked(DesktopTrayAction action, bool value) =>
        _menu.SetItemChecked(_itemIndexes[action], value);

    private void SetDisabled(DesktopTrayAction action, bool value) =>
        _menu.SetItemDisabled(_itemIndexes[action], value);
}

public enum DesktopTrayAction { ShowLab, Pause, Resume, Move, ResetPosition, Small, Normal, Large, CycleContext, CycleDensity, Exit }

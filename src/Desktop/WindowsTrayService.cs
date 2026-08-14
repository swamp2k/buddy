using DesktopBuddy.Autonomy;
using Godot;

namespace DesktopBuddy.Desktop;

/// <summary>Godot-native Windows notification-area service; it shares Godot's event loop in exported builds.</summary>
public sealed class WindowsTrayService : IDisposable
{
    private readonly StatusIndicator _indicator;
    private readonly PopupMenu _menu;
    private readonly PopupMenu _contextMenu;
    private readonly PopupMenu _densityMenu;
    private readonly Dictionary<DesktopTrayAction, int> _itemIndexes = new();
    private readonly Dictionary<DesktopTrayAction, int> _contextIndexes = new();
    private readonly Dictionary<DesktopTrayAction, int> _densityIndexes = new();
    private readonly Action<DesktopTrayAction> _actionRequested;
    private readonly PopupMenu.IdPressedEventHandler _rootMenuPressed;
    private readonly PopupMenu.IdPressedEventHandler _contextMenuPressed;
    private readonly PopupMenu.IdPressedEventHandler _densityMenuPressed;

    private WindowsTrayService(Node parent, Action<DesktopTrayAction> actionRequested)
    {
        _actionRequested = actionRequested;
        _indicator = new StatusIndicator
        {
            Name = "DesktopBuddyTray",
            Tooltip = "Desktop Buddy",
            Icon = ResourceLoader.Load<Texture2D>("res://characters/buddy-01/assets/body.svg")
        };
        _menu = new PopupMenu { Name = "DesktopBuddyTrayMenu", PreferNativeMenu = true };
        _contextMenu = new PopupMenu { Name = "DesktopBuddyContextMenu", PreferNativeMenu = true };
        _densityMenu = new PopupMenu { Name = "DesktopBuddyDensityMenu", PreferNativeMenu = true };
        parent.AddChild(_indicator);
        _indicator.AddChild(_menu);
        _menu.AddChild(_contextMenu);
        _menu.AddChild(_densityMenu);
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
        AddSettingSubmenus();
        _menu.AddSeparator();
        Add("Exit", DesktopTrayAction.Exit);
        _rootMenuPressed = id => _actionRequested((DesktopTrayAction)id);
        _contextMenuPressed = id => _actionRequested((DesktopTrayAction)id);
        _densityMenuPressed = id => _actionRequested((DesktopTrayAction)id);
        _menu.IdPressed += _rootMenuPressed;
        _contextMenu.IdPressed += _contextMenuPressed;
        _densityMenu.IdPressed += _densityMenuPressed;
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

    public void Update(bool paused, bool moving, DesktopScale scale, BehaviourContextMode context, ActivityDensity density, Context.ContextSelectionMode selection = Context.ContextSelectionMode.Manual, BehaviourContextMode detected = BehaviourContextMode.Ambient)
    {
        SetDisabled(DesktopTrayAction.Pause, paused);
        SetDisabled(DesktopTrayAction.Resume, !paused);
        SetChecked(DesktopTrayAction.Move, moving);
        SetChecked(DesktopTrayAction.Small, scale == DesktopScale.Small);
        SetChecked(DesktopTrayAction.Normal, scale == DesktopScale.Normal);
        SetChecked(DesktopTrayAction.Large, scale == DesktopScale.Large);
        SetChecked(_contextMenu, _contextIndexes, selection == Context.ContextSelectionMode.Automatic ? DesktopTrayAction.ContextAutomatic : ContextAction(context));
        SetChecked(_densityMenu, _densityIndexes, DensityAction(density));
        _indicator.Tooltip = paused ? "Desktop Buddy (paused)" : "Desktop Buddy";
    }

    public bool HasExpectedSettingMenus(BehaviourContextMode context, ActivityDensity density) =>
        _contextMenu.ItemCount == 6 && _densityMenu.ItemCount == 4 &&
        _contextIndexes.Values.Distinct().Count() == _contextIndexes.Count &&
        _densityIndexes.Values.Distinct().Count() == _densityIndexes.Count &&
        _contextMenu.IsItemChecked(_contextIndexes[ContextAction(context)]) &&
        _densityMenu.IsItemChecked(_densityIndexes[DensityAction(density)]);

    /// <summary>Exercises the same retained callback used by native submenu activation.</summary>
    public void RequestForVerification(DesktopTrayAction action) => _actionRequested(action);

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_indicator)) _indicator.QueueFree();
    }

    private void Add(string label, DesktopTrayAction action)
    {
        _itemIndexes[action] = _menu.ItemCount;
        _menu.AddItem(label, (int)action);
    }

    private void AddSettingSubmenus()
    {
        _menu.AddSubmenuNodeItem("Context Mode", _contextMenu);
        AddRadio(_contextMenu, _contextIndexes, "Automatic", DesktopTrayAction.ContextAutomatic);
        AddRadio(_contextMenu, _contextIndexes, "Ambient", DesktopTrayAction.ContextAmbient);
        AddRadio(_contextMenu, _contextIndexes, "Focused Environment", DesktopTrayAction.ContextFocused);
        AddRadio(_contextMenu, _contextIndexes, "Active Gameplay", DesktopTrayAction.ContextActiveGameplay);
        AddRadio(_contextMenu, _contextIndexes, "Media Watching", DesktopTrayAction.ContextMediaWatching);
        AddRadio(_contextMenu, _contextIndexes, "Sleep / Night", DesktopTrayAction.ContextSleepNight);

        _menu.AddSubmenuNodeItem("Activity Density", _densityMenu);
        AddRadio(_densityMenu, _densityIndexes, "Very Calm", DesktopTrayAction.DensityVeryCalm);
        AddRadio(_densityMenu, _densityIndexes, "Calm", DesktopTrayAction.DensityCalm);
        AddRadio(_densityMenu, _densityIndexes, "Normal", DesktopTrayAction.DensityNormal);
        AddRadio(_densityMenu, _densityIndexes, "Active", DesktopTrayAction.DensityActive);
    }

    private static void AddRadio(PopupMenu menu, IDictionary<DesktopTrayAction, int> indexes, string label, DesktopTrayAction action)
    {
        indexes[action] = menu.ItemCount;
        menu.AddRadioCheckItem(label, (int)action);
    }

    private void SetChecked(DesktopTrayAction action, bool value) =>
        _menu.SetItemChecked(_itemIndexes[action], value);

    private static void SetChecked(PopupMenu menu, IReadOnlyDictionary<DesktopTrayAction, int> indexes, DesktopTrayAction selected)
    {
        foreach (var (action, index) in indexes)
        {
            menu.SetItemChecked(index, action == selected);
        }
    }

    private void SetDisabled(DesktopTrayAction action, bool value) =>
        _menu.SetItemDisabled(_itemIndexes[action], value);

    private static DesktopTrayAction ContextAction(BehaviourContextMode context) => context switch
    {
        BehaviourContextMode.FocusedEnvironment => DesktopTrayAction.ContextFocused,
        BehaviourContextMode.ActiveGameplay => DesktopTrayAction.ContextActiveGameplay,
        BehaviourContextMode.MediaWatching => DesktopTrayAction.ContextMediaWatching,
        BehaviourContextMode.SleepNight => DesktopTrayAction.ContextSleepNight,
        _ => DesktopTrayAction.ContextAmbient
    };

    private static DesktopTrayAction DensityAction(ActivityDensity density) => density switch
    {
        ActivityDensity.VeryCalm => DesktopTrayAction.DensityVeryCalm,
        ActivityDensity.Normal => DesktopTrayAction.DensityNormal,
        ActivityDensity.Active => DesktopTrayAction.DensityActive,
        _ => DesktopTrayAction.DensityCalm
    };
}

public enum DesktopTrayAction
{
    ShowLab = 1,
    Pause = 2,
    Resume = 3,
    Move = 4,
    ResetPosition = 5,
    Small = 6,
    Normal = 7,
    Large = 8,
    Exit = 9,
    ContextAmbient = 100,
    ContextAutomatic = 105,
    ContextFocused = 101,
    ContextActiveGameplay = 102,
    ContextMediaWatching = 103,
    ContextSleepNight = 104,
    DensityVeryCalm = 200,
    DensityCalm = 201,
    DensityNormal = 202,
    DensityActive = 203
}

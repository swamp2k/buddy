using System.Text.Json;
using DesktopBuddy.Autonomy;
using Godot;

namespace DesktopBuddy.Desktop;

public enum DesktopScale
{
    Small,
    Normal,
    Large
}

public sealed class DesktopSettings
{
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public int? PositionX { get; set; }
    public int? PositionY { get; set; }
    public DesktopScale Scale { get; set; } = DesktopScale.Normal;
    public BehaviourContextMode Context { get; set; } = BehaviourContextMode.Ambient;
    public global::DesktopBuddy.Context.ContextSelectionMode ContextSelection { get; set; } = global::DesktopBuddy.Context.ContextSelectionMode.Automatic;
    public BehaviourContextMode? ManualContext { get; set; }
    public ActivityDensity Density { get; set; } = ActivityDensity.Calm;
    public bool Paused { get; set; }
    public int FpsCap { get; set; } = 30;

    public static DesktopSettings Load() => Load(reset: false, out _);

    public static DesktopSettings Load(bool reset, out string loadState)
    {
        var path = "user://desktop_settings.json";
        if (reset)
        {
            loadState = "reset by --reset-desktop-settings";
            return new DesktopSettings();
        }
        if (!Godot.FileAccess.FileExists(path))
        {
            loadState = "no saved settings";
            return new DesktopSettings();
        }

        try
        {
            using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            var settings = JsonSerializer.Deserialize<DesktopSettings>(file.GetAsText());
            if (settings is null)
            {
                loadState = $"incompatible settings schema={settings?.SchemaVersion.ToString() ?? "missing"}; reset to schema={CurrentSchemaVersion}";
                return new DesktopSettings();
            }
            if (settings.SchemaVersion == 2)
            {
                settings.SchemaVersion = CurrentSchemaVersion;
                settings.ContextSelection = global::DesktopBuddy.Context.ContextSelectionMode.Manual;
                settings.ManualContext = settings.Context;
            }
            else if (settings.SchemaVersion != CurrentSchemaVersion)
            {
                loadState = $"incompatible settings schema={settings.SchemaVersion}; reset to schema={CurrentSchemaVersion}";
                return new DesktopSettings();
            }

            loadState = settings.PositionX is not null && settings.PositionY is not null
                ? "valid saved position"
                : "saved settings without position";
            return settings;
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Desktop settings could not be read; using safe defaults. {exception.Message}");
            loadState = "unreadable settings; reset to defaults";
            return new DesktopSettings();
        }
    }

    public void Save()
    {
        try
        {
            using var file = Godot.FileAccess.Open("user://desktop_settings.json", Godot.FileAccess.ModeFlags.Write);
            if (file is null)
            {
                GD.PushWarning("Desktop settings could not be saved because the Godot user-data path is unavailable.");
                return;
            }
            file.StoreString(JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Desktop settings could not be saved: {exception.Message}");
        }
    }
}

public static class DesktopPositionPolicy
{
    public const int HorizontalMargin = 28;
    public const int VerticalMargin = 12;

    public static int HeightFor(DesktopScale scale) => scale switch
    {
        DesktopScale.Small => 112,
        DesktopScale.Large => 220,
        _ => 156
    };

    public static Vector2I Resolve(Vector2I? savedPosition, Vector2I windowSize, IReadOnlyList<Rect2I> usableScreens)
    {
        if (usableScreens.Count == 0)
        {
            return Vector2I.Zero;
        }

        var screen = usableScreens[0];
        if (savedPosition is { } position)
        {
            screen = usableScreens.FirstOrDefault(candidate => Intersects(position, windowSize, candidate));
            if (screen.Size == Vector2I.Zero)
            {
                screen = usableScreens[0];
            }
            else
            {
                return Clamp(position, windowSize, screen);
            }
        }

        return new Vector2I(
            screen.Position.X + Math.Max(8, screen.Size.X - windowSize.X - HorizontalMargin),
            screen.Position.Y + Math.Max(8, screen.Size.Y - windowSize.Y - VerticalMargin));
    }

    public static Vector2I Clamp(Vector2I position, Vector2I windowSize, Rect2I usableScreen) => new(
        Mathf.Clamp(position.X, usableScreen.Position.X, Math.Max(usableScreen.Position.X, usableScreen.End.X - windowSize.X)),
        Mathf.Clamp(position.Y, usableScreen.Position.Y, Math.Max(usableScreen.Position.Y, usableScreen.End.Y - windowSize.Y)));

    private static bool Intersects(Vector2I position, Vector2I size, Rect2I rect) =>
        position.X + size.X > rect.Position.X + 24 && position.X < rect.End.X - 24 &&
        position.Y + size.Y > rect.Position.Y + 24 && position.Y < rect.End.Y - 24;
}

public static class DesktopInteractionPolicy
{
    public static Vector2[] MouseRegion(Vector2I size, bool clickThrough) => clickThrough
        ? new[] { new Vector2(2, 2), new Vector2(size.X - 2, 2), new Vector2(size.X - 2, size.Y - 2), new Vector2(2, size.Y - 2) }
        : Array.Empty<Vector2>();
}

using DesktopBuddy.Desktop;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private Control BuildDesktopModeInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 9);
        margin.AddChild(stack);
        var settings = DesktopSettings.Load();
        var savedPosition = settings.PositionX is { } x && settings.PositionY is { } y
            ? $"{x}, {y}"
            : "default bottom-right";
        stack.AddChild(MakeLabel("DESKTOP MODE", 11, Accent));
        stack.AddChild(MakeLabel("Character Lab active — Desktop Mode is not running in this process.", 11, TextMuted));
        stack.AddChild(MakeLabel(
            $"Saved position  {savedPosition}\n" +
            $"Scale           {settings.Scale}\n" +
            $"Click-through   passive by default; Move Buddy enables dragging\n" +
            $"Brain           {(_brain.Enabled ? "ON" : "OFF")}\n" +
            $"Context         {_brain.Context}\n" +
            $"Activity        {_brain.Density}",
            11,
            TextMuted));
        stack.AddChild(MakeButton("Launch Desktop Mode", () => GetTree().ChangeSceneToFile("res://scenes/desktop_buddy.tscn")));
        stack.AddChild(MakeLabel("Use --safe-mode to reset position and scale and disable transparency/topmost behavior.", 10, TextMuted));
        return panel;
    }
}

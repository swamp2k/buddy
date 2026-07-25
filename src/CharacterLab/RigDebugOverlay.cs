using Godot;

namespace DesktopBuddy.CharacterLab;

/// <summary>Character Lab-only visualization of runtime rig geometry.</summary>
public sealed partial class RigDebugOverlay : Node2D
{
    private static readonly Color AnchorColor = new("ffca6a");
    private static readonly Color BoundsColor = new("6ad6ff");
    private static readonly Color NameColor = new("f3f6f8");
    private static readonly Color SelectedColor = new("79c5bd");
    private readonly RuntimeRig _rig;

    public RigDebugOverlay(RuntimeRig rig)
    {
        _rig = rig;
        Name = "RigDebugOverlay";
        ZIndex = 4_096;
        ZAsRelative = false;
    }

    public bool ShowAnchors { get; set; }

    public bool ShowNames { get; set; }

    public bool ShowBounds { get; set; }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        foreach (var definition in _rig.Package.Rig.Nodes)
        {
            var node = _rig.Nodes[definition.Id];
            var anchor = ToLocal(node.ToGlobal(Vector2.Zero));
            var isSelected = definition.Id == _rig.SelectedNodeId;

            if (ShowAnchors)
            {
                DrawLine(anchor - new Vector2(7, 0), anchor + new Vector2(7, 0), AnchorColor, 2);
                DrawLine(anchor - new Vector2(0, 7), anchor + new Vector2(0, 7), AnchorColor, 2);
                DrawCircle(anchor, 3, AnchorColor);
            }

            if (ShowNames)
            {
                DrawString(ThemeDB.FallbackFont, anchor + new Vector2(9, -8), definition.Id,
                    HorizontalAlignment.Left, -1, 12, NameColor);
            }

            var visual = RuntimeRig.GetVisual(node);
            if (visual is not null && (ShowBounds || isSelected))
            {
                DrawVisualBounds(visual, isSelected ? SelectedColor : BoundsColor, isSelected ? 3 : 1);
            }

            if (isSelected && visual is null)
            {
                DrawCircle(anchor, 9, SelectedColor, false, 3);
            }
        }
    }

    private void DrawVisualBounds(Sprite2D visual, Color color, float width)
    {
        var rect = visual.GetRect();
        var points = new[]
        {
            ToLocal(visual.ToGlobal(rect.Position)),
            ToLocal(visual.ToGlobal(new Vector2(rect.End.X, rect.Position.Y))),
            ToLocal(visual.ToGlobal(rect.End)),
            ToLocal(visual.ToGlobal(new Vector2(rect.Position.X, rect.End.Y))),
            ToLocal(visual.ToGlobal(rect.Position))
        };
        DrawPolyline(points, color, width, true);
    }
}

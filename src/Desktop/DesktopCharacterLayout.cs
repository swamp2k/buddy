using DesktopBuddy.CharacterLab;
using Godot;

namespace DesktopBuddy.Desktop;

/// <summary>
/// Pure desktop layout calculations. These use Godot's window-pixel coordinate
/// system directly: DisplayServer already applies the monitor's DPI policy, so
/// multiplying by ScreenGetScale here would apply DPI a second time.
/// </summary>
public readonly record struct DesktopCharacterLayout(
    Rect2 LocalBounds,
    Vector2 RigScale,
    Vector2 RigPosition,
    Vector2I WindowSize,
    float ExpectedRenderedHeight);

public static class DesktopCharacterLayoutPolicy
{
    public const int SafePadding = 10;

    public static DesktopCharacterLayout Create(Rect2 localBounds, DesktopScale scale)
    {
        if (localBounds.Size.X <= 0 || localBounds.Size.Y <= 0)
        {
            throw new InvalidDataException($"Desktop character bounds must be positive, got {localBounds}.");
        }

        var expectedHeight = DesktopPositionPolicy.HeightFor(scale);
        var factor = expectedHeight / localBounds.Size.Y;
        var rigScale = Vector2.One * factor;
        var rigPosition = Vector2.One * SafePadding - localBounds.Position * factor;
        var contentSize = localBounds.Size * factor;
        var windowSize = new Vector2I(
            Mathf.CeilToInt(contentSize.X + SafePadding * 2),
            Mathf.CeilToInt(contentSize.Y + SafePadding * 2));
        return new DesktopCharacterLayout(localBounds, rigScale, rigPosition, windowSize, expectedHeight);
    }

    public static Rect2 MeasureUnscaledLocalBounds(RuntimeRig rig)
    {
        var originalPosition = rig.Position;
        var originalScale = rig.Scale;
        rig.Position = Vector2.Zero;
        rig.Scale = Vector2.One;
        try
        {
            return MeasureVisualBounds(rig, includeCanvasTransform: false);
        }
        finally
        {
            rig.Position = originalPosition;
            rig.Scale = originalScale;
        }
    }

    public static Rect2 MeasureRenderedBounds(RuntimeRig rig) => MeasureVisualBounds(rig, includeCanvasTransform: true);

    private static Rect2 MeasureVisualBounds(RuntimeRig rig, bool includeCanvasTransform)
    {
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        var foundVisual = false;
        foreach (var node in rig.Nodes.Values)
        {
            var visual = RuntimeRig.GetVisual(node);
            if (visual is null || !visual.Visible) continue;
            var rect = visual.GetRect();
            var transform = includeCanvasTransform
                ? visual.GetGlobalTransformWithCanvas()
                : visual.GetGlobalTransform();
            foreach (var point in new[]
            {
                rect.Position, rect.End,
                new Vector2(rect.End.X, rect.Position.Y),
                new Vector2(rect.Position.X, rect.End.Y)
            })
            {
                var transformed = transform * point;
                min = min.Min(transformed);
                max = max.Max(transformed);
            }
            foundVisual = true;
        }

        if (!foundVisual)
        {
            throw new InvalidDataException("The desktop character has no visible visuals to measure.");
        }

        return new Rect2(min, max - min);
    }
}

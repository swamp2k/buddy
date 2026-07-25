using DesktopBuddy.Attention;
using Godot;

namespace DesktopBuddy.CharacterLab;

/// <summary>Character Lab-only attention visualization and simulated target marker.</summary>
public sealed partial class AttentionDebugOverlay : Node2D
{
    private static readonly Color TargetColor = new("ffca6a");
    private static readonly Color EyeColor = new("79c5bd");
    private static readonly Color HeadColor = new("c48cff");
    private static readonly Color TextColor = new("eef3f2");
    private readonly EyeAttentionSystem _eyes;
    private readonly IAttentionTarget _target;

    public AttentionDebugOverlay(EyeAttentionSystem eyes, IAttentionTarget target)
    {
        _eyes = eyes;
        _target = target;
        Name = "AttentionDebugOverlay";
        ZIndex = 4_096;
        ZAsRelative = false;
    }

    public bool ShowTarget { get; set; }

    public bool ShowDebug { get; set; }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var reference = ToLocal(_eyes.AttentionReferenceGlobalPosition);
        if (ShowTarget && _target.IsActive)
        {
            var target = ToLocal(_target.GlobalPosition);
            DrawCircle(target, 12, new Color(TargetColor, 0.18f));
            DrawCircle(target, 7, TargetColor, false, 2.5f);
            DrawLine(target - new Vector2(15, 0), target + new Vector2(15, 0), TargetColor, 2);
            DrawLine(target - new Vector2(0, 15), target + new Vector2(0, 15), TargetColor, 2);

            if (ShowDebug)
            {
                DrawDashedLine(reference, target, new Color(TargetColor, 0.55f), 1.5f, 7);
            }
        }

        if (!ShowDebug)
        {
            return;
        }

        var mapping = _eyes.Configuration.Attention;
        var eyeEnd = reference + new Vector2(
            _eyes.DesiredAttentionDirection.X * mapping.NormalizationDistanceX * 0.32f,
            _eyes.DesiredAttentionDirection.Y * mapping.NormalizationDistanceY * 0.32f);
        var headEnd = reference + new Vector2(
            _eyes.CurrentHeadDirection.X * mapping.NormalizationDistanceX * 0.32f,
            _eyes.CurrentHeadDirection.Y * mapping.NormalizationDistanceY * 0.32f);

        DrawCircle(reference, 4, EyeColor);
        DrawLine(reference, eyeEnd, EyeColor, 3);
        DrawCircle(eyeEnd, 5, EyeColor, false, 2);
        DrawLine(reference, headEnd, HeadColor, 2);
        DrawCircle(headEnd, 7, HeadColor, false, 2);
        DrawString(
            ThemeDB.FallbackFont,
            reference + new Vector2(12, 28),
            $"target {_eyes.DesiredAttentionDirection.X:+0.00;-0.00;0.00}, {_eyes.DesiredAttentionDirection.Y:+0.00;-0.00;0.00}",
            HorizontalAlignment.Left,
            -1,
            12,
            TextColor);
    }
}

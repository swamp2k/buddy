using Godot;

namespace DesktopBuddy.Attention;

public enum AttentionTargetSource
{
    Environment,
    Imaginary,
    Self,
    Offscreen
}

/// <summary>
/// A world-space point that can hold the character's attention. The eye and
/// head systems deliberately treat environment, imaginary, self, and offscreen
/// targets identically.
/// </summary>
public interface IAttentionTarget
{
    bool IsActive { get; }

    Vector2 GlobalPosition { get; }

    AttentionTargetSource Source { get; }
}

public sealed class MutableAttentionTarget : IAttentionTarget
{
    public bool IsActive { get; set; }

    public Vector2 GlobalPosition { get; set; }

    public AttentionTargetSource Source { get; set; } = AttentionTargetSource.Environment;
}

public sealed class InternalAttentionTarget : IAttentionTarget
{
    private readonly Func<string, Vector2?> _semanticPosition;
    private Vector2 _position;
    private Vector2 _segmentStart;
    private Vector2 _segmentEnd;
    private float _segmentDuration;
    private float _segmentElapsed;
    private string? _attachedRole;
    private Vector2 _attachmentOffset;
    private string _easing = "linear";

    public InternalAttentionTarget(Func<string, Vector2?> semanticPosition)
    {
        _semanticPosition = semanticPosition;
    }

    public bool IsActive { get; private set; }

    public AttentionTargetSource Source { get; private set; } = AttentionTargetSource.Imaginary;

    public Vector2 GlobalPosition =>
        _attachedRole is not null && _semanticPosition(_attachedRole) is { } attached
            ? attached + _attachmentOffset
            : _position;

    public Vector2 Velocity { get; private set; }

    public string? AttachedRole => _attachedRole;

    public void Create(AttentionTargetSource source, Vector2 position)
    {
        Source = source;
        IsActive = true;
        _attachedRole = null;
        _position = position;
        _segmentStart = position;
        _segmentEnd = position;
        _segmentDuration = 0;
        _segmentElapsed = 0;
        Velocity = Vector2.Zero;
    }

    public bool Attach(string semanticRole, Vector2 offset)
    {
        if (_semanticPosition(semanticRole) is not { } position)
        {
            return false;
        }

        Source = AttentionTargetSource.Self;
        IsActive = true;
        _attachedRole = semanticRole;
        _attachmentOffset = offset;
        _position = position + offset;
        _segmentDuration = 0;
        _segmentElapsed = 0;
        Velocity = Vector2.Zero;
        return true;
    }

    public bool MoveTo(Vector2 position, float duration, string? easing)
    {
        if (!IsActive || _attachedRole is not null)
        {
            return false;
        }

        _segmentStart = _position;
        _segmentEnd = position;
        _segmentDuration = Mathf.Max(0.01f, duration);
        _segmentElapsed = 0;
        _easing = easing ?? "linear";
        Velocity = (_segmentEnd - _segmentStart) / _segmentDuration;
        return true;
    }

    public void Advance(float delta)
    {
        if (!IsActive || _attachedRole is not null || _segmentDuration <= 0 || delta <= 0)
        {
            return;
        }

        _segmentElapsed = Mathf.Min(_segmentElapsed + delta, _segmentDuration);
        var linear = _segmentElapsed / _segmentDuration;
        var weight = _easing switch
        {
            "ease_in_out" => linear * linear * (3 - (2 * linear)),
            "ease_out" => 1 - Mathf.Pow(1 - linear, 3),
            _ => linear
        };
        _position = _segmentStart.Lerp(_segmentEnd, weight);
        if (_segmentElapsed >= _segmentDuration)
        {
            _position = _segmentEnd;
            Velocity = Vector2.Zero;
        }
    }

    public void Release()
    {
        IsActive = false;
        _attachedRole = null;
        _segmentDuration = 0;
        _segmentElapsed = 0;
        Velocity = Vector2.Zero;
    }
}

using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.Expressions;

public sealed record ResolvedExpressionState(
    IReadOnlyDictionary<string, float> Channels,
    string MouthShape,
    IReadOnlyDictionary<string, float> ActiveWeights)
{
    public float GetChannel(string id, float fallback = 0) =>
        Channels.TryGetValue(id, out var value) ? value : fallback;
}

/// <summary>
/// Pure package-driven expression weight transitions and channel resolution.
/// It knows no rig node names and makes no autonomous expression decisions.
/// </summary>
public sealed partial class ExpressionManager : Node
{
    private sealed class Influence
    {
        public float Current;
        public float Start;
        public float Target;
        public float Elapsed;
        public float Duration;
        public long Sequence;
    }

    private readonly ExpressionLibrary _library;
    private readonly Dictionary<string, Influence> _influences = new(StringComparer.Ordinal);
    private long _sequence;
    private bool _holdNeutral;

    public ExpressionManager(ExpressionLibrary library)
    {
        _library = library;
        Name = "ExpressionManager";
        foreach (var id in library.Expressions.Keys)
        {
            _influences[id] = new Influence();
        }

        Resolved = Resolve();
    }

    public event Action<ResolvedExpressionState>? ResolvedChanged;

    public ExpressionLibrary Definitions => _library;

    public ResolvedExpressionState Resolved { get; private set; }

    public bool HoldNeutral
    {
        get => _holdNeutral;
        set
        {
            if (_holdNeutral == value)
            {
                return;
            }

            _holdNeutral = value;
            PublishResolved();
        }
    }

    public float TimeScale { get; set; } = 1f;

    public override void _Process(double delta) => Advance((float)delta * Mathf.Clamp(TimeScale, 0.01f, 4f));

    public bool SetExpression(string id, float weight)
    {
        if (!TryGet(id, out var definition, out var influence))
        {
            return false;
        }

        var target = Mathf.Clamp(weight, 0, 1);
        if (Mathf.IsEqualApprox(influence.Target, target))
        {
            return true;
        }

        influence.Start = influence.Current;
        influence.Target = target;
        influence.Elapsed = 0;
        influence.Duration = target > influence.Current
            ? definition.EnterDuration
            : definition.ExitDuration;
        influence.Sequence = ++_sequence;
        if (influence.Duration <= 0)
        {
            influence.Current = target;
            PublishResolved();
        }

        return true;
    }

    public bool SetExpressionImmediate(string id, float weight)
    {
        if (!TryGet(id, out _, out var influence))
        {
            return false;
        }

        var clamped = Mathf.Clamp(weight, 0, 1);
        influence.Current = clamped;
        influence.Start = clamped;
        influence.Target = clamped;
        influence.Elapsed = 0;
        influence.Duration = 0;
        influence.Sequence = ++_sequence;
        PublishResolved();
        return true;
    }

    public bool ClearExpression(string id) => SetExpression(id, 0);

    public bool ClearExpressionImmediate(string id) => SetExpressionImmediate(id, 0);

    public void ClearAllExpressions()
    {
        foreach (var id in _library.Expressions.Keys)
        {
            SetExpression(id, 0);
        }
    }

    public void ClearAllExpressionsImmediate()
    {
        foreach (var influence in _influences.Values)
        {
            influence.Current = 0;
            influence.Start = 0;
            influence.Target = 0;
            influence.Elapsed = 0;
            influence.Duration = 0;
        }

        PublishResolved();
    }

    public bool SetPreset(string id)
    {
        if (!_library.Expressions.ContainsKey(id))
        {
            return false;
        }

        ClearAllExpressions();
        return SetExpression(id, 1);
    }

    public float GetWeight(string id) =>
        _influences.TryGetValue(id, out var influence) ? influence.Current : 0;

    public float GetTargetWeight(string id) =>
        _influences.TryGetValue(id, out var influence) ? influence.Target : 0;

    /// <summary>Deterministic update entry point shared by Godot processing and smoke tests.</summary>
    public void Advance(float delta)
    {
        if (delta <= 0)
        {
            return;
        }

        var changed = false;
        foreach (var influence in _influences.Values)
        {
            if (Mathf.IsEqualApprox(influence.Current, influence.Target))
            {
                continue;
            }

            influence.Elapsed += delta;
            var progress = influence.Duration <= 0
                ? 1
                : Mathf.Clamp(influence.Elapsed / influence.Duration, 0, 1);
            var eased = progress * progress * (3 - 2 * progress);
            influence.Current = Mathf.Lerp(influence.Start, influence.Target, eased);
            if (progress >= 1)
            {
                influence.Current = influence.Target;
            }

            changed = true;
        }

        if (changed)
        {
            PublishResolved();
        }
    }

    private void PublishResolved()
    {
        Resolved = Resolve();
        ResolvedChanged?.Invoke(Resolved);
    }

    private ResolvedExpressionState Resolve()
    {
        var active = _influences
            .Where(pair => pair.Value.Current > 0.0001f)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Current, StringComparer.Ordinal);
        if (_holdNeutral)
        {
            return new ResolvedExpressionState(
                new Dictionary<string, float>(_library.BaseChannels, StringComparer.Ordinal),
                "neutral",
                active);
        }

        var channels = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var (channel, rule) in _library.ChannelRules)
        {
            var baseline = _library.BaseChannels.GetValueOrDefault(channel);
            var value = rule.Blend == "override"
                ? ResolveOverrideChannel(channel, baseline)
                : ResolveAdditiveChannel(channel, baseline);
            channels[channel] = Mathf.Clamp(value, rule.Minimum, rule.Maximum);
        }

        return new ResolvedExpressionState(channels, ResolveMouthShape(), active);
    }

    private float ResolveAdditiveChannel(string channel, float baseline)
    {
        var value = baseline;
        foreach (var (id, influence) in _influences)
        {
            if (influence.Current <= 0 || !_library.Expressions[id].Channels.TryGetValue(channel, out var target))
            {
                continue;
            }

            value += (target - baseline) * influence.Current;
        }

        return value;
    }

    private float ResolveOverrideChannel(string channel, float baseline)
    {
        var value = baseline;
        var groups = _influences
            .Where(pair => pair.Value.Current > 0 && _library.Expressions[pair.Key].Channels.ContainsKey(channel))
            .GroupBy(pair => _library.Expressions[pair.Key].Priority)
            .OrderBy(group => group.Key);

        foreach (var group in groups)
        {
            var totalWeight = group.Sum(pair => pair.Value.Current);
            if (totalWeight <= 0)
            {
                continue;
            }

            var target = group.Sum(pair =>
                _library.Expressions[pair.Key].Channels[channel] * pair.Value.Current) / totalWeight;
            value = Mathf.Lerp(value, target, Mathf.Clamp(totalWeight, 0, 1));
        }

        return value;
    }

    private string ResolveMouthShape()
    {
        var winner = _influences
            .Where(pair => pair.Value.Current >= 0.05f &&
                _library.Expressions[pair.Key].MouthShape is not null)
            .OrderByDescending(pair => _library.Expressions[pair.Key].Priority)
            .ThenByDescending(pair => pair.Value.Current)
            .ThenByDescending(pair => pair.Value.Sequence)
            .FirstOrDefault();
        return winner.Key is null ? "neutral" : _library.Expressions[winner.Key].MouthShape ?? "neutral";
    }

    private bool TryGet(string id, out ExpressionDefinition definition, out Influence influence)
    {
        if (_library.Expressions.TryGetValue(id, out definition!) &&
            _influences.TryGetValue(id, out influence!))
        {
            return true;
        }

        definition = null!;
        influence = null!;
        return false;
    }
}

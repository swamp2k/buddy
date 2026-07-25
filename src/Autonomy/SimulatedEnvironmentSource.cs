using DesktopBuddy.Attention;
using Godot;

namespace DesktopBuddy.Autonomy;

public sealed record SimulatedEnvironmentEvent(
    SimulatedEnvironmentEventType Type,
    float Strength,
    Vector2 Position,
    double Timestamp);

/// <summary>
/// Development-only source of fake environmental inputs. It updates context;
/// it never starts a behaviour or touches an animation system.
/// </summary>
public sealed partial class SimulatedEnvironmentSource : Node, IAttentionTarget
{
    private readonly EnvironmentSimulationConfiguration _configuration;
    private SeededRandom _random;
    private bool _isActive;
    private Vector2 _globalPosition;
    private double _elapsed;
    private double _nextTarget;
    private double _targetExpires;
    private double _nextTargetMove;
    private double _nextSuddenEvent;
    private double _nextPositiveEvent;
    private double _nextStimulationEvent;

    public SimulatedEnvironmentSource(EnvironmentSimulationConfiguration configuration, ulong seed)
    {
        _configuration = configuration;
        _random = new SeededRandom(seed ^ 0xa0761d6478bd642fUL);
        Name = "SimulatedEnvironmentSource";
        Reset(seed);
    }

    public event Action<SimulatedEnvironmentEvent>? EnvironmentEvent;

    public bool AutomaticSimulation { get; set; } = true;

    public Vector2 ReferencePosition { get; set; }

    public AttentionTargetSource Source => AttentionTargetSource.Environment;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
            {
                return;
            }

            _isActive = value;
            Emit(value
                ? SimulatedEnvironmentEventType.InterestingTargetAppeared
                : SimulatedEnvironmentEventType.TargetDisappeared, 1, _globalPosition);
            if (!value)
            {
                _nextTarget = _elapsed + Sample(_configuration.TargetIntervalMin, _configuration.TargetIntervalMax);
            }
        }
    }

    public Vector2 GlobalPosition
    {
        get => _globalPosition;
        set
        {
            var moved = _globalPosition.DistanceTo(value) > 8;
            _globalPosition = value;
            if (_isActive && moved)
            {
                Emit(SimulatedEnvironmentEventType.TargetMoved, 0.75f, value);
            }
        }
    }

    public double Elapsed => _elapsed;

    public override void _Process(double delta) => Advance((float)delta);

    public void Reset(ulong seed)
    {
        _random.Reset(seed ^ 0xa0761d6478bd642fUL);
        _elapsed = 0;
        _isActive = false;
        _globalPosition = ReferencePosition;
        _nextTarget = Sample(_configuration.TargetIntervalMin, _configuration.TargetIntervalMax);
        _targetExpires = double.PositiveInfinity;
        _nextTargetMove = double.PositiveInfinity;
        _nextSuddenEvent = Sample(_configuration.SuddenEventIntervalMin, _configuration.SuddenEventIntervalMax);
        _nextPositiveEvent = Sample(_configuration.PositiveEventIntervalMin, _configuration.PositiveEventIntervalMax);
        _nextStimulationEvent = Sample(_configuration.StimulationEventIntervalMin, _configuration.StimulationEventIntervalMax);
    }

    public void Advance(float delta)
    {
        if (delta <= 0)
        {
            return;
        }

        _elapsed += delta;
        if (!AutomaticSimulation)
        {
            return;
        }

        if (!_isActive && _elapsed >= _nextTarget)
        {
            _globalPosition = SampleTargetPosition();
            _isActive = true;
            _targetExpires = _elapsed + Sample(_configuration.TargetDurationMin, _configuration.TargetDurationMax);
            _nextTargetMove = _elapsed + Sample(_configuration.TargetMoveIntervalMin, _configuration.TargetMoveIntervalMax);
            Emit(SimulatedEnvironmentEventType.InterestingTargetAppeared, 1, _globalPosition);
        }
        else if (_isActive && _elapsed >= _targetExpires)
        {
            IsActive = false;
        }
        else if (_isActive && _elapsed >= _nextTargetMove)
        {
            _globalPosition = SampleTargetPosition();
            _nextTargetMove = _elapsed + Sample(_configuration.TargetMoveIntervalMin, _configuration.TargetMoveIntervalMax);
            Emit(SimulatedEnvironmentEventType.TargetMoved, 0.75f, _globalPosition);
        }

        if (_elapsed >= _nextSuddenEvent)
        {
            Trigger(SimulatedEnvironmentEventType.SuddenEvent, 1);
            _nextSuddenEvent = _elapsed + Sample(_configuration.SuddenEventIntervalMin, _configuration.SuddenEventIntervalMax);
        }

        if (_elapsed >= _nextPositiveEvent)
        {
            Trigger(SimulatedEnvironmentEventType.PositiveEvent, Sample(0.55f, 0.9f));
            _nextPositiveEvent = _elapsed + Sample(_configuration.PositiveEventIntervalMin, _configuration.PositiveEventIntervalMax);
        }

        if (_elapsed >= _nextStimulationEvent)
        {
            Trigger(SimulatedEnvironmentEventType.StimulationChanged, Sample(0.25f, 0.75f));
            _nextStimulationEvent = _elapsed + Sample(_configuration.StimulationEventIntervalMin, _configuration.StimulationEventIntervalMax);
        }
    }

    public void Trigger(SimulatedEnvironmentEventType type, float strength = 1)
    {
        strength = Mathf.Clamp(strength, 0, 1);
        switch (type)
        {
            case SimulatedEnvironmentEventType.InterestingTargetAppeared:
                if (!_isActive)
                {
                    _globalPosition = SampleTargetPosition();
                    _isActive = true;
                    _targetExpires = _elapsed + Sample(_configuration.TargetDurationMin, _configuration.TargetDurationMax);
                    _nextTargetMove = _elapsed + Sample(_configuration.TargetMoveIntervalMin, _configuration.TargetMoveIntervalMax);
                    Emit(type, strength, _globalPosition);
                }
                break;
            case SimulatedEnvironmentEventType.TargetMoved:
                if (_isActive)
                {
                    _globalPosition = SampleTargetPosition();
                    Emit(type, strength, _globalPosition);
                }
                break;
            case SimulatedEnvironmentEventType.TargetDisappeared:
                IsActive = false;
                break;
            default:
                Emit(type, strength, _globalPosition);
                break;
        }
    }

    private void Emit(SimulatedEnvironmentEventType type, float strength, Vector2 position) =>
        EnvironmentEvent?.Invoke(new SimulatedEnvironmentEvent(type, strength, position, _elapsed));

    private Vector2 SampleTargetPosition()
    {
        var x = Sample(-_configuration.HorizontalRange, _configuration.HorizontalRange);
        if (Mathf.Abs(x) < 75)
        {
            x = x < 0 ? -75 : 75;
        }

        return ReferencePosition + new Vector2(x, Sample(-_configuration.VerticalRange, _configuration.VerticalRange * 0.55f));
    }

    private float Sample(float minimum, float maximum) => _random.Range(minimum, maximum);
}

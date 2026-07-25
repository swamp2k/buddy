using DesktopBuddy.Animation;
using DesktopBuddy.Attention;
using DesktopBuddy.Autonomy;
using DesktopBuddy.Behaviours;
using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using DesktopBuddy.Expressions;
using Godot;

namespace DesktopBuddy.Runtime;

/// <summary>
/// The package-driven character runtime shared by Character Lab and Desktop Mode.
/// It deliberately contains no development UI or desktop-window policy.
/// </summary>
public sealed class CharacterRuntime
{
    private CharacterRuntime(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        SimulatedEnvironmentSource environment,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        ArmMotionSystem arms,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        ExpressionRigDriver expressionDriver,
        BehaviourRunner behaviours,
        BehaviourBrain brain)
    {
        Package = package;
        Rig = rig;
        Environment = environment;
        Eyes = eyes;
        Motion = motion;
        Arms = arms;
        Secondary = secondary;
        Expressions = expressions;
        ExpressionDriver = expressionDriver;
        Behaviours = behaviours;
        Brain = brain;
    }

    public LoadedCharacterPackage Package { get; }
    public RuntimeRig Rig { get; }
    public SimulatedEnvironmentSource Environment { get; }
    public EyeAttentionSystem Eyes { get; }
    public CoreMotionSystem Motion { get; }
    public ArmMotionSystem Arms { get; }
    public SecondaryMotionSystem Secondary { get; }
    public ExpressionManager Expressions { get; }
    public ExpressionRigDriver ExpressionDriver { get; }
    public BehaviourRunner Behaviours { get; }
    public BehaviourBrain Brain { get; }

    public static CharacterRuntime Load(string manifestPath, ulong seed, Action? inspectInterestFaded = null)
    {
        var package = CharacterPackageLoader.Load(manifestPath);
        var rig = new RuntimeRig(package);
        var environment = new SimulatedEnvironmentSource(
            package.Autonomy?.EnvironmentSimulation
                ?? throw new InvalidDataException("The loaded character package has no environment simulation configuration."),
            seed);
        rig.AddChild(environment);

        var expressions = new ExpressionManager(package.ExpressionDefinitions
            ?? throw new InvalidDataException("The loaded character package has no expression definitions."));
        rig.AddChild(expressions);

        var eyes = new EyeAttentionSystem(rig);
        eyes.TargetProvider = environment;
        rig.AddChild(eyes);

        var motion = new CoreMotionSystem(rig);
        motion.TargetProvider = environment;
        if (inspectInterestFaded is not null)
        {
            motion.InspectInterestFaded += inspectInterestFaded;
        }
        rig.AddChild(motion);

        var arms = new ArmMotionSystem(rig);
        rig.AddChild(arms);
        var secondary = new SecondaryMotionSystem(rig);
        rig.AddChild(secondary);
        var expressionDriver = new ExpressionRigDriver(rig, expressions, eyes, motion, secondary);
        rig.AddChild(expressionDriver);
        var behaviours = new BehaviourRunner(
            package.BehaviourDefinitions
                ?? throw new InvalidDataException("The loaded character package has no behaviour definitions."),
            eyes, motion, arms, secondary, expressions,
            role => rig.TryGetSemanticGlobalPosition(role, out var position) ? position : null)
        {
            TargetProvider = environment
        };
        rig.AddChild(behaviours);
        var brain = new BehaviourBrain(
            package.Autonomy ?? throw new InvalidDataException("The loaded character package has no autonomy configuration."),
            package.Personality ?? throw new InvalidDataException("The loaded character package has no personality configuration."),
            environment, behaviours, expressions, seed);
        rig.AddChild(brain);
        return new CharacterRuntime(package, rig, environment, eyes, motion, arms, secondary, expressions,
            expressionDriver, behaviours, brain);
    }

    public void Pause()
    {
        DesktopRuntimeControls.Pause(Brain, Environment, Behaviours, Motion, Arms, Secondary);
    }

    public void Resume()
    {
        DesktopRuntimeControls.Resume(Brain, Environment);
    }
}

public static class DesktopRuntimeControls
{
    public static void Pause(BehaviourBrain brain, SimulatedEnvironmentSource environment, BehaviourRunner behaviours,
        CoreMotionSystem motion, ArmMotionSystem arms, SecondaryMotionSystem secondary)
    {
        brain.Enabled = false;
        environment.AutomaticSimulation = false;
        behaviours.Reset();
        motion.Settle();
        arms.ResetMotion();
        secondary.AntennaReset();
    }

    public static void Resume(BehaviourBrain brain, SimulatedEnvironmentSource environment)
    {
        environment.AutomaticSimulation = true;
        brain.Enabled = true;
    }
}

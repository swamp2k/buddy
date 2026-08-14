using System.Text.Json;
using DesktopBuddy.Animation;
using DesktopBuddy.Autonomy;
using DesktopBuddy.Behaviours;
using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using DesktopBuddy.Runtime;
using DesktopBuddy.Context;
using Godot;

namespace DesktopBuddy.Desktop;

/// <summary>Deterministic desktop policy coverage run by the normal headless smoke suite.</summary>
public static class DesktopModeValidation
{
    public static int Validate(LoadedCharacterPackage package, RuntimeRig rig, SimulatedEnvironmentSource environment,
        BehaviourRunner behaviours, BehaviourBrain brain, CoreMotionSystem motion, ArmMotionSystem arms,
        SecondaryMotionSystem secondary)
    {
        var checks = 0;
        Require(ReferenceEquals(rig.Package, package), "Desktop and Character Lab did not receive the same loaded package runtime.");
        checks++;
        var screens = new[] { new Rect2I(0, 0, 1920, 1040), new Rect2I(-1280, 0, 1280, 1024) };
        var normalSize = new Vector2I(120, DesktopPositionPolicy.HeightFor(DesktopScale.Normal));
        Require(DesktopPositionPolicy.Resolve(new Vector2I(400, 300), normalSize, screens) == new Vector2I(400, 300),
            "A valid saved desktop position was not restored.");
        Require(DesktopPositionPolicy.Resolve(new Vector2I(90000, 90000), normalSize, screens).X >= 0,
            "Invalid saved coordinates were not recovered to a visible monitor.");
        checks += 2;
        Require(DesktopPositionPolicy.HeightFor(DesktopScale.Small) < DesktopPositionPolicy.HeightFor(DesktopScale.Normal) &&
                DesktopPositionPolicy.HeightFor(DesktopScale.Normal) < DesktopPositionPolicy.HeightFor(DesktopScale.Large),
            "Desktop scale heights are not ordered Small, Normal, Large.");
        var layout = DesktopCharacterLayoutPolicy.Create(new Rect2(-10, -20, 100, 200), DesktopScale.Normal);
        Require(layout.ExpectedRenderedHeight is >= 140 and <= 170 &&
                Mathf.IsEqualApprox(layout.RigScale.Y, 0.78f) && layout.WindowSize == new Vector2I(98, 176),
            "Normal desktop layout did not derive its physical target size and padded window from local character bounds.");
        Require(layout.RigPosition.IsEqualApprox(new Vector2(17.8f, 25.6f)),
            "Desktop layout did not center local character bounds inside its padded window.");
        checks += 3;
        var initialRigScale = rig.Scale;
        rig.Scale = new Vector2(0.24f, 0.24f);
        var isolatedBounds = DesktopCharacterLayoutPolicy.MeasureUnscaledLocalBounds(rig);
        rig.Scale = initialRigScale;
        Require(isolatedBounds.Size.X > 0 && isolatedBounds.Size.Y > 0,
            "Desktop local bounds measurement leaked the Character Lab preview scale.");
        checks++;
        var saved = new DesktopSettings { SchemaVersion = DesktopSettings.CurrentSchemaVersion, PositionX = -900, PositionY = 440, Scale = DesktopScale.Large, Context = BehaviourContextMode.Ambient, Density = ActivityDensity.Calm };
        var restored = JsonSerializer.Deserialize<DesktopSettings>(JsonSerializer.Serialize(saved))!;
        Require(restored.SchemaVersion == DesktopSettings.CurrentSchemaVersion && restored.PositionX == -900 && restored.PositionY == 440 && restored.Scale == DesktopScale.Large,
            "Desktop position or scale did not persist through settings serialization.");
        checks += 2;
        Require(DesktopInteractionPolicy.MouseRegion(normalSize, true).Length == 4 &&
                DesktopInteractionPolicy.MouseRegion(normalSize, false).Length == 0,
            "Click-through interaction regions did not change correctly.");
        checks++;
        behaviours.RunBehaviour(behaviours.Definitions.Behaviours.Keys.First());
        DesktopRuntimeControls.Pause(brain, environment, behaviours, motion, arms, secondary);
        Require(!brain.Enabled && !environment.AutomaticSimulation && !behaviours.IsRunning,
            "Pause did not cancel active behaviour and stop autonomous simulation.");
        DesktopRuntimeControls.Resume(brain, environment);
        Require(brain.Enabled && environment.AutomaticSimulation, "Resume did not restore autonomy.");
        checks += 2;
        Require(Enum.GetValues<DesktopTrayAction>().ToHashSet().IsSupersetOf(new[]
            { DesktopTrayAction.ShowLab, DesktopTrayAction.Pause, DesktopTrayAction.Resume, DesktopTrayAction.Move,
              DesktopTrayAction.ResetPosition, DesktopTrayAction.Small, DesktopTrayAction.Normal, DesktopTrayAction.Large,
              DesktopTrayAction.ContextAutomatic, DesktopTrayAction.ContextAmbient, DesktopTrayAction.ContextFocused, DesktopTrayAction.ContextActiveGameplay,
              DesktopTrayAction.ContextMediaWatching, DesktopTrayAction.ContextSleepNight, DesktopTrayAction.DensityVeryCalm,
              DesktopTrayAction.DensityCalm, DesktopTrayAction.DensityNormal, DesktopTrayAction.DensityActive, DesktopTrayAction.Exit }),
            "The required tray actions are not all represented.");
        Require(Enum.GetValues<DesktopTrayAction>().Select(action => (int)action).Distinct().Count() ==
                Enum.GetValues<DesktopTrayAction>().Length,
            "Tray actions must use unique menu IDs.");
        checks += 2;
        checks += ContextDetectionValidation.Validate();
        return checks;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}

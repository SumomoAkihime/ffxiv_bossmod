using System.Globalization;

namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class StayCloseToTarget(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Tracks
    {
        Range
    }

    public enum RangeDefinition
    {
        None,
        OnHitbox = ProximityRange.OnHitbox
    }

    public static RotationModuleDefinition Definition()
    {
        RotationModuleDefinition def = new("Misc AI: Stay within range of target", "Module for use by AutoDuty preset.", "AI", "veyn", RotationModuleQuality.Basic, new(~0ul), 1000, CanUseWhileRoleplaying: true, PvP: PvPCompatibility.Any);

        var configRef = def.Define(Tracks.Range).As<RangeDefinition>("range", "Range to target", renderer: typeof(FakeFloatRenderer));

        ProximityRange.Define(configRef);

        return def;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        if (primaryTarget != null)
            ProximityRange.AddGoal(Hints, primaryTarget, strategy.Option(Tracks.Range).Value.Option, 0.5f);
    }
}

// Both AutoDuty tracks use option names on the wire. Keep existing numeric indices
// 1..290 for 1.1..30.0, and reserve zero for a missing override in presets.
internal static class ProximityRange
{
    public const int OneYalm = 291;
    public const int OnHitbox = 292;

    public static void Define<T>(RotationModuleDefinition.ConfigRef<T> track) where T : Enum
    {
        track.AddOption(EnumCast.FromInt32<T>(0), "No distance preference");
        for (var i = 1; i < OneYalm; ++i)
            track.AddOption(EnumCast.FromInt32<T>(i), internalNameOverride: Distance(i).ToString(CultureInfo.InvariantCulture));
        track.AddOption(EnumCast.FromInt32<T>(OneYalm), internalNameOverride: "1");
        track.AddOption(EnumCast.FromInt32<T>(OnHitbox), "Stay on edge of hitbox (+/- 1 unit)");
    }

    public static float Distance(int option) => option == OneYalm ? 1f : (option + 10) / 10f;
    public static int Option(int tenths) => tenths == 10 ? OneYalm : tenths - 10;

    public static bool IsModule(Type type) => type == typeof(StayCloseToTarget) || type == typeof(StayCloseToPartyRole);

    public static void EndSession(Preset preset)
    {
        foreach (var module in preset.Modules)
            if (IsModule(module.Type))
                module.TransientSettings.Clear();
    }

    public static int Parse(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var distance)
            || distance is < 1 or > 30 || decimal.Round(distance, 1) != distance)
            return -1;
        return Option((int)(distance * 10));
    }

    public static void AddGoal(AIHints hints, Actor target, int option, float weight)
    {
        if (option == 0)
            return;

        var position = target.Position;
        var radius = target.HitboxRadius;
        if (option == OnHitbox)
            hints.GoalZones.Add(p => p.InDonut(position, radius - 1, radius + 1) ? 0.5f : 0);
        else
            hints.GoalZones.Add(AIHints.GoalSingleTarget(position, Distance(option) + radius, weight));
    }
}

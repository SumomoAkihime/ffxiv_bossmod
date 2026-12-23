namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class StayCloseToPartyRole(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Tracks
    {
        Role,
        Range
    }

    public enum RangeDefinition
    {
        None,
        OnHitbox = ProximityRange.OnHitbox
    }

    public static RotationModuleDefinition Definition()
    {
        RotationModuleDefinition def = new("Misc AI: Stay within range of party role", "Module for use by AutoDuty preset.", "AI", "erdelf", RotationModuleQuality.Basic, new(~0ul), 1000, CanUseWhileRoleplaying: true, PvP: PvPCompatibility.Any);

        var roleRef = def.Define(Tracks.Role).As<Role>("Role", "Role to stay close to");

        foreach (var role in Enum.GetValues<Role>())
        {
            roleRef.AddOption(role);
        }

        var rangeRef = def.Define(Tracks.Range).As<RangeDefinition>("range", "Range to ally", renderer: typeof(FakeFloatRenderer));

        ProximityRange.Define(rangeRef);

        return def;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        var role = strategy.Option(Tracks.Role).As<Role>();
        if (role != Role.None && role != Manager.Player?.Role)
        {
            Actor? roleActor = null;
            var party = World.Party.WithoutSlot(false, true);
            for (var i = 0; i < party.Length; ++i)
            {
                if (party[i].Role == role)
                {
                    roleActor = party[i];
                    break;
                }
            }
            if (roleActor != null)
                ProximityRange.AddGoal(Hints, roleActor, strategy.Option(Tracks.Range).Value.Option, 1f);
        }
    }
}

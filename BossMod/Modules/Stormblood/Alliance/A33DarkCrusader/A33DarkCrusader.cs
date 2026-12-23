namespace BossMod.Stormblood.Alliance.A33DarkCrusader;

public enum OID : uint
{
    Boss = 0x25E3, // R3.500, x1
    Nightstalker = 0x25E4, // R2.500, x3
    RuinsDweller = 0x25E7, // R2.800, x0 (spawn during fight)
    Helper = 0x233C, // R0.500, x10, Helper type
}

public enum AID : uint
{
    AutoAttack = 870, // Boss->player, no cast, single-target
    DarkRite = 14207, // Boss->self, 9.0s cast, single-target
    Triclip = 14212, // 25E7->player, no cast, single-target
    Noahionto = 14206, // Boss->self, 4.0s cast, range 40 circle
    InfernalWaveCast = 14208, // Boss->self, 1.5s cast, single-target
    InfernalWave = 14209, // Helper->self, 3.0s cast, range 40+R width 8 rect
}

class DarkRite(BossModule module) : Components.GenericTowers(module, damageType: AIHints.PredictedDamageType.None)
{
    public override void OnActorCreated(Actor actor)
    {
        var required = actor.OID switch { 0x1EAA7B => 2, 0x1EAA7C => 3, 0x1EAA7D => 4, _ => 0 };
        if (required != 0 && !Towers.Exists(t => t.ActorID == actor.InstanceID))
            Towers.Add(new(actor.Position, 3f, required, 8, activation: WorldState.FutureTime(8.6d), actorID: actor.InstanceID));
    }

    public override void OnActorEAnim(Actor actor, uint state)
    {
        // V1 stored parameter 1 as TimelineState. V2 packs it in the high word.
        var animation = state >> 16;
        if ((actor.OID, animation) is (0x1EAA7B, 0x0040 or 0x0004) or (0x1EAA7C, 0x0004) or (0x1EAA7D, 0x0400 or 0x0004))
            Towers.RemoveAll(t => t.ActorID == actor.InstanceID);
    }

    public override void OnActorDestroyed(Actor actor) => Towers.RemoveAll(t => t.ActorID == actor.InstanceID);
}

class Noahionto(BossModule module) : Components.RaidwideCast(module, (uint)AID.Noahionto);
class InfernalWave(BossModule module) : Components.SimpleAOEs(module, (uint)AID.InfernalWave, new AOEShapeRect(40, 4));

class A33DarkCrusaderStates : StateMachineBuilder
{
    public A33DarkCrusaderStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<DarkRite>()
            .ActivateOnEnter<Noahionto>()
            .ActivateOnEnter<InfernalWave>();
    }
}

[ModuleInfo(BossModuleInfo.Maturity.Contributed, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 636, NameID = 7950, SortOrder = 2)]
public class A33DarkCrusader(WorldState ws, Actor primary) : BossModule(ws, primary, new(-625.29f, -431.055f), new ArenaBoundsCircle(19.5f));

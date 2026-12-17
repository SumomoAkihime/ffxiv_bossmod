namespace BossMod.RealmReborn.Alliance.A15KingBehemoth;

public enum OID : uint
{
    Boss = 0x932, // R8.700, x1
    Helper = 0x933, // R0.500, x1
    IronGiant = 0x935, // R3.000, x0 (spawn during fight)
    Puroboros = 0x934, // R2.400, x0 (spawn during fight)

    Comet = 0x936
}

public enum AID : uint
{
    AutoAttack = 1461, // Boss/IronGiant->player, no cast, single-target
    GrandSword = 1785, // IronGiant->self, no cast, range 12+R 120-degree cone
    MagitekRay = 1787, // IronGiant->location, no cast, range 6 circle
    Comet = 768, // Comet->self
    CosmicShrapnel = 769, // Comet->self
    EclipticMeteor = 1756, // Boss->self, 10.0s cast, ???
    SelfDestruct = 1789, // Puroboros->self, 3.0s cast, range 6+R circle
}

class Comet(BossModule module) : BossComponent(module)
{
    private readonly DateTime[] _comets = new DateTime[PartyState.MaxAllies];

    public override void OnEventVFX(Actor actor, uint vfxID, ulong targetID)
    {
        if (vfxID == 298 && Raid.TryFindSlot(actor.InstanceID, out var slot))
            _comets[slot] = WorldState.FutureTime(12.1f);
    }

    public override void DrawArenaForeground(int pcSlot, Actor pc)
    {
        if (_comets[pcSlot] > WorldState.CurrentTime)
            Arena.ZoneCircleOutline(Module.PrimaryActor.Position, Module.PrimaryActor.HitboxRadius + 2.4f, Colors.Danger);

        Arena.Actors(Module.Enemies((uint)OID.Comet).Where(e => !e.IsDead), Colors.Object, true);
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (_comets[slot] > WorldState.CurrentTime)
            hints.Add("Drop comet outside boss!", actor.Position.InCircle(Module.PrimaryActor.Position, Module.PrimaryActor.HitboxRadius + 2.4f));
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (_comets[slot] > WorldState.CurrentTime)
            hints.AddForbiddenZone(new SDCircle(Module.PrimaryActor.Position, Module.PrimaryActor.HitboxRadius + 2.4f), _comets[slot]);
    }
}

class EclipticMeteor(BossModule module) : Components.GenericLineOfSightAOE(module, (uint)AID.EclipticMeteor, 100, false)
{
    private Actor? _source;
    private readonly List<Actor> _comets = [];

    private void Refresh()
    {
        Modify(_source?.Position, _comets.Where(a => !a.IsDestroyed && !a.IsDead && !a.Position.InCircle(Module.PrimaryActor.Position,
            Module.PrimaryActor.HitboxRadius + a.HitboxRadius)).Select(c => (c.Position, c.HitboxRadius)), NextExplosion);
        Safezones.Clear();
        if (_source != null)
            AddSafezone(NextExplosion);
    }

    private void Finish()
    {
        _source = null;
        Modify(null, []);
        Safezones.Clear();
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction)
        {
            _source = caster;
            NextExplosion = Module.CastFinishAt(spell);
            Refresh();
        }
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction && caster == _source)
            Finish();
    }

    public override void OnActorDestroyed(Actor actor)
    {
        if (actor == _source)
            Finish();
        if (_comets.Remove(actor))
            Refresh();
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.EclipticMeteor:
                ++NumCasts;
                Finish();
                break;
            case AID.CosmicShrapnel:
                _comets.Remove(caster);
                Refresh();
                break;
            case AID.Comet:
                if (!_comets.Contains(caster))
                    _comets.Add(caster);
                Refresh();
                break;
        }
    }
}

class SelfDestruct(BossModule module) : Components.SimpleAOEs(module, (uint)AID.SelfDestruct, 8.4f);

class A15KingBehemothStates : StateMachineBuilder
{
    public A15KingBehemothStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<EclipticMeteor>()
            .ActivateOnEnter<Comet>()
            .ActivateOnEnter<SelfDestruct>();
    }
}

[ModuleInfo(BossModuleInfo.Maturity.Contributed, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 92, NameID = 727)]
public class A15KingBehemoth(WorldState ws, Actor primary) : BossModule(ws, primary, new(-110, -368.35f), new ArenaBoundsCircle(29.5f));

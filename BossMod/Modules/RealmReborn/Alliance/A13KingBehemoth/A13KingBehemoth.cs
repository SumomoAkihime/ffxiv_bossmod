namespace BossMod.RealmReborn.Alliance.A13KingBehemoth;

class EclipticMeteor(BossModule module) : Components.CastLineOfSightAOE(module, (uint)AID.EclipticMeteor, 60f)
{
    private readonly List<Actor> _landed = [];

    public override ReadOnlySpan<Actor> BlockerActors() => CollectionsMarshal.AsSpan(_landed);

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        base.OnEventCast(caster, spell);
        if (caster.OID != (uint)OID.Comet)
            return;
        if (spell.Action.ID == (uint)AID.Comet && !caster.IsDeadOrDestroyed && !_landed.Contains(caster)
            && !caster.Position.InCircle(Module.PrimaryActor.Position, Module.PrimaryActor.HitboxRadius + caster.HitboxRadius))
        {
            _landed.Add(caster);
            RefreshCover();
        }
        else if (spell.Action.ID == (uint)AID.CosmicShrapnel && _landed.Remove(caster))
            RefreshCover();
    }

    public override void Update()
    {
        if (_landed.RemoveAll(a => a.IsDeadOrDestroyed) != 0)
            RefreshCover();
    }

    public override void OnActorDestroyed(Actor actor)
    {
        if (_landed.Remove(actor))
            RefreshCover();
    }

    private void RefreshCover()
    {
        if (ActiveCaster == null)
            return;
        Refresh();
        Safezones.Clear();
        AddSafezone(NextExplosion);
    }
}

class SelfDestruct(BossModule module) : Components.SimpleAOEs(module, (uint)AID.SelfDestruct, 8.4f);
sealed class Trounce(BossModule module) : Components.SimpleAOEs(module, (uint)AID.Trounce, new AOEShapeCone(108.7f, 30f.Degrees()));
sealed class WildHorn(BossModule module) : Components.Cleave(module, (uint)AID.WildHorn, new AOEShapeCone(18.7f, 60f.Degrees()));
sealed class GrandSword(BossModule module) : Components.Cleave(module, (uint)AID.GrandSword, new AOEShapeCone(15f, 60f.Degrees()), [(uint)OID.IronGiant]);
class CharybdisAOE(BossModule module) : Components.VoidzoneAtCastTarget(module, 6f, (uint)AID.CharybdisAOE, GetVoidzones, 0.1f)
{
    private static Actor[] GetVoidzones(BossModule module)
    {
        var enemies = module.Enemies((uint)OID.Charybdis);
        var count = enemies.Count;
        if (count == 0)
        {
            return [];
        }

        var voidzones = new Actor[count];
        var index = 0;
        for (var i = 0; i < count; ++i)
        {
            var z = enemies[i];
            if (z.EventState != 7)
            {
                voidzones[index++] = z;
            }
        }
        return voidzones[..index];
    }
}

[ModuleInfo(BossModuleInfo.Maturity.Contributed, Contributors = "xan (ported from upstream and modified by The Combat Reborn Team - Malediktus)", GroupType = BossModuleInfo.GroupType.CFC, GroupID = 92, NameID = 727)]
public class A13KingBehemoth(WorldState ws, Actor primary) : BossModule(ws, primary, new(-110, -380), new ArenaBoundsCircle(35))
{
    protected override void DrawEnemies(int pcSlot, Actor pc)
    {
        Arena.Actor(PrimaryActor);
        Arena.Actors(Enemies((uint)OID.IronGiant));
        Arena.Actors(Enemies((uint)OID.Puroboros));
    }
}

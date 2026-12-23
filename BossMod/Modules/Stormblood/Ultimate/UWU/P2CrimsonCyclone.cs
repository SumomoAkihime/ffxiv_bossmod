namespace BossMod.Stormblood.Ultimate.UWU;

// crimson cyclone has multiple variations:
// p2 first cast is a single charge along cardinal
// p2 second cast is two charges along both cardinals
// p2 third cast is four staggered charges, with different patterns depending on whether awakening happened (predicted from nail deaths)
// p4 predation is a single awakened charge along intercardinal
abstract class CrimsonCyclone(BossModule module, float predictionDelay, bool predictedRisky) : Components.GenericAOEs(module, (uint)AID.CrimsonCyclone)
{
    private readonly float _predictionDelay = predictionDelay;
    private readonly List<(AOEShape shape, WPos pos, Angle rot, DateTime activation)> _predicted = []; // note: there could be 1/2/4 predicted normal charges and 0 or 2 'cross' charges
    private readonly List<Actor> _casters = [];

    private readonly AOEShapeRect _shapeMain = new(49, 9, 5);
    private readonly AOEShapeRect _shapeCross = new(44.5f, 5, 0.5f);

    public virtual bool CastsPredicted => _predicted.Count > 0;

    private AOEInstance[] _aoesBuffer = [];
    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor)
    {
        var predictedCount = _predicted.Count <= 2 ? _predicted.Count : 0; // don't draw 4 predicted charges, it is pointless
        var casterCount = _casters.Count;
        var totalCount = predictedCount + casterCount;

        if (totalCount == 0)
        {
            return [];
        }

        var aoesLen = totalCount;
        if (_aoesBuffer.Length < aoesLen)
        {
            _aoesBuffer = new AOEInstance[aoesLen];
        }

        var aoes = _aoesBuffer;
        var index = 0;

        for (var i = 0; i < predictedCount; ++i)
        {
            var p = _predicted[i];
            aoes[index++] = new(p.shape, p.pos, p.rot, p.activation, risky: predictedRisky);
        }

        for (var i = 0; i < casterCount; ++i)
        {
            var c = _casters[i];
            aoes[index++] = new(_shapeMain, c.Position, c.CastInfo!.Rotation, Module.CastFinishAt(c.CastInfo));
        }
        return aoes.AsSpan(0, aoesLen);
    }

    public override void OnActorPlayActionTimelineEvent(Actor actor, ushort id)
    {
        if (NumCasts == 0 && actor.OID == (uint)OID.Ifrit && id == 0x1E43)
        {
            _predicted.Add((_shapeMain, actor.Position, actor.Rotation, WorldState.FutureTime(_predictionDelay)));
        }
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction)
        {
            if (NumCasts == 0)
            {
                _predicted.Clear();
            }

            _casters.Add(caster);
        }
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction)
        {
            _casters.Remove(caster);
            if (caster == ((UWU)Module).Ifrit() && caster.FindStatus((uint)SID.Woken) != null)
            {
                var act = WorldState.FutureTime(2.2d);
                var a45 = spell.Rotation + 45f.Degrees();
                var am45 = spell.Rotation - 45f.Degrees();
                _predicted.Add((_shapeCross, Arena.Center - 19.5f * a45.ToDirection(), a45, act));
                _predicted.Add((_shapeCross, Arena.Center - 19.5f * am45.ToDirection(), am45, act));
            }
        }
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        base.OnEventCast(caster, spell);
        if (spell.Action.ID == (uint)AID.CrimsonCycloneCross)
        {
            _predicted.Clear();
        }
    }
}

sealed class P2CrimsonCyclone(BossModule module) : CrimsonCyclone(module, 5.2f, false)
{
    private static readonly AOEShapeRect _line = new(49f, 9f);
    private static readonly AOEShapeRect _cross = new(25f, 5f, 25f);
    private readonly List<Actor> _sources = new(4);
    private readonly List<AOEInstance> _charges = new(4);
    private readonly List<AOEInstance> _crosses = new(2);
    private readonly List<AOEInstance> _visible = new(5);
    private readonly HashSet<ulong> _resolved = [];
    private Angle _safeStart;
    private int _solo = -1;
    public bool Ordered { get; private set; }
    public override bool CastsPredicted => Ordered ? _charges.Count + _crosses.Count != 0 : base.CastsPredicted;

    public override void OnActorPlayActionTimelineEvent(Actor actor, ushort id)
    {
        if (actor.OID != (uint)OID.Ifrit || id != 0x1E43 || NumCasts != 0 || Ordered || _sources.Contains(actor))
            return;
        _sources.Add(actor);
        base.OnActorPlayActionTimelineEvent(actor, id);
        // Only the four-charge intermission uses nail death order. Incomplete data keeps the standard cast telegraphs.
        if (_sources.Count != 4 || Module.FindComponent<P2AwakenedCharges>() == null ||
            Module.FindComponent<P2Nails>() is not { KilledOrder.Count: 4 } nails)
            return;

        var ranked = _sources.Select(source => (source, rank: nails.KilledOrder.FindIndex(
            nail => nail.InRect(source.Position, source.Rotation, 500f, 0f, 3f)))).ToArray();
        if (ranked.Any(entry => entry.rank < 0))
            return;

        Ordered = true;
        var ordered = ranked.OrderBy(entry => entry.rank).Select(entry => entry.source).ToArray();
        _safeStart = ordered[^1].Rotation;
        if (_safeStart.DistanceToAngle(nails.RelativeNorth).Abs().Deg > 90f)
            _safeStart += 180f.Degrees();
        foreach (var (slot, member) in Raid.WithSlot())
            if (member.FindStatus((uint)SID.SearingWind) != null)
            {
                _solo = slot;
                break;
            }

        if (Module.FindComponent<PartyPositioning>() is { } party)
        {
            party.Boss = null;
            party.DesiredPosition = null;
        }
        var next = WorldState.FutureTime(5.2d);
        foreach (var source in ordered)
        {
            _charges.Add(new(_line, source.Position, source.Rotation, next, actorID: source.InstanceID));
            if (source.FindStatus((uint)SID.Woken) != null)
            {
                var rotation = source.Rotation + 45f.Degrees();
                _crosses.Add(new(_cross, Arena.Center, rotation, next.AddSeconds(2.2d), Colors.Danger));
                _crosses.Add(new(_cross, Arena.Center, rotation + 90f.Degrees(), next.AddSeconds(2.2d), Colors.Danger));
            }
            next = next.AddSeconds(1.4d);
        }
    }

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor)
    {
        if (!Ordered)
            return base.ActiveAOEs(slot, actor);
        _visible.Clear();
        for (var i = Math.Min(_charges.Count, 3) - 1; i >= 0; --i)
        {
            var aoe = _charges[i];
            aoe.Color = i == 0 ? Colors.Danger : Colors.AOE;
            _visible.Add(aoe);
        }
        foreach (var cross in _crosses)
            if (_charges.Count == 0 || cross.Activation < _charges[0].Activation.AddSeconds(1))
                _visible.Add(cross);
        return CollectionsMarshal.AsSpan(_visible);
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (!Ordered)
            base.OnCastStarted(caster, spell);
        else if (spell.Action.ID == WatchedAction)
        {
            var index = _charges.FindIndex(a => a.ActorID == caster.InstanceID);
            if (index >= 0)
                _charges[index] = new(_line, caster.Position, spell.Rotation, Module.CastFinishAt(spell), actorID: caster.InstanceID);
        }
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if (!Ordered)
            base.OnCastFinished(caster, spell);
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if (!Ordered)
        {
            base.OnEventCast(caster, spell);
            return;
        }
        if (spell.Action.ID == (uint)AID.CrimsonCycloneCross)
        {
            _crosses.Clear();
            return;
        }
        if (spell.Action.ID != WatchedAction || _charges.Count == 0 || _resolved.Contains(caster.InstanceID))
            return;

        var index = _charges.FindIndex(a => a.ActorID == caster.InstanceID);
        if (index < 0)
            index = 0; // helper event without an Ifrit source
        _resolved.Add(_charges[index].ActorID);
        _charges.RemoveAt(index);
        if (++NumCasts == 4)
        {
            if (Module.FindComponent<PartyPositioning>() is { } party)
                party.Boss = ((UWU)Module).Ifrit();
            if (Module.FindComponent<BossPositioning>() is { } boss)
            {
                boss.DesiredRotation = 180f.Degrees();
                boss.DesiredPosition = Arena.Center + boss.DesiredRotation.Value.ToDirection() * 10f;
            }
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        base.AddAIHints(slot, actor, assignment, hints);
        if (!Ordered || NumCasts >= 3 || _charges.Count == 0)
            return;

        var safeMid = _safeStart + (slot == _solo ? 247.5f : 67.5f).Degrees();
        hints.AddForbiddenZone(new SDInvertedCone(Arena.Center, 30f, safeMid, 80f.Degrees()), DateTime.MaxValue);
        var next = _charges[0];
        hints.GoalZones.Add(AIHints.GoalProximity(next.Origin, 13f, 5f));
        hints.GoalZones.Add(AIHints.GoalProximity(next.Origin + next.Rotation.ToDirection() * 39f, 13f, 5f));
    }
}

sealed class P4CrimsonCyclone(BossModule module) : CrimsonCyclone(module, 8.1f, true); // predation: predicted charge is the real one, AI should dodge it early

sealed class P2AwakenedCharges(BossModule module) : BossComponent(module)
{
    private WPos? Spot(Actor actor)
    {
        if (Module.FindComponent<P2CrimsonCyclone>() is { Ordered: true } || Module.FindComponent<P2Nails>()?.LastNailPosition is not { } nail)
        {
            return null;
        }
        var dir = (nail - Arena.Center).Normalized() * 15f;
        return actor.FindStatus((uint)SID.SearingWind) != null ? Arena.Center - dir : Arena.Center + dir;
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (Spot(actor) is { } spot)
        {
            hints.GoalZones.Add(AIHints.GoalSingleTarget(spot, 3f, 1f));
        }
    }

    public override void DrawArenaForeground(int pcSlot, Actor pc)
    {
        if (Spot(pc) is { } spot)
        {
            Arena.AddCircleUnfilled(spot, 3f, Colors.Safe);
        }
    }
}

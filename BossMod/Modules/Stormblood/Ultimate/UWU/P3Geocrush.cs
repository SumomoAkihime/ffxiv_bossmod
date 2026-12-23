namespace BossMod.Stormblood.Ultimate.UWU;

sealed class P3Geocrush1(BossModule module) : Components.SimpleAOEs(module, (uint)AID.Geocrush1, 18f);

sealed class P3Geocrush2(BossModule module) : Components.GenericAOEs(module, (uint)AID.Geocrush2)
{
    private static readonly AOEShapeCircle _shape = new(24f);
    private readonly AOEInstance[] _aoe = new AOEInstance[1];
    private Actor? _titan;
    private WPos _start;
    private DateTime _timeline;
    private bool _casting;
    private bool _visible;

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor) => _visible ? _aoe : [];

    public override void OnActorPlayActionTimelineEvent(Actor actor, ushort id)
    {
        if (actor.OID != (uint)OID.Titan || id != 0x1E39 || _casting || _titan != null)
            return;
        _titan = actor;
        _start = actor.Position;
        _timeline = WorldState.CurrentTime;
    }

    public override void Update()
    {
        if (_casting || _titan == null)
            return;
        var activation = _timeline.AddSeconds(5.1d);
        if (_titan.IsDeadOrDestroyed || WorldState.CurrentTime > activation)
        {
            ClearPrediction();
            return;
        }
        // The turn is still settling when the animation starts. Snapshot its intended direction after 400 ms.
        if (_visible || WorldState.CurrentTime < _timeline.AddSeconds(0.4d))
            return;
        var dir = _titan.ActualRotation.ToDirection();
        var distance = Intersect.RayCircle(_start, dir, Arena.Center, 14f);
        if (distance < float.MaxValue)
        {
            _aoe[0] = new(_shape, _start + dir * distance, default, activation);
            _visible = true;
        }
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction)
        {
            _titan = caster;
            _casting = _visible = true;
            var origin = spell.LocXZ == default ? caster.Position : spell.LocXZ;
            _aoe[0] = new(_shape, origin, spell.Rotation, Module.CastFinishAt(spell));
            Arena.Bounds = new ArenaBoundsCircle(NumCasts == 0 ? 16f : 12f);
        }
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction && caster == _titan)
            ClearPrediction();
    }

    public override void OnActorDestroyed(Actor actor)
    {
        if (_titan == actor)
            ClearPrediction();
    }

    private void ClearPrediction()
    {
        _titan = null;
        _casting = _visible = false;
    }
}

sealed class P3GeocrushBury(BossModule module) : Components.GenericAOEs(module, (uint)AID.Bury)
{
    private readonly List<AOEInstance> _predicted = new(6);
    private static readonly AOEShapeCircle _shape = new(4.3f);

    public WPos? LastBoulder;

    // assuming proximity is true north
    private static readonly WDir[] _bombOffsets = [new(-5f, 5f), new(5f, 5f), new(-5f, 12f), new(5f, 12f), new(-11f, 11f), new(11f, 11f)];

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor) => CollectionsMarshal.AsSpan(_predicted);

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        switch (spell.Action.ID)
        {
            case (uint)AID.Bury:
                var pos = caster.Position;
                for (var i = _predicted.Count - 1; i >= 0; --i)
                {
                    if (_predicted[i].Origin.AlmostEqual(pos, 1f))
                    {
                        _predicted.RemoveAt(i);
                    }
                }
                if (_predicted.Count == 1)
                {
                    ref var last = ref CollectionsMarshal.AsSpan(_predicted)[0];
                    LastBoulder = last.Origin;
                    last.Activation = WorldState.FutureTime(8d);
                    last.Risky = false;
                }
                break;
            case (uint)AID.Burst:
                if (_predicted.Count == 1)
                {
                    CollectionsMarshal.AsSpan(_predicted)[0].Risky = true;
                }
                break;
            case (uint)AID.Geocrush2:
                var toN = (caster.Position - Arena.Center).ToAngle() - 180f.Degrees();
                var activation = WorldState.FutureTime(5.5d);
                for (var i = 0; i < _bombOffsets.Length; ++i)
                {
                    _predicted.Add(new(_shape, Arena.Center + _bombOffsets[i].Rotate(toN), default, activation));
                }
                break;
        }
    }
}

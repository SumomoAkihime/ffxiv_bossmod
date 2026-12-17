namespace BossMod.Stormblood.Ultimate.UCOB;

abstract class LiquidHellBase(BossModule module) : Components.VoidzoneAtCastTarget(module, 6f, (uint)AID.LiquidHell, m => m.Enemies((uint)OID.VoidzoneLiquidHell).Where(z => z.EventState != 7), 1.3d) // 1.8
{
    public DateTime NextCast;

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        base.OnEventCast(caster, spell);
        if (spell.Action.ID == (uint)AID.LiquidHell)
            NextCast = WorldState.FutureTime(1.2f);
    }

    public int NumSources => Sources(Module).Count();

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        foreach (var prediction in _predictedByEvent)
            if (prediction.time < WorldState.FutureTime(2.8d)) // upstream: 1s lookahead + 1.8s activation delay
                hints.AddForbiddenZone(new SDCircle(prediction.pos, 6f), prediction.time);

        foreach (var z in Sources(Module))
        {
            var shape = new SDCircle(z.Position, 6f);
            if (actor.Position.InCircle(z.Position, 6f))
            {
                hints.AddForbiddenZone(shape);
            }
            else
            {
                hints.TemporaryObstacles.Add(shape);
                hints.AddForbiddenZone(shape);
            }
        }
    }
}

sealed class LiquidHell(BossModule module) : LiquidHellBase(module);

sealed class P1LiquidHell(BossModule module) : LiquidHellBase(module)
{
    public override bool KeepOnPhaseChange => true;

    public enum BaitMode
    {
        None,
        Proximity,
        Random
    }

    BaitMode Mode;
    private readonly PartyRolesConfig _config = Service.Config.Get<PartyRolesConfig>();
    private readonly Hatch _hatch = module.FindComponent<Hatch>()!;
    private P1Fireball? _fireball;
    private readonly List<Actor> _neurolinks = module.Enemies((uint)OID.Neurolink);

    public BitMask Baiters;

    public void Reset(double delay, BaitMode mode)
    {
        Mode = mode;
        NextCast = WorldState.FutureTime(delay);
        NumCasts = 0;
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        base.OnEventCast(caster, spell);

        if (spell.Action.ID == WatchedAction)
        {
            NextCast = WorldState.FutureTime(1.2d);

            if (Mode == BaitMode.Random && !Baiters.Any())
            {
                var raid = Raid.WithSlot(false, true, true);
                var len = raid.Length;
                var targetPos = spell.TargetXZ;
                for (var i = 0; i < len; ++i)
                {
                    var p = raid[i];
                    if (p.Item2.Position.InCircle(targetPos, 1f))
                    {
                        Baiters.Set(p.Item1);
                    }
                }
            }
        }

        if (NumCasts >= 5)
        {
            NextCast = default;
            Mode = BaitMode.None;
            Baiters.Reset();
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        base.AddAIHints(slot, actor, assignment, hints);

        if (Mode == BaitMode.Proximity)
        {
            var assignments = _config.SlotsPerAssignment(Raid);

            if (assignments.Length == 0)
            {
                return;
            }

            bool isBaiter;

            var slotR1 = assignments[(int)PartyRolesConfig.Assignment.R1];
            if (_hatch.IsTarget(slotR1))
            {
                isBaiter = assignment == PartyRolesConfig.Assignment.H1;
            }
            else
            {
                isBaiter = assignment == PartyRolesConfig.Assignment.R1;
            }

            if (isBaiter)
            {
                hints.AddForbiddenZone(new SDCircle(Module.PrimaryActor.Position, 18f), NextCast);

                // encourage baiter to stay on the opposite half of the arena, because it tends to walk itself into a corner otherwise
                hints.AddForbiddenZone(new SDInvertedCone(Module.PrimaryActor.Position, 50f, Module.PrimaryActor.DirectionTo(Arena.Center).ToAngle(), 45f.Degrees()), DateTime.MaxValue);

                // encourage baiter to stay on arena edge if possible
                var center = Arena.Center;
                hints.GoalZones.Add(p => p.InDonut(center, 18, 22) ? 0.1f : 0);

                // don't drop on neurolinks
                var countN = _neurolinks.Count;
                for (var i = 0; i < countN; ++i)
                {
                    hints.AddForbiddenZone(new SDCircle(_neurolinks[i].Position, 7f), NextCast);
                }
            }
            else
            {
                hints.GoalZones.Add(AIHints.GoalSingleTarget(Module.PrimaryActor.Position, 16f, 0.1f));
            }
        }

        if (Mode == BaitMode.Random)
        {
            if (NumCasts == 0 && Module.PrimaryActor.TargetID != actor.InstanceID && !_hatch.IsTarget(slot) && assignment is not (PartyRolesConfig.Assignment.R1 or PartyRolesConfig.Assignment.MT))
            {
                hints.AddForbiddenZone(new SDCircle(Module.PrimaryActor.Position, 6f), NextCast);
            }
            if (_fireball == null)
            {
                var comp = Module.FindComponent<P1Fireball>();
                if (comp != null)
                {
                    _fireball = comp;
                }
                else
                {
                    return;
                }
            }
            if (Baiters[slot] && _fireball.Destination is var dest && dest != default)
            {
                hints.AddForbiddenZone(new SDInvertedCircle(dest, 11f), NextCast.AddSeconds(1.2d * (4 - NumCasts)));
                hints.AddForbiddenZone(new SDCircle(dest, 7f), NextCast);
            }
        }
    }

    public override PlayerPriority CalcPriority(int pcSlot, Actor pc, int playerSlot, Actor player, ref uint customColor) => Baiters[playerSlot] ? PlayerPriority.Danger : PlayerPriority.Irrelevant;

    public override void Update()
    {
        base.Update();

        if (Mode == BaitMode.Proximity)
        {
            var origin = Module.PrimaryActor.Position;

            var farthestSlot = -1;
            var farthestDistanceSq = -1f;
            var raid = Raid.WithSlot(false, true, true);
            var len = raid.Length;

            for (var i = 0; i < len; ++i)
            {
                var (slot, actor) = raid[i];
                var distanceSq = (actor.Position - origin).LengthSq();

                if (distanceSq > farthestDistanceSq)
                {
                    farthestDistanceSq = distanceSq;
                    farthestSlot = slot;
                }
            }

            Baiters = farthestSlot >= 0 ? BitMask.Build(farthestSlot) : default;
        }
    }
}


class P3LiquidHell : LiquidHellBase
{
    public P3LiquidHell(BossModule module) : base(module)
    {
        NextCast = module.WorldState.FutureTime(8.2f);
    }

    static readonly WPos[] FixedBaits = [new(9, 17), new(4.5f, 17.8f), new(-0.2f, 18), new(-4, 17.3f), new(-7.2f, 15.3f)];

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (assignment == PartyRolesConfig.Assignment.R1 && Module.Enemies(OID.Twintania).Any() && NumCasts < 5)
        {
            hints.AddForbiddenZone(new SDPrecisePosition(FixedBaits[NumCasts], new(0, 1), 0.5f, actor.Position, 0.1f), NextCast);
            return;
        }

        base.AddAIHints(slot, actor, assignment, hints);
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        base.OnEventCast(caster, spell);

        if (spell.Action.ID == WatchedAction)
            NextCast = WorldState.FutureTime(1.2f);

        if (NumCasts >= 5)
            NextCast = default;
    }
}

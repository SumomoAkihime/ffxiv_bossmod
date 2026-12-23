namespace BossMod.Dawntrail.Foray.ForkedTowerMagic.Normal.FTMN4Index;

public enum OID : uint
{
    Boss = 0x4B5F, // R7.5
    SummonedBomb = 0x4B60,
    HolyLance = 0x4B62,
    PropheticPhenomenon = 0x4B63,
    IceBall = 0x4B64,
    FireBall = 0x4B65,
    ThunderBall = 0x4B66,
    CataloguePhantom = 0x4B6F,
    FirePlatforms = 0x1EC008,
    IcePlatforms = 0x1EC009,
    ThunderPlatforms = 0x1EC00A,
    ExpansionFire = 0x1EC00B,
    ExpansionIce = 0x1EC00C,
    ExpansionThunder = 0x1EC00D,
    Helper = 0x233C
}

public enum AID : uint
{
    Flare = 48415, // Boss->self, raidwide visual
    RomeosBallad = 48385, // Helper->self, range 15 circle
    Aim = 48387, // Helper->self, range 11 circle
    OmniElements = 48394, // Boss->self, raidwide
    FireIV = 48396, // Helper->self, damages both fire platforms
    BlizzardIV = 48397, // Helper->self, damages both ice platforms
    ThunderIV = 48398, // Helper->self, damages both thunder platforms
    ElementaryChemistry = 48905, // Helper->self, 15x15 rect
    ShockwaveVisual = 48405, // HolyLance->self, knockback visual
    Shockwave = 48406, // Helper->self, range 15 circle, knockback 9
    Iainuki = 48389, // CataloguePhantom->self, range 30 60-degree cone
    WindSlash = 48391, // CataloguePhantom->self, range 30 60-degree cone
    AllConsumingFlames = 48420, // Helper->player, range 6 circle
    Starfall = 48413, // PropheticPhenomenon->self, range 10 circle
    Cleansing = 48414 // PropheticPhenomenon->self, range 3-15 donut
}

public enum SID : uint
{
    ProphecyShape = 2552 // Extra 1101 = circle, 1100 = donut
}

public enum IconID : uint
{
    AllConsumingFlames = 466
}

sealed class Bombs(BossModule module) : Components.Adds(module, (uint)OID.SummonedBomb, 2)
{
    private readonly FTMN4IndexConfig _config = Service.Config.Get<FTMN4IndexConfig>();

    public override void AddGlobalHints(Actor actor, GlobalHints hints)
    {
        if (ActiveActors.Count != 0)
        {
            hints.Add("优先击杀炸弹！");
        }
    }

    public override void DrawArenaForeground(int pcSlot, Actor pc)
    {
        base.DrawArenaForeground(pcSlot, pc);
        var actors = CollectionsMarshal.AsSpan(ActiveActors);
        var count = actors.Length;
        for (var i = 0; i < count; i++)
        {
            ref var actor = ref actors[i];
            Arena.ZoneCircleOutline(actor.Position, 2f);
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        var activeActors = ActiveActors;
        if (activeActors.Count != 0)
        {
            // prioritize adds if boss still healthy
            if (Module.PrimaryActor.HPRatio > 0.05f)
            {
                hints.PrioritizeTargetsByOID((uint)OID.SummonedBomb, 2);
                // ignore forced targetting if current target is a PC
                if (_config.ForceAddTargeting && WorldState.Actors.Find(actor.TargetID) is var target && target?.Type != ActorType.Player && target?.OID != (uint)OID.SummonedBomb)
                {
                    hints.ForcedTarget = activeActors.MinBy(actor.DistanceToHitbox);
                }
            }
        }
        else if (_config.ForceBossTargeting && WorldState.Actors.Find(actor.TargetID) == null)
        {
            hints.ForcedTarget = Module.PrimaryActor;
        }
    }
}
sealed class Flare(BossModule module) : Components.RaidwideCast(module, (uint)AID.Flare);
sealed class RomeosBallad(BossModule module) : Components.SimpleAOEs(module, (uint)AID.RomeosBallad, 15f)
{
    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (Module.FindComponent<Shockwave>()?.ActiveKnockbacks(slot, actor).Length == 0 && Module.FindComponent<Prophecy>()?.ActiveAOEs(slot, actor).Length == 0)
            base.AddHints(slot, actor, hints);
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (Module.FindComponent<Shockwave>()?.ActiveKnockbacks(slot, actor).Length == 0 && Module.FindComponent<Prophecy>()?.ActiveAOEs(slot, actor).Length == 0)
            base.AddAIHints(slot, actor, assignment, hints);
    }
}

sealed class Aim(BossModule module) : Components.SimpleAOEs(module, (uint)AID.Aim, 11f)
{
    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (Module.FindComponent<Shockwave>()?.ActiveKnockbacks(slot, actor).Length == 0 && Module.FindComponent<Prophecy>()?.ActiveAOEs(slot, actor).Length == 0)
            base.AddHints(slot, actor, hints);
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (Module.FindComponent<Shockwave>()?.ActiveKnockbacks(slot, actor).Length == 0 && Module.FindComponent<Prophecy>()?.ActiveAOEs(slot, actor).Length == 0)
            base.AddAIHints(slot, actor, assignment, hints);
    }
}
sealed class OmniElements(BossModule module) : Components.RaidwideCast(module, (uint)AID.OmniElements);
sealed class ElementaryChemistry(BossModule module) : Components.SimpleAOEs(module, (uint)AID.ElementaryChemistry, new AOEShapeRect(15f, 7.5f));
sealed class Iainuki(BossModule module) : Components.SimpleAOEs(module, (uint)AID.Iainuki, new AOEShapeCone(30f, 30f.Degrees()));
sealed class WindSlash(BossModule module) : Components.SimpleAOEs(module, (uint)AID.WindSlash, new AOEShapeCone(30f, 30f.Degrees()));
sealed class AllConsumingFlames(BossModule module) : Components.SpreadFromIcon(module,
    (uint)IconID.AllConsumingFlames, (uint)AID.AllConsumingFlames, 6f, 5.1d);

sealed class ArenaChanges(BossModule module) : BossComponent(module)
{
    public override void OnMapEffect(byte index, uint state)
    {
        if (index != 0)
            return;

        if (state == 0x00020001)
            SetBounds(Index.ExpandedBounds);
        else if (state == 0x00080004)
            SetBounds(Index.InitialBounds);
    }

    private void SetBounds(ArenaBoundsCustom bounds)
    {
        Arena.Bounds = bounds;
        Arena.Center = bounds.Center;
    }
}

sealed class ElementalPlatforms(BossModule module) : Components.GenericAOEs(module)
{
    private static readonly uint[] BallOIDs = [(uint)OID.IceBall, (uint)OID.FireBall, (uint)OID.ThunderBall];
    private readonly Dictionary<uint, DateTime> _activations = [];
    private readonly HashSet<uint> _resolved = [];
    private readonly List<(Angle Rotation, DateTime Activation)> _predictions = new(3);
    private readonly List<AOEInstance> _aoes = [];

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor)
    {
        _predictions.Clear();
        _aoes.Clear();
        foreach (var ballOID in BallOIDs)
        {
            var ball = Module.Enemies(ballOID).FirstOrDefault(ball => !ball.IsDestroyed);
            var marker = Module.Enemies(MarkerOID(ballOID)).FirstOrDefault(marker => !marker.IsDestroyed);
            if (ball == null)
            {
                _resolved.Remove(ballOID);
                continue;
            }
            if (marker == null || _resolved.Contains(ballOID))
                continue;

            if (!_activations.TryGetValue(ballOID, out var activation))
            {
                var start = Angle.FromDirection(ball.Position - Index.ArenaCenter);
                var clockwise1 = ClockwiseDistance(start, marker.Rotation);
                var clockwise2 = ClockwiseDistance(start, marker.Rotation + 180f.Degrees());
                var travel = Math.Min(clockwise1, clockwise2);
                activation = WorldState.FutureTime(6.45d + travel * 2.435d);
                _activations[ballOID] = activation;
            }

            _predictions.Add((marker.Rotation, activation));
        }

        if (_predictions.Count == 0)
            return [];

        var ordered = _predictions.OrderBy(prediction => prediction.Activation).ToList();
        var currentActivation = ordered[0].Activation;
        AddGroup(ordered.Where(prediction => Math.Abs((prediction.Activation - currentActivation).TotalSeconds) < 0.75d),
            currentActivation, Colors.Danger, true);

        var nextIndex = ordered.FindIndex(prediction => (prediction.Activation - currentActivation).TotalSeconds >= 0.75d);
        if (nextIndex >= 0)
        {
            var nextActivation = ordered[nextIndex].Activation;
            AddGroup(ordered.Where(prediction => Math.Abs((prediction.Activation - nextActivation).TotalSeconds) < 0.75d),
                nextActivation, Colors.AOE, false);
        }
        return CollectionsMarshal.AsSpan(_aoes);
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        var ballOID = spell.Action.ID switch
        {
            (uint)AID.BlizzardIV => (uint)OID.IceBall,
            (uint)AID.FireIV => (uint)OID.FireBall,
            (uint)AID.ThunderIV => (uint)OID.ThunderBall,
            _ => 0u
        };
        if (ballOID != 0u && _activations.Remove(ballOID))
            _resolved.Add(ballOID);
    }

    private void AddGroup(IEnumerable<(Angle Rotation, DateTime Activation)> predictions, DateTime activation, uint color, bool risky)
    {
        foreach (var prediction in predictions)
        {
            AddPlatform(prediction.Rotation, activation, color, risky);
            AddPlatform(prediction.Rotation + 180f.Degrees(), activation, color, risky);
        }
    }

    private void AddPlatform(Angle rotation, DateTime activation, uint color, bool risky)
    {
        var shape = IndexArenaBounds.PlatformRegion(Index.ArenaCenter, rotation);
        _aoes.Add(new(shape, Index.ArenaCenter, default(Angle), activation, color, risky));
    }

    private static uint MarkerOID(uint ballOID) => ballOID switch
    {
        (uint)OID.IceBall => (uint)OID.IcePlatforms,
        (uint)OID.FireBall => (uint)OID.FirePlatforms,
        (uint)OID.ThunderBall => (uint)OID.ThunderPlatforms,
        _ => 0u
    };

    private static float ClockwiseDistance(Angle start, Angle target)
    {
        var distance = (start - target).Normalized().Rad;
        return distance >= 0f ? distance : distance + Angle.DoublePI;
    }
}

sealed class ExpansionPlatforms(BossModule module) : Components.GenericAOEs(module)
{
    private readonly List<uint> _predictions = new(3);
    private readonly List<AOEInstance> _aoes = [];
    private uint _lastResolvedMarkerOID;
    private DateTime _lastResolvedAt;

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor)
    {
        _aoes.Clear();
        if (_predictions.Count == 0)
            return [];

        AddGroup(_predictions[0], Colors.Danger, true);
        if (_predictions.Count > 1)
            AddGroup(_predictions[1], Colors.AOE, false);
        return CollectionsMarshal.AsSpan(_aoes);
    }

    public override void OnActorCreated(Actor actor)
    {
        var markerOID = actor.OID switch
        {
            (uint)OID.ExpansionFire => (uint)OID.FirePlatforms,
            (uint)OID.ExpansionIce => (uint)OID.IcePlatforms,
            (uint)OID.ExpansionThunder => (uint)OID.ThunderPlatforms,
            _ => 0u
        };
        if (markerOID != 0u)
            _predictions.Add(markerOID);
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        var markerOID = spell.Action.ID switch
        {
            (uint)AID.FireIV => (uint)OID.FirePlatforms,
            (uint)AID.BlizzardIV => (uint)OID.IcePlatforms,
            (uint)AID.ThunderIV => (uint)OID.ThunderPlatforms,
            _ => 0u
        };
        if (markerOID == 0u)
            return;

        // Both opposite platforms resolve with duplicate same-AID events; consume one queue entry per hit.
        if (_lastResolvedMarkerOID == markerOID && (WorldState.CurrentTime - _lastResolvedAt).TotalSeconds < 0.5d)
            return;

        var index = _predictions.IndexOf(markerOID);
        if (index >= 0)
        {
            _lastResolvedMarkerOID = markerOID;
            _lastResolvedAt = WorldState.CurrentTime;
            _predictions.RemoveAt(index);
            ++NumCasts;
        }
    }

    private void AddGroup(uint markerOID, uint color, bool risky)
    {
        var marker = Module.Enemies(markerOID).FirstOrDefault(marker => !marker.IsDestroyed);
        if (marker == null)
            return;

        AddPlatform(marker.Rotation, color, risky);
        AddPlatform(marker.Rotation + 180f.Degrees(), color, risky);
    }

    private void AddPlatform(Angle rotation, uint color, bool risky)
    {
        var shape = IndexArenaBounds.PlatformRegion(Index.ArenaCenter, rotation);
        _aoes.Add(new(shape, Index.ArenaCenter, default(Angle), color: color, risky: risky));
    }
}

sealed class Prophecy(BossModule module) : Components.GenericAOEs(module)
{
    private static readonly AOEShapeCircle Circle = new(10f);
    private static readonly AOEShapeDonut Donut = new(3f, 15f);
    private readonly Dictionary<ulong, AOEInstance> _predictions = [];
    private readonly List<AOEInstance> _aoes = new(3);

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor)
    {
        _aoes.Clear();
        _aoes.AddRange(_predictions.Values);
        return CollectionsMarshal.AsSpan(_aoes);
    }

    public override void OnStatusGain(Actor actor, ref ActorStatus status)
    {
        if (actor.OID != (uint)OID.PropheticPhenomenon || status.ID != (uint)SID.ProphecyShape || _predictions.ContainsKey(actor.InstanceID))
            return;

        AOEShape? shape = status.Extra switch
        {
            1101 => Circle,
            1100 => Donut,
            _ => null
        };
        if (shape == null)
            return;

        var startAngle = Angle.FromDirection(actor.Position - Index.ArenaCenter);
        var destination = Index.ArenaCenter + 15.5f * (startAngle + (-60f).Degrees()).ToDirection();
        _predictions[actor.InstanceID] = new(shape, destination, activation: WorldState.FutureTime(10d), actorID: actor.InstanceID);
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if ((spell.Action.ID == (uint)AID.Starfall || spell.Action.ID == (uint)AID.Cleansing) && _predictions.Remove(caster.InstanceID))
            ++NumCasts;
    }

    public override void OnActorDestroyed(Actor actor)
    {
        if (actor.OID == (uint)OID.PropheticPhenomenon)
            _predictions.Remove(actor.InstanceID);
    }
}

sealed class Shockwave(BossModule module) : Components.SimpleKnockbacks(module, (uint)AID.Shockwave, 9f, shape: new AOEShapeCircle(15f), stopAfterWall: true)
{
    private readonly Aim _aim = module.FindComponent<Aim>()!;
    private readonly RomeosBallad _romeo = module.FindComponent<RomeosBallad>()!;
    private RelSimplifiedComplexPolygon _polygon;
    private ArenaBounds? _polygonBounds;

    public override ReadOnlySpan<Knockback> ActiveKnockbacks(int slot, Actor actor)
    {
        var count = Casters.Count;
        if (count == 0)
            return [];

        for (var i = 0; i < count; ++i)
        {
            ref var knockback = ref Casters.Ref(i);
            if (!IsImmune(slot, knockback.Activation) && Shape!.Check(actor.Position, knockback.Origin, default))
                return new Knockback[1] { knockback };
        }
        return [];
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        AddHints(slot, actor, hints, null);
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        AddHints(slot, actor, null, hints);
    }

    private void AddHints(int slot, Actor actor, TextHints? textHints, AIHints? aiHints)
    {
        var knockbacks = ActiveKnockbacks(slot, actor);
        if (knockbacks.Length == 0)
            return;

        var knockback = knockbacks[0];
        if (!ReferenceEquals(_polygonBounds, Arena.Bounds))
        {
            if (Arena.Bounds is not ArenaBoundsCustom bounds)
                return;
            _polygon = bounds.Polygon.Offset(-1f);
            _polygonBounds = Arena.Bounds;
        }

        var aim = _aim.ActiveAOEs(slot, actor);
        var romeo = _romeo.ActiveAOEs(slot, actor);
        if (aim.Length == 0 && romeo.Length == 0)
        {
            var distance = new SDKnockbackInComplexPolygonAwayFromOrigin(Arena.Center, knockback.Origin, Distance + (aiHints != null ? 1f : 0f), _polygon);
            if (textHints != null)
            {
                if (distance.Contains(actor.Position))
                    textHints.Add("About to be knocked into danger!");
            }
            else
            {
                aiHints?.AddForbiddenZone(distance, knockback.Activation);
            }
            return;
        }

        var aoes = aim.Length != 0 ? aim : romeo;
        var radius = aim.Length != 0 ? 11f : 15f;
        var origins = new WPos[aoes.Length];
        for (var i = 0; i < aoes.Length; ++i)
            origins[i] = aoes[i].Origin;

        var safeDistance = new SDKnockbackInComplexPolygonAwayFromOriginPlusAOECircles(Arena.Center, knockback.Origin,
            Distance + (aiHints != null ? 1f : 0f), _polygon, origins, radius + (aiHints != null ? 1f : 0f), origins.Length);
        if (textHints != null)
        {
            if (safeDistance.Contains(actor.Position))
                textHints.Add("About to be knocked into danger!");
        }
        else
        {
            for (var i = 0; i < Casters.Count; ++i)
            {
                ref var other = ref Casters.Ref(i);
                if (!other.Origin.AlmostEqual(knockback.Origin, 1f))
                    aiHints?.AddForbiddenZone(new SDCircle(other.Origin, radius + 1f), knockback.Activation);
            }
            aiHints?.AddForbiddenZone(safeDistance, knockback.Activation);
        }
    }
}

sealed class IndexStates : StateMachineBuilder
{
    public IndexStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<Flare>()
            .ActivateOnEnter<Bombs>()
            .ActivateOnEnter<ArenaChanges>()
            .ActivateOnEnter<RomeosBallad>()
            .ActivateOnEnter<Aim>()
            .ActivateOnEnter<OmniElements>()
            .ActivateOnEnter<ElementaryChemistry>()
            .ActivateOnEnter<Shockwave>()
            .ActivateOnEnter<Iainuki>()
            .ActivateOnEnter<WindSlash>()
            .ActivateOnEnter<AllConsumingFlames>()
            .ActivateOnEnter<ElementalPlatforms>()
            .ActivateOnEnter<ExpansionPlatforms>()
            .ActivateOnEnter<Prophecy>();
    }
}

[ModuleInfo(BossModuleInfo.Maturity.Contributed,
    StatesType = typeof(IndexStates),
    ConfigType = typeof(FTMN4IndexConfig),
    ObjectIDType = typeof(OID),
    ActionIDType = typeof(AID),
    PrimaryActorOID = (uint)OID.Boss,
    Expansion = BossModuleInfo.Expansion.Dawntrail,
    Category = BossModuleInfo.Category.Foray,
    GroupType = BossModuleInfo.GroupType.CFC,
    GroupID = 1093,
    NameID = 14717,
    SortOrder = 4)]
public sealed class Index(WorldState ws, Actor primary) : BossModule(ws, primary, InitialBounds.Center, InitialBounds)
{
    public static readonly WPos ArenaCenter = new(0f, -628f);
    private static ArenaBoundsCustom ConfigureProjection(ArenaBoundsCustom bounds)
    {
        bounds.Y = -683.9f;
        bounds.BorderY = -684f;
        bounds.WorldProjectionHeight = 0f;
        return bounds;
    }

    public static readonly ArenaBoundsCustom InitialBounds = ConfigureProjection(IndexArenaBounds.Initial(ArenaCenter));
    public static readonly ArenaBoundsCustom ExpandedBounds = ConfigureProjection(IndexArenaBounds.Expanded(ArenaCenter));
}

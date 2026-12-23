namespace BossMod.Stormblood.Extreme.Ex3Shinryu;

class EarthenFuryTile(BossModule module) : EarthenFuryTiles(module, (uint)AID.EarthenFurySmash, (uint)OID.Platform);

abstract class EarthenFuryTiles(BossModule module, uint action, uint platform) : Components.GenericAOEs(module, action)
{
    private static readonly AOEShapeRect _shape = new(10, 10, 10);
    private readonly List<AOEInstance> _aoes = [];

    public override ReadOnlySpan<AOEInstance> ActiveAOEs(int slot, Actor actor) => CollectionsMarshal.AsSpan(_aoes);

    public override void Update() => _aoes.RemoveAll(aoe => WorldState.CurrentTime > aoe.Activation.AddSeconds(5));

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID == WatchedAction)
        {
            var center = ShinryuTiles.Center(caster.Position + (caster.Position - Arena.Center).Normalized() * 10);
            _aoes.RemoveAll(aoe => aoe.Origin.AlmostEqual(center, 1));
            _aoes.Add(new(_shape, center, default, Module.CastFinishAt(spell)));
        }
    }

    public override void OnActorEAnim(Actor actor, uint state)
    {
        if (actor.OID == platform && (state >> 16) == 2)
        {
            var center = ShinryuTiles.Center(actor.Position);
            _aoes.RemoveAll(aoe => aoe.Origin.AlmostEqual(center, 1));
        }
    }
}

static class ShinryuTiles
{
    public static WPos Center(WPos p) => new(MathF.Round(p.X / 20) * 20, MathF.Round(p.Z / 20) * 20);

    internal static ShinryuPolygonBounds BuildTileBounds(bool[] broken)
    {
        var shape = new PolygonClipper.Operand();
        static WPos TileCenter(int col, int row) => new(col * 20 - 20, row * 20 - 20);
        for (var row = 0; row < 3; ++row)
            for (var col = 0; col < 3; ++col)
                if (!broken[col + 3 * row])
                    shape.AddContour(CollectionsMarshal.AsSpan(new Square(TileCenter(col, row), 10f).Contour(default)));
        return new(30, new PolygonClipper().Simplify(shape, Clipper2Lib.FillRule.NonZero), mapResolution: 0.3f);
    }
}

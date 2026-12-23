using System.Reflection;
using BossMod;
using BossMod.Autorotation;
using BossMod.Components;

partial class Program
{
    static partial void RunMovement(Selection selection, PlanManager plan, AIHints hints, Actor player, Actor boss, object ai)
    {
        Suite("IPC and WrathCombo", () => IPCTests.Run(selection, plan.Bossmods, hints, ai, Endpoints, Registrations, Check, autoDutyDirectory));
        selection.Clear();
        hints.Clear();
        Suite("NavigationLifecycle", () => CheckNavigationLifecycle(selection, plan, player, boss, ai));
        Suite("TankFacingTests", () => TankFacingTests.Run(plan, player, boss, Check));
        Suite("UpstreamCastIPC20261015Tests", () => UpstreamCastIPC20261015Tests.Run(plan, player, ai, Check));
        Suite("UIMigration20261125Tests", () => UIMigration20261125Tests.Run(selection, Check));
        selection.Clear();
        hints.Clear();
    }

    static partial void RunAdditional(PlanManager manager, Actor player, Actor boss, AIHints hints, BossModule module)
    {
        Suite("Gaze and clock order", () => GazeAndClock(module, player, hints));
        Suite("ModuleManagementTests", () =>
        {
            var fixture = new UpstreamCore20261008Tests.Fixture(0x112);
            using var modules = new BossModuleManager(fixture.World);
            ModuleManagementTests.Run(modules, fixture.Boss, Check);
        });
        Suite("CoreSeptemberTests", () => CoreSeptemberTests.Run(Check));
        Suite("NewRadarSeptemberTests", () => NewRadarSeptemberTests.Run(Check));
        Suite("Reborn20261024Tests", () => Reborn20261024Tests.Run(Check));
        Suite("Upstream20261105Tests", () => Upstream20261105Tests.Run(manager, player, hints, Check));
        Suite("Upstream20261125Tests", () => Upstream20261125Tests.Run(Check));
        Suite("Upstream20261203Tests", () => Upstream20261203Tests.Run(manager, Check));
        Suite("Upstream20261209Tests", () => Upstream20261209Tests.Run(Check));
        Suite("Upstream20261217Tests", () => Upstream20261217Tests.Run(Check));
        Suite("UpstreamCore20261008Tests", () => UpstreamCore20261008Tests.Run(manager, player, boss, hints, Check));
        Suite("UpstreamLead20261015Tests", () => UpstreamLead20261015Tests.Run(Check));
        Suite("UpstreamQueen20261008Tests", () => UpstreamQueen20261008Tests.Run(Check));
        Suite("UpstreamUCOB20260922Tests", () => UpstreamUCOB20260922Tests.Run(Check));
    }

    static void GazeAndClock(BossModule module, Actor player, AIHints hints)
    {
        var saved = player.PosRot;
        try
        {
            player.PosRot = new(0, 0, -5, 0);
            var gaze = new GazeProbe(module); var text = new BossComponent.TextHints(); hints.Clear(); gaze.AddHints(0, player, text); gaze.AddAIHints(0, player, default, hints);
            Check(text.Count > 0 && hints.ForbiddenDirections.Count == 1, "视线提示默认开启");
            gaze.EnableHints = false; text = new(); hints.Clear(); gaze.AddHints(0, player, text); gaze.AddAIHints(0, player, default, hints);
            Check(text.Count == 0 && hints.ForbiddenDirections.Count == 0, "文字与 AI 视线提示可关闭");
            bool Visible(WPos p, GenericGaze.Eye eye) => (bool)typeof(GenericGaze).GetMethod("EyeInDrawRange", All)!.Invoke(gaze, [p, eye])!;
            var eye = new GenericGaze.Eye(default, range: 10);
            Check(Visible(new(0, 5), eye) && Visible(new(0, 12), eye) && !Visible(new(0, 12.1f), eye), "视线绘图范围与20%余量方向正确");
            gaze.DrawEyeRange = false; Check(Visible(new(0, 1000), eye), "可关闭绘图距离限制");
            foreach (var (name, enabled) in new[] { ("P2SanctityOfTheWard1Gaze", true), ("P5DeathOfTheHeavensGaze", false) })
            {
                var g = (GenericGaze)Activator.CreateInstance(Internal("BossMod.Endwalker.Ultimate.DSW2." + name), module)!;
                Check(g.EnableHints == enabled && !g.DrawEyeRange, "绝龙诗保留开关及提前绘图 " + name);
            }
            var actors = Enumerable.Range(0, 8).Select(i => new Actor((ulong)(100 + i), 0, i * 2, 0, "fixture", 0, ActorType.Player, Class.PLD, 100, new(MathF.Sin(i * MathF.PI / 4) * 10, 0, MathF.Cos(i * MathF.PI / 4) * 10, 0))).ToArray();
            foreach (var ccw in new[] { false, true }) foreach (var start in actors)
            {
                var ordered = actors.ToList().ClockOrder(start, default, ccw);
                var compat = actors.Reverse().ToList().ClockOrder(start, default, ccw);
                Check(ordered[0] == start && ordered.Distinct().Count() == 8 && ordered.SequenceEqual(compat), "排序包装保持顺序");
                var indexed = actors.Select((a, i) => (i, a)).ToArray().ClockOrder(start, default, ccw);
                Check(indexed.Select(x => x.Item2).SequenceEqual(ordered), "带槽位排序一致");
            }
        }
        finally { player.PosRot = saved; hints.Clear(); }
    }
}

sealed class GazeProbe(BossModule m) : GenericGaze(m)
{
    private readonly Eye[] _eyes = [new(default, range: 10)];
    public override ReadOnlySpan<Eye> ActiveEyes(int slot, Actor actor) => _eyes;
}

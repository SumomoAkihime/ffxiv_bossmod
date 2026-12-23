using BossMod;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;
using BossMod.Pathfinding;

partial class Program
{
    private static void CheckNavigationLifecycle(Selection selection, PlanManager plan, Actor player, Actor boss, object ai)
    {
        var hints = plan.Hints;
        var saved = player.PosRot;
        var controller = Get<object>(ai, "Controller");
        Preset Move(string name, float offset)
        {
            var preset = new Preset(name);
            preset.AddModule(typeof(NormalMovement), NormalMovement.Definition(), (m, p) => new NormalMovement(m, p));
            preset.Modules[0].SerializedSettings.Add(new(0, (int)NormalMovement.Track.Destination, new StrategyValueTrack
            {
                Option = (int)NormalMovement.DestinationStrategy.Explicit,
                Target = StrategyTarget.PointAbsolute,
                Offset1 = offset
            }));
            return preset;
        }
        void Tick() { hints.Clear(); selection.Tick(); }
        try
        {
            player.PosRot = default;
            var east = Move("东", 10);
            var west = Move("西", -10);
            selection.Activate(east);
            selection.Activate(west);
            Tick();
            var owner = selection.Driver!;
            Check(owner != null && hints.ForcedMovement is { X: > 0 }, "首个预设持有移动权");
            _ = new NormalMovement(plan, player);
            Check(ReferenceEquals(selection.Driver, owner), "构造其他模块不抢占移动");
            selection.Deactivate(east);
            Check(selection.Driver == null && hints.ForcedMovement == null, "停用撤销旧负责方和同帧移动");
            Tick();
            Check(hints.ForcedMovement is { X: < 0 } && !ReferenceEquals(selection.Driver, owner), "下一预设接管移动");
            selection.Stop();
            Check(selection.IsForceDisabled && hints.ForcedMovement == null && selection.Driver == null, "总停止即时生效");
            selection.Clear();
            selection.Activate(east);
            Tick();
            hints.Clear();
            hints.ForcedMovement = new(0, 0, 5);
            selection.Clear();
            Check(hints.ForcedMovement is { Z: 5 }, "释放预设保留副本提供的移动");

            // Preparation is synchronous. Only Search runs in the background, so change the live frame after submission.
            using var driver = (IDisposable)Activator.CreateInstance(Internal("BossMod.AI.AIBehaviour"), controller, plan.WorldState, hints, plan.Bossmods)!;
            var now = plan.WorldState.CurrentTime;
            Task<NavigationDecision> Submit(float x)
            {
                hints.Clear();
                hints.PathfindMapBounds = new ArenaBoundsSquare(12);
                hints.PathfindMapCenter = default;
                hints.GoalZones.Add(AIHints.GoalSingleTarget(new WPos(x, 0), 1));
                hints.ForbiddenZones.Add((new SDCircle(new(0, -6), 1.5f), now, 0));
                hints.Teleporters.Add(new(new(7, 6), new(7, 9), 1.5f, false));
                hints.TemporaryObstacles.Add(new SDCircle(new(-6, 4), 1.5f));
                Call(driver, "StartPathfind", player);
                return Get<Task<NavigationDecision>>(driver, "_pathfind");
            }
            bool Take(out NavigationDecision decision)
            {
                object?[] args = [default(NavigationDecision)];
                var result = (bool)Call(driver, "TakePathfindResult", args)!;
                decision = (NavigationDecision)args[0]!;
                return result;
            }
            var first = Submit(6);
            player.PosRot = new(15, 0, 0, 0);
            hints.Clear();
            hints.PathfindMapCenter = new(50, 50);
            hints.GoalZones.Add(AIHints.GoalSingleTarget(new WPos(-6, 0), 1));
            first.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Check(Get<WPos?>(controller, "NaviTargetPos") == null, "后台完成不直接写控制器");
            Check(Take(out var decision) && decision.Destination is { X: > 0 }, "搜索仅使用提交时的目标和位置");
            var ready = Get<NavigationDecision.Context>(driver, "_readyCtx");
            var map = ready.Map;
            Check(map.Center == default && map.PixelMaxG[map.GridToIndex(map.WorldToGrid(new(0, -6)))] < float.MaxValue, "原帧地图及禁区不被污染");
            Check(map.HasTeleporters && map.PixelMaxG[map.GridToIndex(map.WorldToGrid(new(-6, 4)))] < 0, "传送点和临时障碍保留在原帧");
            player.PosRot = default;
            var second = Submit(-6);
            Check(!ReferenceEquals(ready, Get<NavigationDecision.Context>(driver, "_buildCtx")), "下一帧使用独立地图");
            Call(driver, "ResetNavigation");
            second.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Check(!Take(out _), "暂停后丢弃上一代路径");
            var third = Submit(-6);
            third.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Check(Take(out var westward) && westward.Destination is { X: < 0 }, "恢复后只接收新一代路径");
            var last = Submit(6);
            driver.Dispose();
            last.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Check(!Take(out _) && selection.Driver == null, "销毁后迟到路径不能重新登记");
        }
        finally
        {
            selection.Clear();
            player.PosRot = saved;
            hints.Clear();
        }
    }
}

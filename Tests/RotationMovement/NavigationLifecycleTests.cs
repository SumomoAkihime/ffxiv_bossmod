using System.Runtime.CompilerServices;
using BossMod;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;
using BossMod.Pathfinding;

partial class Program
{
    private static async Task CheckNavigationLifecycle(RotationDatabase db, BossModuleManager bossmods, Actor player, object controller)
    {
        var singleton = Internal("BossMod.AI.AIManager").GetField("Instance", All)!;
        var savedAI = singleton.GetValue(null);
        var savedOwner = NormalMovement.Instance;
        var savedPos = player.PosRot;
        var savedCast = player.CastInfo;
        var savedModule = bossmods.ActiveModule;
        var hints = new AIHints();
        using var live = new RotationModuleManager(db, bossmods, hints);
        var built = new List<NormalMovement>();
        Preset Movement(string name, NormalMovement.DestinationStrategy destination)
        {
            var preset = new Preset(name);
            var index = preset.AddModule(typeof(NormalMovement), NormalMovement.Definition(), (m, p) =>
            {
                var module = new NormalMovement(m, p);
                built.Add(module);
                return module;
            });
            preset.Modules[index].SerializedSettings.Add(new(0, (int)NormalMovement.Track.Destination,
                new StrategyValueTrack { Option = (int)destination, Target = StrategyTarget.PointAbsolute, Offset1 = 10 }));
            return preset;
        }

        var timeout = TimeSpan.FromSeconds(10);
        var now = live.WorldState.CurrentTime;
        void Prepare(BlockingShape block, int direction)
        {
            hints.Clear();
            hints.PathfindMapBounds = new ArenaBoundsSquare(12);
            hints.ForbiddenZones.Add((block, now, 0));
            hints.GoalZones.Add(AIHints.GoalSingleTarget(new WPos(6 * direction, 0), 1.5f));
        }

        try
        {
            bossmods.ActiveModule = null;
            player.PosRot = default;
            player.CastInfo = null;
            var ai = RuntimeHelpers.GetUninitializedObject(singleton.FieldType);
            Set(ai, "Autorot", live);
            Set(ai, "Controller", controller);
            singleton.SetValue(null, ai);
            NormalMovement.Instance = null;

            var stop = Movement("first", NormalMovement.DestinationStrategy.None);
            var move = Movement("second", NormalMovement.DestinationStrategy.Explicit);
            live.Activate(stop);
            live.Activate(move);
            live.Update(0, false, false);
            Check(built.Count == 2 && NormalMovement.Instance == built[0] && live.MovementModuleActive && hints.ForcedMovement == null,
                "首个停止策略仍持有移动权，后构造的模块不能抢占");
            var first = NormalMovement.Instance;
            _ = new NormalMovement(live, player);
            Check(NormalMovement.Instance == first, "单独构造不改变实战移动实例");
            using (var replay = new RotationModuleManager(db, bossmods, new AIHints()))
            {
                replay.Activate(move);
                replay.Update(0, false, false);
                Check(replay.MovementModuleActive && NormalMovement.Instance == first, "回放独立计算，不覆盖实战移动实例");
            }
            Check(NormalMovement.Instance == first, "回放销毁不清空实战实例");
            live.Deactivate(stop);
            Check(!live.MovementModuleActive && NormalMovement.Instance == null, "预设停用立即撤销旧负责方");
            hints.Clear();
            live.Update(0, false, false);
            Check(NormalMovement.Instance == built[^1] && hints.ForcedMovement is { X: > 0 }, "下一预设接管移动");
            live.SetForceDisabled();
            Check(!live.MovementModuleActive && NormalMovement.Instance == null && hints.ForcedMovement == null, "总停止在帧内撤回已生成的移动");
            live.Activate(move);
            hints.ForcedMovement = new System.Numerics.Vector3(0, 0, 7);
            live.Update(0, false, false);
            live.Clear();
            Check(hints.ForcedMovement is { Z: 7 }, "释放预设不撤回任务已经提供的移动");
            hints.Clear();
            live.Activate(move);
            live.Update(0, false, false);
            live.Update(0, false, true);
            Check(NormalMovement.Instance == null && !live.MovementModuleActive && hints.ForcedMovement == null, "录像播放暂停移动并释放实例");
            live.Update(0, false, false);
            Check(NormalMovement.Instance == built[^1], "录像播放结束后恢复当前负责方");
            live.Clear();

            using (var block = new BlockingShape())
            {
                Prepare(block, 1);
                hints.ForbiddenZones.Insert(0, (null!, now, 0));
                hints.ForbiddenZones.Add((new SDCircle(new(0, -6), 1.5f), now, 0));
                hints.Teleporters.Add(new(new(7, 6), new(7, 9), 1.5f, false));
                hints.TemporaryObstacles.Add(new SDCircle(new(-6, 0), 1.5f));
                var ctx = new NavigationDecision.Context();
                var task = NavigationDecision.BuildAsync(ctx, now, hints, player);
                try
                {
                    Check(block.Entered.Wait(5000), "异步快照已进入禁区栅格化");
                    player.PosRot = new(6, 0, 0, 0);
                    player.CastInfo = new() { TotalTime = 2 };
                    hints.Clear();
                    hints.GoalZonesEnabled = false;
                    hints.PathfindMapCenter = new(50, 50);
                    hints.GoalZones.Add(AIHints.GoalSingleTarget(new WPos(-6, 0), 1));
                    block.Release.Set();
                    var decision = await task.WaitAsync(timeout);
                    Check(decision.Destination is { X: > 0 } && ctx.Map.Center == default, "不混入下一帧的位置、施法、场地或目标开关");
                    Check(ctx.Map.PixelMaxG[ctx.Map.GridToIndex(ctx.Map.WorldToGrid(new(0, -6)))] < float.MaxValue,
                        "空禁区被丢弃，后续有效禁区仍参与寻路");
                    Check(ctx.Map.HasTeleporters && ctx.Map.PixelMaxG[ctx.Map.GridToIndex(ctx.Map.WorldToGrid(new(-6, 0)))] < 0,
                        "原帧传送点和临时障碍在提示清空后仍有效");
                }
                finally
                {
                    block.Release.Set();
                    await task.WaitAsync(timeout);
                    player.PosRot = default;
                    player.CastInfo = null;
                }
            }

            var behavior = Activator.CreateInstance(Internal("BossMod.AI.AIBehaviour"), controller, live)!;
            try
            {
                using var block = new BlockingShape();
                Prepare(block, 1);
                var pending = (Task)Call(behavior, "Execute", player, player)!;
                try
                {
                    Check(block.Entered.Wait(5000), "独立 AI 寻路已进入后台");
                    hints.Clear();
                    block.Release.Set();
                    await pending.WaitAsync(timeout);
                    Check(Get<WPos?>(controller, "NaviTargetPos") == null, "后台完成时不直接写入控制器");
                }
                finally
                {
                    block.Release.Set();
                    await pending.WaitAsync(timeout);
                }

                using var next = new BlockingShape();
                Prepare(next, -1);
                pending = (Task)Call(behavior, "Execute", player, player)!;
                try
                {
                    Check(next.Entered.Wait(5000) && Get<WPos?>(controller, "NaviTargetPos") is { X: > 0 },
                        "下一次更新发布前帧结果，反向新路径仍在计算");
                    Call(behavior, "Suspend");
                }
                finally
                {
                    next.Release.Set();
                    await pending.WaitAsync(timeout);
                }
                hints.Clear();
                player.PendingKnockbacks.Add(default);
                try
                {
                    await ((Task)Call(behavior, "Execute", player, player)!).WaitAsync(timeout);
                    Check(Get<WPos?>(controller, "NaviTargetPos") == null, "恢复时不能发布暂停前的独立 AI 路径");
                }
                finally { player.PendingKnockbacks.RemoveAt(player.PendingKnockbacks.Count - 1); }
            }
            finally { Call(behavior, "Dispose"); }

            live.Activate(Movement("path", NormalMovement.DestinationStrategy.Pathfind));
            using (var block = new BlockingShape())
            {
                Prepare(block, 1);
                live.Update(0, false, false);
                var owner = NormalMovement.Instance!;
                var pending = Get<Task<NavigationDecision>>(owner, "_decisionTask");
                try
                {
                    Check(block.Entered.Wait(5000), "移动预设已启动后台寻路");
                    hints.Clear();
                    block.Release.Set();
                    await pending.WaitAsync(timeout);
                    using var next = new BlockingShape();
                    Prepare(next, -1);
                    hints.PathfindMapCenter = new(1, 0);
                    live.Update(0, false, false);
                    pending = Get<Task<NavigationDecision>>(owner, "_decisionTask");
                    try
                    {
                        Check(next.Entered.Wait(5000), "下一帧在独立地图上计算");
                        var ready = Get<NavigationDecision.Context>(owner, "_navCtx");
                        var worker = Get<NavigationDecision.Context>(owner, "_pendingCtx");
                        Check(!ReferenceEquals(ready, worker) && ready.Map.Center == default && worker.Map.Center == new WPos(1, 0)
                            && hints.ForcedMovement is { X: > 0 }, "已发布路径只读取与其匹配的地图");
                        hints.Clear();
                        hints.ForcedTarget = player;
                        live.Update(0, false, false);
                        Check(hints.ForcedMovement == null && Get<bool>(owner, "_discardDecision")
                            && ReferenceEquals(pending, Get<Task<NavigationDecision>>(owner, "_decisionTask")),
                            "切换目标撤销已发布路径，旧任务退出前不重用它的地图");
                        live.Dispose();
                        Check(NormalMovement.Instance == null && hints.ForcedMovement == null && !live.MovementModuleActive, "任务运行中销毁管理器立即撤销移动");
                    }
                    finally
                    {
                        next.Release.Set();
                        await pending.WaitAsync(timeout);
                    }
                    live.Update(0, false, false);
                    Check(NormalMovement.Instance == null && hints.ForcedMovement == null, "晚到的路径和销毁后的更新不能重新登记");
                }
                finally
                {
                    block.Release.Set();
                    await pending.WaitAsync(timeout);
                }
            }
        }
        finally
        {
            live.Dispose();
            singleton.SetValue(null, savedAI);
            NormalMovement.Instance = savedOwner;
            player.PosRot = savedPos;
            player.CastInfo = savedCast;
            bossmods.ActiveModule = savedModule;
        }
    }
}

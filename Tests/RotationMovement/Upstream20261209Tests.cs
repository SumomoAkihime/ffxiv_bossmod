using BossMod;
using BossMod.Autorotation;
using BossMod.Components;
using BossMod.Pathfinding;
using System.Runtime.CompilerServices;

static class Upstream20261209Tests
{
    public static void Run(Action<bool, string> check)
    {
        check(Utils.StringToIdentifier("贤者 123") == "贤者123", "标识符生成保留中文与数字");
        var world = new WorldState(10000000, "sync-20261209");
        world.Frame = new(DateTime.UnixEpoch.AddHours(2), 0, 0, 0, 0, 1);
        var player = Create(world, 1, 0, ActorType.Player);
        world.Execute(new PartyState.OpModify(0, new(1, player.InstanceID, false)));
        var boss = Create(world, 2, 0xBAB);
        using var module = Program.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        var hints = new AIHints();

        var later = world.FutureTime(20);
        hints.ShouldCleanse.Set(0);
        hints.ShouldCleanse.Set(7);
        check(hints.ShouldCleanse[0] && hints.ShouldCleanse[7] && !hints.ShouldCleanse[1], "驱散提示按槽位隔离");
        hints.Clear();
        check(!hints.ShouldCleanse[0] && !hints.ShouldCleanse[7], "跨帧清理驱散提示");
        var cleanse = new CleanseHint(module, 200, minStacks: 4);
        var status = new ActorStatus(200, 3, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(!hints.ShouldCleanse[0], "雷神易伤不足四层时不会触发专项驱散");
        status = new(200, 4, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(hints.ShouldCleanse[0], "雷神四层易伤要求驱散");
        hints.Clear();
        status = new(200, 3, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(!hints.ShouldCleanse[0], "状态刷新到阈值以下会移除旧驱散目标");
        status = new(200, 4, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.OnStatusLose(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(!hints.ShouldCleanse[0], "状态解除会清理驱散目标");

        var enemy = hints.RentEnemy(0, Create(world, 3, 0x4C95), -1, true);
        enemy.ForbidDOTs = true;
        enemy.Spikes = true;
        enemy.DesiredPosition = new(9, 9);
        check(enemy.TankDistance == 30, "已知棋盘敌人使用对应的拉怪距离");
        enemy.TankDistance = 99;
        var reused = hints.RentEnemy(0, enemy.Actor, 0, false);
        check(ReferenceEquals(enemy, reused) && reused.Priority == 0 && !reused.ForbidDOTs && !reused.Spikes, "敌人对象池清理旧优先级与战斗约束");
        check(reused.DesiredPosition == null && reused.DesiredRotation == null && reused.TankDistance == 30f, "敌人对象池清理站位并重置已知拉怪距离");
        var replacement = hints.RentEnemy(0, Create(world, 4, 0xBAB), 0, false);
        check(!ReferenceEquals(reused, replacement) && replacement.TankDistance == 2f, "同一槽位换成未知敌人使用默认拉怪距离");
        var bounds = new ArenaBoundsCustom([new Rectangle(new(2, 1), 4, 2)]);
        check(bounds.Center.AlmostEqual(new(2, 1), 0.01f) && bounds.Contains(new(3, 0)) && !bounds.Contains(new(5, 0)), "自定义边界按场心相对坐标判断几何");

        hints.Clear();
        hints.PathfindMapCenter = default;
        hints.PathfindMapBounds = new ArenaBoundsSquare(10);
        hints.GoalZones.Add(AIHints.GoalSingleTarget(new WPos(6, 0), 1));
        var context = new NavigationDecision.Context();
        var right = NavigationDecision.Build(context, world.CurrentTime, hints, player);
        hints.GoalZones.Clear();
        hints.GoalZones.Add(AIHints.GoalSingleTarget(new WPos(-6, 0), 1));
        var left = NavigationDecision.Build(context, world.CurrentTime, hints, player);
        check(right.Destination is { X: > 0 } && left.Destination is { X: < 0 }, "同一上下文直接修改目标列表时重新计算寻路");

        foreach (var oid in new uint[] { 0x947, 0xBB8, 0xD35 })
        {
            var actor = Create(world, 20 + oid, oid);
            using var added = Program.CreateModuleForActor(world, actor, BossModuleInfo.Maturity.Contributed);
            check(added != null, "新增副本按真实主实体注册并默认可加载 " + oid.ToString("X"));
            added!.StateMachine.Start(world.CurrentTime);
            check(added.Components.Count > 0, "新增副本状态机实际激活组件 " + oid.ToString("X"));
        }
        Program.Suite(nameof(NewModuleActivation), () => NewModuleActivation(check));
        Program.Suite(nameof(EventStateSnapshot), () => EventStateSnapshot(world, check));
    }

    private static void NewModuleActivation(Action<bool, string> check)
    {
        HashSet<uint> groups = [1, 12, 5, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 28, 29, 30, 74, 75, 76, 79, 82, 84, 85];
        var modules = BossModuleRegistry.RegisteredModules.Values.Where(info =>
            info.Expansion == BossModuleInfo.Expansion.RealmReborn
            && info.GroupType == BossModuleInfo.GroupType.CFC && groups.Contains(info.GroupID));
        foreach (var info in modules)
        {
            var world = new WorldState(10000000, "sync-20261209-activation");
            world.Frame = new(DateTime.UnixEpoch.AddHours(3), 0, 0, 0, 0, 1);
            world.Execute(new WorldState.OpZoneChange(0, (ushort)info.GroupID));
            var player = Create(world, 1, 0, ActorType.Player);
            world.Execute(new PartyState.OpModify(0, new(1, player.InstanceID, false)));
            using var module = Program.CreateModuleForActor(world, Create(world, 2, info.PrimaryActorOID), BossModuleInfo.Maturity.Contributed);
            check(module?.GetType() == info.ModuleType, "本批副本身份唯一且默认可加载 " + info.ModuleType.Name);
            module!.StateMachine.Start(world.CurrentTime);
            check(module.StateMachine.ActivePhase != null, "本批副本状态机启动阶段 " + info.ModuleType.Name);
                check(module.Components.Count > 0, "本批副本状态机激活组件 " + info.ModuleType.Name);
        }
    }

    private static void EventStateSnapshot(WorldState world, Action<bool, string> check)
    {
        var boss = world.Actors.Find(2)!;
        world.Execute(new ActorState.OpEventState(boss.InstanceID, 7));
        check(world.Actors.CompareToInitial().OfType<ActorState.OpEventState>().Any(o => o.InstanceID == boss.InstanceID), "交互实体状态进入初始快照");
        world.Execute(new ActorState.OpEventState(boss.InstanceID, 0));
        check(boss.EventState == 0, "交互状态可清除");
    }
    private static Actor Create(WorldState world, ulong id, uint oid, ActorType type = ActorType.Enemy)
    {
        world.Execute(new ActorState.OpCreate(id, oid, (int)(id & 255), 0, "fixture", 0, type, Class.None, 100,
            default, 0.5f, new(1000, 1000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0, 0));
        return world.Actors.Find(id)!;
    }
}

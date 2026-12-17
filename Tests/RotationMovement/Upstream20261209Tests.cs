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
        world.Execute(new PartyState.OpModify(0, new(1, player.InstanceID, false, "fixture")));
        var boss = Create(world, 2, 0xBAB);
        using var module = BossModuleRegistry.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        var hints = new AIHints();

        var first = world.FutureTime(5);
        var later = world.FutureTime(20);
        hints.SetCleanseDeadline(0, later);
        hints.SetCleanseDeadline(0, first);
        hints.SetDoomDeadline(0, later);
        hints.SetDoomDeadline(0, first);
        hints.SetNoHealDuration(0, first);
        hints.SetNoHealDuration(0, later);
        check(hints.ShouldCleanseAt(0, out var deadline) && deadline == first, "驱散期限合并保留最早失效时间");
        check(hints.HasDoom(0, out deadline) && deadline == first, "死宣期限合并保留最早失效时间");
        check(hints.HasNoHeal(0, out deadline) && deadline == later, "禁疗期限合并保留最长持续时间");
        hints.SetCleanseDeadline(-1, first);
        hints.SetCleanseDeadline(PartyState.MaxAllies, first);
        check(!hints.ShouldCleanseAt(-1, out _), "非法队伍槽位不会写入驱散掩码");
        hints.Clear();
        check(!hints.ShouldCleanseAt(0, out _) && !hints.HasDoom(0, out _) && !hints.HasNoHeal(0, out _), "每帧清理驱散、死宣与禁疗期限");

        var cleanse = new CleanseHint(module, 200, minStacks: 4);
        var status = new ActorStatus(200, 3, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(!hints.ShouldCleanseAt(0, out _), "雷神易伤不足四层时不会触发专项驱散");
        status = new(200, 4, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(hints.ShouldCleanseAt(0, out deadline) && deadline == later, "雷神四层易伤提供驱散期限");
        hints.Clear();
        status = new(200, 3, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(!hints.ShouldCleanseAt(0, out _), "状态刷新到阈值以下会移除旧驱散目标");
        status = new(200, 4, later, boss.InstanceID);
        cleanse.OnStatusGain(player, ref status);
        cleanse.OnStatusLose(player, ref status);
        cleanse.AddAIHints(0, player, default, hints);
        check(!hints.ShouldCleanseAt(0, out _), "状态解除会清理驱散目标");

        var enemy = hints.RentEnemy(0, Create(world, 3, 0x4C95), -1, true);
        enemy.ForbidDOTs = true;
        enemy.Spikes = true;
        enemy.DesiredPosition = new(9, 9);
        var reused = hints.RentEnemy(0, enemy.Actor, 0, false);
        check(ReferenceEquals(enemy, reused) && reused.Priority == 0 && !reused.ForbidDOTs && !reused.Spikes, "敌人对象池清理旧优先级与战斗约束");
        check(reused.DesiredPosition == reused.Actor.Position && reused.TankDistance == 30f, "敌人对象池保留本地拉怪距离表并重置站位");

        var polygon = new RelSimplifiedComplexPolygon([new RelPolygonWithHoles([new(-2, -1), new(6, -1), new(6, 3), new(-2, 3)])]);
        var bounds = new ArenaBoundsCustom(7, polygon);
        check(bounds.Center == default && bounds.Contains(new(5, 1)) && !bounds.Contains(new(7, 1)), "上游相对顶点边界保持既定原点与几何");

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
            using var added = BossModuleRegistry.CreateModuleForActor(world, actor, BossModuleInfo.Maturity.Contributed);
            check(added != null, "新增副本按真实主实体注册并默认可加载 " + oid.ToString("X"));
            added!.StateMachine.Start(world.CurrentTime);
            check(added.Components.Count > 0, "新增副本状态机实际激活组件 " + oid.ToString("X"));
        }
        NewModuleActivation(check);
        BallistaReplay(world, check);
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
            world.Execute(new PartyState.OpModify(0, new(1, player.InstanceID, false, "fixture")));
            using var module = BossModuleRegistry.CreateModuleForActor(world, Create(world, 2, info.PrimaryActorOID), BossModuleInfo.Maturity.Contributed);
            check(module?.GetType() == info.ModuleType, "本批副本身份唯一且默认可加载 " + info.ModuleType.Name);
            module!.StateMachine.Start(world.CurrentTime);
            check(module.StateMachine.ActivePhase != null, "本批副本状态机启动阶段 " + info.ModuleType.Name);
            if (info.ModuleType == typeof(BossMod.RealmReborn.Dungeon.D05Totorak.D051CoeurlONineTails.D051CoeurlONineTails))
                check(module.Components.Count == 0, "九尾豹按上游仅提供场地，酸雾为无读条伤害");
            else
                check(module.Components.Count > 0, "本批副本状态机激活组件 " + info.ModuleType.Name);
        }
    }

    private static void BallistaReplay(WorldState world, Action<bool, string> check, [CallerFilePath] string source = "")
    {
        world.Execute(new ClientState.OpBallistaModeChange(true));
        var snapshot = new WorldState(world.QPF, world.GameVersion);
        foreach (var operation in world.CompareToInitial())
            snapshot.Execute(operation);
        check(snapshot.Client.BallistaMode, "炮台模式进入世界状态初始快照");
        var root = new FileInfo(source).Directory!.Parent!.Parent!;
        var directory = new DirectoryInfo(Path.Combine(root.FullName, "temp", "regression-20261209-" + Guid.NewGuid().ToString("N")));
        directory.Create();
        foreach (var format in new[] { ReplayLogFormat.TextCondensed, ReplayLogFormat.BinaryUncompressed, ReplayLogFormat.BinaryCompressed })
        {
            string path;
            using (var recorder = new ReplayRecorder(world, format, true, directory, "ballista"))
            {
                path = recorder.LogPath;
                world.Execute(new ClientState.OpBallistaModeChange(false));
                world.Execute(new ClientState.OpBallistaModeChange(true));
            }
            float progress = 0;
            var replay = ReplayParserLog.Parse(path, ref progress, default);
            var playback = new ReplayPlayer(replay);
            playback.AdvanceTo(DateTime.MaxValue, static () => { });
            check(replay.Ops.OfType<ClientState.OpBallistaModeChange>().Any(op => !op.Value), "回放保留炮台模式退出事件 " + format);
            check(playback.WorldState.Client.BallistaMode, "炮台模式回放往返保持最终状态 " + format);
        }
    }

    private static Actor Create(WorldState world, ulong id, uint oid, ActorType type = ActorType.Enemy)
    {
        world.Execute(new ActorState.OpCreate(id, oid, (int)(id & 255), 0, "fixture", 0, type, Class.None, 100,
            default, 0.5f, new(1000, 1000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0, 0));
        return world.Actors.Find(id)!;
    }
}

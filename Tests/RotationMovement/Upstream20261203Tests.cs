using System.Reflection;
using System.Runtime.CompilerServices;
using BossMod;
using BossMod.Autorotation;
using BossMod.Components;

static class Upstream20261203Tests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static void Run(RotationModuleManager manager, Action<bool, string> check)
    {
        RestrictionFlags(check);
        TimelineState(check);
        Invulnerability(check);
        MovementConfiguration(manager, check);
        Registrations(check);
        ImageTail(check);
        var normal = AIHints.GoalSingleTarget(new WPos(0, 0), default, Positional.Rear, 5f);
        var cushioned = AIHints.GoalSingleTarget(new WPos(0, 0), default, Positional.Rear, 5f, 0.5f);
        check(normal(new(2f, -2.1f)) == 2f && cushioned(new(2f, -2.1f)) == 1f, "身位缓冲收紧角度边界并保留旧默认值");
        check(cushioned(new(0f, -2f)) == 2f && cushioned(new(0f, -5.1f)) == 0f, "身位缓冲保持正确身位且不扩大攻击距离");
    }

    private static void RestrictionFlags(Action<bool, string> check)
    {
        check(!AIHints.SpecialMode.NoActions.HasFlag(AIHints.SpecialMode.NoMovement), "仅禁动作与禁止移动独立表示");
        check(AIHints.SpecialMode.Pyretic.HasFlag(AIHints.SpecialMode.NoActions)
            && AIHints.SpecialMode.Pyretic.HasFlag(AIHints.SpecialMode.NoMovement), "热病同时禁止动作和移动");
        check(AIHints.SpecialMode.PyreticMove == AIHints.SpecialMode.NoMovement, "旧移动限制名称保留兼容值");

        var world = new WorldState(10000000, "sync-20261203");
        world.Frame = new(DateTime.UnixEpoch, 0, 0, 0, 0, 1);
        var actor = Create(world, 1, 0xBAB);
        using var module = BossModuleRegistry.CreateModuleForActor(world, actor, BossModuleInfo.Maturity.Contributed)!;
        var component = new StayMove(module);
        var hints = new AIHints();
        var activation = DateTime.UnixEpoch.AddSeconds(2);
        var finish = activation.AddSeconds(1);
        foreach (var (requirement, expected) in new[]
        {
            (StayMove.Requirement.NoActions, AIHints.SpecialMode.NoActions),
            (StayMove.Requirement.Stay2, AIHints.SpecialMode.NoMovement),
            (StayMove.Requirement.Stay, AIHints.SpecialMode.Pyretic),
            (StayMove.Requirement.Move, AIHints.SpecialMode.MustMove),
        })
        {
            hints.Clear();
            component.PlayerStates[0] = new(requirement, activation, finish: finish);
            component.AddAIHints(0, actor, default, hints);
            check(hints.ImminentSpecialMode == (expected, activation, finish), "动作和移动限制保留激活及结束时间 " + requirement);
        }
        component.PlayerStates[0] = new(StayMove.Requirement.Stay2, activation);
        actor.PrevPosRot = actor.PosRot;
        actor.PosRot.X += 1;
        var text = new BossComponent.TextHints();
        component.AddHints(0, actor, text);
        check(text.Any(h => h.Item2), "停步提示比较当前与上一帧位置");
    }

    private static void TimelineState(Action<bool, string> check, [CallerFilePath] string source = "")
    {
        var world = new WorldState(10000000, "sync-20261203");
        world.Frame = new(DateTime.UnixEpoch.AddHours(1), 0, 0, 0, 0, 1);
        var actor = Create(world, 0x10000001, 0x1E8536);
        var animations = 0;
        var timelineChanges = 0;
        using var events = new EventSubscriptions(
            world.Actors.EventObjectAnimation.Subscribe((_, _, _) => ++animations),
            world.Actors.TimelineStateChanged.Subscribe((_, _, _) => ++timelineChanges));
        world.Execute(new ActorState.OpEventObjectAnimation(actor.InstanceID, 4, 8));
        check(actor.TimelineState == 4 && animations == 1 && timelineChanges == 1, "旧动画事件更新时间轴并保留旧回调");
        world.Execute(new ActorState.OpTimelineStateChange(actor.InstanceID, 16, 0));
        check(actor.TimelineState == 16 && animations == 1 && timelineChanges == 2, "初始状态同步通过独立回调避免重复触发旧动画机制");

        var snapshot = new WorldState(world.QPF, world.GameVersion);
        foreach (var operation in world.CompareToInitial())
            snapshot.Execute(operation);
        check(snapshot.Actors.Find(actor.InstanceID)?.TimelineState == 16, "状态快照保留事件物体的当前时间轴");

        var root = new FileInfo(source).Directory!.Parent!.Parent!;
        var directory = new DirectoryInfo(Path.Combine(root.FullName, "temp", "regression-20261203-" + Guid.NewGuid().ToString("N")));
        directory.Create();
        foreach (var format in new[] { ReplayLogFormat.TextCondensed, ReplayLogFormat.BinaryUncompressed, ReplayLogFormat.BinaryCompressed })
        {
            string path;
            using (var recorder = new ReplayRecorder(world, format, true, directory, "timeline"))
            {
                path = recorder.LogPath;
                world.Execute(new ActorState.OpTimelineStateChange(actor.InstanceID, 32, 64));
            }
            float progress = 0;
            var replay = ReplayParserLog.Parse(path, ref progress, default);
            var player = new ReplayPlayer(replay);
            player.AdvanceTo(DateTime.MaxValue, static () => { });
            check(player.WorldState.Actors.Find(actor.InstanceID)?.TimelineState == 32, "新时间轴事件在回放格式中往返 " + format);
            check(replay.Ops.OfType<ActorState.OpTimelineStateChange>().Any(o => o.State == 32 && o.Mask == 64), "时间轴掩码保持完整 " + format);
        }
    }

    private static void Invulnerability(Action<bool, string> check)
    {
        var world = new WorldState(10000000, "sync-20261203");
        world.Frame = new(DateTime.UnixEpoch, 0, 0, 0, 0, 1);
        var player = Create(world, 1, 0, ActorType.Player);
        world.Execute(new PartyState.OpModify(0, new(1, player.InstanceID, false, "fixture")));
        var enemy = Create(world, 2, 0xBAB);
        world.Execute(new ActorState.OpStatus(enemy.InstanceID, 0, new(151, 0, world.FutureTime(20), enemy.InstanceID)));
        world.Execute(new ActorState.OpStatus(enemy.InstanceID, 1, new(198, 0, world.FutureTime(20), enemy.InstanceID)));
        using var modules = new BossModuleManager(world);
        using var zones = new ZoneModuleManager(world);
        using var builder = new AIHintsBuilder(world, modules, zones, null);
        var hints = new AIHints();
        builder.Update(hints, 0, false);
        check(hints.FindEnemy(enemy)?.Priority == AIHints.Enemy.PriorityInvincible, "晚初始化仍识别已有无敌状态");
        world.Execute(new ActorState.OpStatus(enemy.InstanceID, 0, default));
        builder.Update(hints, 0, false);
        check(hints.FindEnemy(enemy)?.Priority == AIHints.Enemy.PriorityInvincible, "移除一个无敌状态时保留另一个状态的约束");
        world.Execute(new ActorState.OpStatus(enemy.InstanceID, 1, default));
        builder.Update(hints, 0, false);
        check(hints.FindEnemy(enemy) is { } target && target.Priority != AIHints.Enemy.PriorityInvincible, "所有无敌状态结束后解除目标限制");
    }

    private static void MovementConfiguration(RotationModuleManager manager, Action<bool, string> check)
    {
        var type = typeof(AIHints).Assembly.GetType("BossMod.AI.AIConfig", true)!;
        var aiType = typeof(AIHints).Assembly.GetType("BossMod.AI.AIManager", true)!;
        var config = Service.Config._nodes[type];
        var field = type.GetField("MovementMode")!;
        var enabled = type.GetField("Enabled")!;
        var commands = typeof(Service).GetField("<CommandManager>k__BackingField", All)!;
        var singleton = aiType.GetField("Instance")!;
        var savedCommands = commands.GetValue(null);
        var savedSingleton = singleton.GetValue(null);
        var savedMode = field.GetValue(config);
        var savedPresets = manager.Presets.ToArray();
        var savedEnabled = enabled.GetValue(config);
        IDisposable? fixture = null;
        try
        {
            commands.SetValue(null, IpcProxy.Create(commands.FieldType, (method, _) => method.ReturnType == typeof(bool) ? true : null));
            // Controller construction only captures the native service references. This test never executes native movement.
            var ai = Activator.CreateInstance(aiType, manager, null, null)!;
            fixture = (IDisposable)ai;
            manager.Clear();
            var first = new Preset("输出");
            var second = new Preset("移动");
            manager.Activate(first);
            manager.Activate(second);
            aiType.GetMethod("SetConfigEnabled")!.Invoke(ai, [true]);
            var behavior = aiType.GetField("Beh")!.GetValue(ai)!;
            var generation = behavior.GetType().GetField("_generation", All)!;
            var before = (int)generation.GetValue(behavior)!;
            field.SetValue(config, Enum.Parse(field.FieldType, "PositionalOnly"));
            config.Modified.Fire();
            check((int)generation.GetValue(behavior)! > before, "移动模式切换使旧异步结果失效");
            check(manager.Presets.SequenceEqual([first, second]), "自动移动设置切换保留多预设顺序");
        }
        finally
        {
            fixture?.Dispose();
            field.SetValue(config, savedMode);
            enabled.SetValue(config, savedEnabled);
            commands.SetValue(null, savedCommands);
            singleton.SetValue(null, savedSingleton);
            manager.Clear();
            foreach (var preset in savedPresets)
                manager.Activate(preset);
        }
    }

    private static void Registrations(Action<bool, string> check)
    {
        foreach (var (oid, group, name) in new (uint, uint, uint)[] { (0xBAB, 77, 2832), (0xD27, 81, 3047), (0x25E3, 636, 7950) })
        {
            var world = new WorldState(10000000, "sync-20261203");
            using var module = BossModuleRegistry.CreateModuleForActor(world, Create(world, 1, oid), BossModuleInfo.Maturity.Contributed);
            check(module?.Info is { Maturity: BossModuleInfo.Maturity.Contributed } info && info.GroupID == group && info.NameID == name, "新增模块使用真实身份并默认可加载 " + oid.ToString("X"));
            module!.StateMachine.Start(world.CurrentTime);
            check(module.Components.Count > 0, "新增模块状态机实际激活机制 " + oid.ToString("X"));
        }
        var pluginInterface = typeof(Service).GetProperty("PluginInterface")!;
        var savedInterface = pluginInterface.GetValue(null);
        pluginInterface.SetValue(null, null);
        try
        {
            foreach (var (cfc, expected) in new (uint, string)[] { (1000, "MindOverManor"), (925, "FangsOfTheViper"), (459, "AVermilionVendetta"), (458, "TheCrimsonDuelist"), (245, "WithHeartAndSteel"), (461, "Nightkin") })
            {
                var world = new WorldState(10000000, "sync-20261203");
                using var zone = ZoneModuleRegistry.CreateModule(world, cfc, BossModuleInfo.Maturity.Contributed);
                check(zone is BossMod.QuestBattle.QuestBattle && zone.GetType().Name == expected, "新增职业任务通过正式注册入口加载 " + cfc);
                check(zone is BossMod.QuestBattle.QuestBattle quest && quest.DefineObjectives(world).Count > 0, "新增职业任务包含实际目标 " + cfc);
            }
        }
        finally { pluginInterface.SetValue(null, savedInterface); }
    }

    private static void ImageTail(Action<bool, string> check)
    {
        foreach (var count in Enumerable.Range(1, 7))
        {
            var data = Enumerable.Repeat((byte)100, count * 4).ToArray();
            var image = new ImageData(count, 1, data).Tint(0x0A0A0A0A, 0);
            check(image.Data.All(b => b == 110), "纹理着色保留向量尾部像素 " + count);
        }
    }

    private static Actor Create(WorldState world, ulong id, uint oid, ActorType type = ActorType.Enemy)
    {
        world.Execute(new ActorState.OpCreate(id, oid, (int)(id & 255), 0, "fixture", 0, type, Class.None, 100,
            default, 0.5f, new(1000, 1000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0, 0));
        return world.Actors.Find(id)!;
    }
}

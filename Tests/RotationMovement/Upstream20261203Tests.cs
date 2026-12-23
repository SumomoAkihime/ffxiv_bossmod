using System.Reflection;
using System.Runtime.CompilerServices;
using BossMod;
using BossMod.Autorotation;
using BossMod.Components;

static class Upstream20261203Tests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static void Run(PlanManager manager, Action<bool, string> check)
    {
        Program.Suite(nameof(RestrictionFlags), () => RestrictionFlags(check));
        Program.Suite(nameof(TimelineState), () => TimelineState(check));
        Program.Suite(nameof(Invulnerability), () => Invulnerability(check));
        Program.Suite(nameof(MovementConfiguration), () => MovementConfiguration(manager, check));
        Program.Suite(nameof(Registrations), () => Registrations(check));
        Program.Suite(nameof(ImageTail), () => ImageTail(check));
        var normal = AIHints.GoalSingleTarget(new WPos(0, 0), default, Positional.Rear, 5f);
        var cushioned = AIHints.GoalSingleTarget(new WPos(0, 0), default, Positional.Rear, 5f, 0.5f);
        check(normal(new(2f, -2.1f)) == 2f && cushioned(new(2f, -2.1f)) == 1f, "身位缓冲收紧角度边界并保留旧默认值");
        check(cushioned(new(0f, -2f)) == 2f && cushioned(new(0f, -5.1f)) == 0f, "身位缓冲保持正确身位且不扩大攻击距离");
    }

    private static void RestrictionFlags(Action<bool, string> check)
    {
        var hints = new AIHints();
        var now = DateTime.UnixEpoch;
        foreach (var mode in new[] { AIHints.SpecialMode.NoMovement, AIHints.SpecialMode.Pyretic, AIHints.SpecialMode.Freezing })
        {
            hints.AddSpecialMode(mode, now.AddSeconds(1), now.AddSeconds(3));
            hints.AddSpecialMode(AIHints.SpecialMode.Misdirection, now.AddSeconds(2));
            check(hints.ImminentSpecialMode == (mode, now.AddSeconds(1), now.AddSeconds(3)), "最近的特殊机制保留开始和结束时刻 " + mode);
            hints.Clear();
            check(hints.ImminentSpecialMode == default, "帧清理释放特殊机制 " + mode);
        }
    }

    private static void TimelineState(Action<bool, string> check, [CallerFilePath] string source = "")
    {
        var world = new WorldState(10000000, "timeline");
        var boss = Create(world, 2, 0xBAB);
        var events = new List<(Actor, ushort)>();
        using (world.Actors.PlayActionTimelineEvent.Subscribe((a, id) => events.Add((a, id))))
        {
            world.Execute(new ActorState.OpPlayActionTimelineEvent(2, 11));
            world.Execute(new ActorState.OpPlayActionTimelineEvent(2, 12));
        }
        world.Execute(new ActorState.OpPlayActionTimelineEvent(2, 13));
        check(events.SequenceEqual(new (Actor, ushort)[] { (boss, 11), (boss, 12) }), "动作时间轴保留顺序，释放订阅后停止接收");
    }

    private static void Invulnerability(Action<bool, string> check)
    {
        var world = new WorldState(10000000, "sync-20261203");
        world.Frame = new(DateTime.UnixEpoch, 0, 0, 0, 0, 1);
        var player = Create(world, 1, 0, ActorType.Player);
        world.Execute(new PartyState.OpModify(0, new(1, player.InstanceID, false)));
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

    private static void MovementConfiguration(PlanManager manager, Action<bool, string> check)
    {
        var aiType = typeof(PlanManager).Assembly.GetType("BossMod.AI.AIConfig", true)!;
        var config = Service.Config._nodes[aiType];
        var field = aiType.GetField("ForbidMovement")!;
        var old = field.GetValue(config);
        try
        {
            field.SetValue(config, true);
            check((bool)field.GetValue(config)! && manager.Player != null, "禁止移动保留正在使用的职业宿主");
        }
        finally { field.SetValue(config, old); }
    }

    private static void Registrations(Action<bool, string> check)
    {
        foreach (var (oid, group, name) in new (uint, uint, uint)[] { (0xBAB, 77, 2832), (0xD27, 81, 3047), (0x25E3, 636, 7950) })
        {
            var world = new WorldState(10000000, "sync-20261203");
            using var module = Program.CreateModuleForActor(world, Create(world, 1, oid), BossModuleInfo.Maturity.Contributed);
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
            var mixed = new ImageData(count, 1, data).Tint(0x00FF000A, 0x05_00_FF_00);
            byte[] expected = [110, 0, 255, 95];
            check(mixed.Data.Select((value, index) => value == expected[index % 4]).All(equal => equal),
                "纹理向量和尾部按通道执行饱和加减 " + count);
        }
    }

    private static Actor Create(WorldState world, ulong id, uint oid, ActorType type = ActorType.Enemy)
    {
        world.Execute(new ActorState.OpCreate(id, oid, (int)(id & 255), 0, "fixture", 0, type, Class.None, 100,
            default, 0.5f, new(1000, 1000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0, 0));
        return world.Actors.Find(id)!;
    }
}

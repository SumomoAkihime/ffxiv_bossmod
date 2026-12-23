using BossMod;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;
using BossMod.Components;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

static class Upstream20261217Tests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Assembly Product = typeof(AIHints).Assembly;
    private static Type Internal(string name) => Product.GetType(name, true)!;
    private static BossComponent Component(BossModule module, string name)
    {
        var component = (BossComponent)Activator.CreateInstance(Internal(name), module)!;
        module.Components.Add(component);
        return component;
    }

    public static void Run(Action<bool, string> check, [CallerFilePath] string source = "")
    {
        var root = new FileInfo(source).Directory!.Parent!.Parent!;
        var directory = new DirectoryInfo(Path.Combine(root.FullName, "temp", "regression-20261217-" + Guid.NewGuid().ToString("N")));
        directory.Create();
        Program.Suite(nameof(JobActionQueue), () => JobActionQueue(directory, check));
        Program.Suite(nameof(PartyFiltering), () => PartyFiltering(check));
        Program.Suite(nameof(Prediction), () => Prediction(check));
        Program.Suite(nameof(Magnetism), () => Magnetism(check));
        Program.Suite(nameof(Meteor), () => Meteor(check));
        Program.Suite(nameof(Uwu), () => Uwu(check));
        Program.Suite(nameof(AwakenedChargeOrder), () => AwakenedChargeOrder(check));
        Program.Suite(nameof(ChargeFallback), () => ChargeFallback(check));
        Program.Suite(nameof(EventState), () => EventState(directory, check));
        Program.Suite(nameof(Headsman), () => Headsman(check));
    }

    private static WorldState World()
    {
        var world = new WorldState(10000000, "sync-20261217");
        world.Frame = new(DateTime.UnixEpoch.AddHours(10), 0, 0, 0, 0, 1);
        return world;
    }

    private static Actor Create(WorldState world, ulong id, uint oid = 0, int slot = -1, WPos position = default)
    {
        var ally = slot >= 0;
        world.Execute(new ActorState.OpCreate(id, oid, (int)(id & 255), 0, "fixture", 0, ally ? ActorType.Player : ActorType.Enemy,
            ally ? Class.PLD : Class.None, 100, new(position.X, 0, position.Z, 0), .5f, new(500, 1000, 0, 10000, 10000), true, ally, 0, 0, 0));
        if (ally)
            world.Execute(new PartyState.OpModify(slot, new(id, id, false)));
        return world.Actors.Find(id)!;
    }

    private static void JobActionQueue(DirectoryInfo directory, Action<bool, string> check)
    {
        var world = World();
        var player = Create(world, 1, slot: 0);
        using var modules = new BossModuleManager(world);
        var hints = new AIHints();
        using var plan = new PlanManager(new PlanDatabase(Path.Combine(directory.FullName, "plans")), modules, hints);
        var probe = new OutputProbe(plan, player);
        Actor? target = player;
        probe.Execute(new StrategyValues([]), ref target, 0, false);
        check(hints.ActionsToExecute.Entries.Single().Target == player, "职业模块经 V2 宿主提交动作");
        hints.Clear();
        check(hints.ActionsToExecute.Entries.Count == 0, "新帧清除建议动作");
    }
    private static void PartyFiltering(Action<bool, string> check)
    {
        var world = World();
        using var module = Program.CreateModuleForActor(world, Create(world, 200, 0xBAB), BossModuleInfo.Maturity.Contributed)!;
        foreach (var include in new[] { false, true })
        {
            var cleanse = new CleanseHint(module, 200, includeAlliance: include);
            foreach (var slot in new[] { 0, 7, 8, 23, 24 })
            {
                var actor = world.Party[slot] ?? Create(world, (ulong)(slot + 1), slot: slot);
                var status = new ActorStatus(200, 0, world.FutureTime(5), 0);
                cleanse.OnStatusGain(actor, ref status);

                var hints = new AIHints();
                cleanse.AddAIHints(0, actor, default, hints);
                var expected = include || slot < 8 || slot >= 24;
                check(hints.ShouldCleanse[slot] == expected, "驱散队伍与NPC过滤 " + slot + "/" + include);
                var otherView = new AIHints();
                cleanse.AddAIHints(8, world.Party[8] ?? actor, default, otherView);
                check(otherView.ShouldCleanse[slot] == (include || slot is >= 8 and < 16 or >= 24),
                    "驱散提示依据观察者所在小队过滤，保留 NPC " + slot + "/" + include);
                cleanse.OnStatusLose(actor, ref status);

            }
        }
    }

    private static void Prediction(Action<bool, string> check)
    {
        var world = World();
        var actor = Create(world, 1, 0xBAB);
        using var module = Program.CreateModuleForActor(world, actor, BossModuleInfo.Maturity.Contributed)!;
        var predicted = new SimpleAOEs(module, 1, new AOEShapeCircle(3f));
        var cast = new ActorCastInfo { Action = new(ActionType.Spell, 1), TotalTime = 5f };
        predicted.OnCastStarted(actor, cast);
        check(predicted.ActiveAOEs(0, actor).Length == 1, "读条开始登记范围");
        predicted.OnCastFinished(actor, cast);
        check(predicted.ActiveAOEs(0, actor).Length == 0, "施法取消或结束清理预测");
        var source = Create(world, 2);
        var active = true;
        var zone = new Voidzone(module, 3, _ => active ? [source] : []);
        zone.Update();
        var aoe = zone.ActiveAOEs(0, actor)[0];
        check(aoe.Origin == source.Position, "持续地面范围跟随来源");
        source.PosRot = new(2, 0, 0, 0);
        zone.Update();
        check(zone.ActiveAOEs(0, actor)[0].Origin == source.Position, "来源移动后范围更新");
        active = false; zone.Update();
        check(zone.ActiveAOEs(0, actor).Length == 0, "来源消失后清理延迟AOE");
    }

    private static void Magnetism(Action<bool, string> check)
    {
        var world = World(); var player = Create(world, 1, slot: 0);
        var boss = Create(world, 2, 0x3D18, position: new(-600, -300));
        using var module = Program.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        module.StateMachine.Start(world.CurrentTime);
        var magnetism = module.Components.OfType<GenericKnockback>().Single();
        var center = module.Center;
        check(magnetism.DestinationUnsafe(0, player, center + new WDir(100, 0)), "磁力击退拒绝场外落点");
        check(magnetism.ActiveKnockbacks(-1, player).Length == 0 && magnetism.ActiveKnockbacks(24, player).Length == 0, "磁力忽略非法槽位");
        var field = new SDKnockbackInCircleAwayFromOriginPlusMixedAOEsPlusSingleCircleIntersection(default, new(-20, 0), 19, 10, new SDUnion([]), default, 5.5f, false);
        check(field.Contains(new(-6, 0)) && field.Distance(new(-6, 0)) <= 0, "复合击退的包含与距离都拒绝穿越死亡区");
        check(field.Contains(new(18, 10)) && field.Distance(new(18, 10)) <= 0, "复合击退的包含与距离都拒绝场外落点");
        check(!field.Contains(new(-6, 8)), "复合击退允许安全路径");
    }

    private static void Meteor(Action<bool, string> check)
    {
        var world = World(); var player = Create(world, 1, slot: 0);
        var boss = Create(world, 2, 0x932, position: new(-110, -368.35f));
        using var module = Program.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        module.StateMachine.Start(world.CurrentTime);
        var meteor = module.Components.OfType<GenericLineOfSightAOE>().Single();
        var comet = Create(world, 3, 0x936, position: boss.Position + new WDir(10, 0));
        meteor.OnActorCreated(comet);
        var cast = new ActorCastInfo { Action = new(ActionType.Spell, 1756), Location = boss.PosRot.XYZ(), TotalTime = 10 };
        boss.CastInfo = cast;
        meteor.OnCastStarted(boss, cast);
        check(meteor.Blockers.Count == 0, "刚生成但未落地的彗星不提供遮挡");
        meteor.OnEventCast(comet, new(new(ActionType.Spell, 768), 0, 0, 0, default, 0, 0, default));
        check(meteor.Blockers.Count == 1 && meteor.Safezones.Count > 0, "彗星落地事件更新实际安全区");
        meteor.OnEventCast(comet, new(new(ActionType.Spell, 769), 0, 0, 0, default, 0, 0, default));
        check(meteor.Blockers.Count == 0, "彗星碎裂事件移除遮挡");
        boss.CastInfo = null;
        meteor.OnCastFinished(boss, cast);
        check(meteor.Origin == null && meteor.Safezones.Count == 0, "陨石取消或结束后没有残留安全区");
    }

    private static void Uwu(Action<bool, string> check)
    {
        var world = World(); var player = Create(world, 1, slot: 0, position: new(100, 100));
        using var module = Program.CreateModuleForActor(world, Create(world, 2, 0x2212, position: new(100, 100)), BossModuleInfo.Maturity.Contributed)!;
        const string ns = "BossMod.Stormblood.Ultimate.UWU.";
        var party = Component(module, ns + "PartyPositioning");
        var nails = Component(module, ns + "P2Nails");
        var cycle = (GenericAOEs)Component(module, ns + "P2CrimsonCyclone");
        var charges = Component(module, ns + "P2AwakenedCharges");
        for (var i = 0; i < 4; ++i)
        {
            var rotation = (i * 90).Degrees();
            var source = Create(world, (ulong)(i + 10), 0x221A, position: module.Center - rotation.ToDirection() * 20);
            source.PosRot.W = rotation.Rad;
            var nail = Create(world, (ulong)(i + 20), (uint)BossMod.Stormblood.Ultimate.UWU.OID.InfernalNail,
                position: module.Center - rotation.ToDirection() * 10);
            nails.OnEventCast(nail, new(ActionID.MakeSpell(BossMod.Stormblood.Ultimate.UWU.AID.InfernalSurge), 0, 0, 0, default, 0, 0, default));
            cycle.OnActorPlayActionTimelineEvent(source, 0x1E43);
        }
        check(cycle.ActiveAOEs(0, player).Length > 0, "绝神兵四冲锋在实际读条前预测");
        var hints = new AIHints(); cycle.AddAIHints(0, player, default, hints);
        charges.AddAIHints(0, player, default, hints);
        check(hints.GoalZones.Count == 2 && hints.ForbiddenZones.Count > 0, "绝神兵多冲锋提供安全扇区和路径目标");
        for (var i = 0; i < 4; ++i)
            cycle.OnEventCast(module.PrimaryActor, new(ActionID.MakeSpell(BossMod.Stormblood.Ultimate.UWU.AID.CrimsonCyclone), 0, 0, 0, default, 0, 0, default));
        check(cycle.NumCasts == 4 && cycle.ActiveAOEs(0, player).Length == 0, "四次冲锋结算后清理预测");
        hints.Clear(); cycle.AddAIHints(0, player, default, hints);
        check(hints.GoalZones.Count == 0 && hints.ForbiddenZones.Count == 0, "冲锋结束释放走位约束");
        module.ClearComponents(c => c.GetType().Name is "P2CrimsonCyclone" or "P2AwakenedCharges");
        var disappear = States(module.StateMachine.Phases[1].InitialState).Single(state => (state.ID & 0x00FFFFFF) == 0x042000);
        disappear.Enter?.Invoke();
        check(module.Components.Any(c => c.GetType().Name == "P2CrimsonCyclone"), "伊弗利特消失即激活预测组件，不等下一状态");
        module.StateMachine.Phases[4].Enter?.Invoke();
        check(module.Components.Any(c => c.GetType().Name == "P1EyeOfTheStorm"), "神兵末阶段实际激活风眼");

    }

    private static void ChargeFallback(Action<bool, string> check)
    {
        var world = World();
        var player = Create(world, 1, slot: 0, position: new(100, 100));
        using var module = Program.CreateModuleForActor(world, Create(world, 2, 0x2212, position: new(100, 100)), BossModuleInfo.Maturity.Contributed)!;
        const string ns = "BossMod.Stormblood.Ultimate.UWU.";
        var cycle = (GenericAOEs)Component(module, ns + "P2CrimsonCyclone");
        var first = Create(world, 10, 0x221A, position: new(100, 80));
        cycle.OnActorPlayActionTimelineEvent(first, 0x1E43);
        cycle.OnActorPlayActionTimelineEvent(first, 0x1E43);
        check(cycle.ActiveAOEs(0, player) is [{ Risky: false }], "普通单冲保持一次非强制预警");
        cycle.OnActorPlayActionTimelineEvent(Create(world, 11, 0x221A, position: new(80, 100)), 0x1E43);
        check(cycle.ActiveAOEs(0, player).Length == 2, "普通双冲保留两个预警");

        module.ClearComponents(c => c == cycle);
        cycle = (GenericAOEs)Component(module, ns + "P2CrimsonCyclone");
        Component(module, ns + "P2AwakenedCharges");
        Component(module, ns + "P2Nails");
        for (ulong id = 20; id < 24; ++id)
            cycle.OnActorPlayActionTimelineEvent(Create(world, id, 0x221A, position: first.Position), 0x1E43);
        var hints = new AIHints();
        cycle.AddAIHints(0, player, default, hints);
        check(hints.GoalZones.Count == 0 && hints.ForbiddenZones.Count == 0, "缺失火神柱顺序时不猜测走位");
        world.Execute(new ActorState.OpCastInfo(20, new ActorCastInfo { Action = new(ActionType.Spell, 11103), TotalTime = 3 }));
        check(cycle.ActiveAOEs(0, player) is [{ Risky: true }], "缺失火神柱事件时仍显示实际冲锋读条");
        world.Execute(new ActorState.OpCastInfo(20, null));
        check(cycle.ActiveAOEs(0, player).IsEmpty, "回退读条取消后移除危险区");
    }

    private static void AwakenedChargeOrder(Action<bool, string> check)
    {
        var world = World();
        var player = Create(world, 1, slot: 0, position: new(100, 100));
        using var module = Program.CreateModuleForActor(world, Create(world, 2, 0x2212, position: new(100, 100)), BossModuleInfo.Maturity.Contributed)!;
        const string ns = "BossMod.Stormblood.Ultimate.UWU.";
        Component(module, ns + "P2Nails");
        var sources = new Actor[4];
        for (var i = 0; i < sources.Length; ++i)
        {
            var angle = (i * 45f).Degrees();
            sources[i] = Create(world, (ulong)(10 + i), 0x221A, position: module.Center - angle.ToDirection() * 20);
            sources[i].PosRot.W = angle.Rad;
            var nail = Create(world, (ulong)(20 + i), 0x221B, position: module.Center - angle.ToDirection() * 10);
            world.Execute(new ActorState.OpDead(nail.InstanceID, true));
            world.Execute(new ActorState.OpCastEvent(nail.InstanceID, new(new(ActionType.Spell, 11096), 0, 0, 0, default, 0, 0, default)));
        }

        var disappear = States(module.StateMachine.Phases[1].InitialState).Single(state => (state.ID & 0x00FFFFFF) == 0x042000);
        disappear.Enter?.Invoke();
        var cycle = module.Components.OfType<GenericAOEs>().Single(c => c.GetType().Name == "P2CrimsonCyclone");
        world.Execute(new ActorState.OpStatus(sources[0].InstanceID, 0, new(1529, 0, world.FutureTime(30), 0)));
        foreach (var i in new[] { 3, 1, 1, 2, 0 })
            world.Execute(new ActorState.OpPlayActionTimelineEvent(sources[i].InstanceID, 0x1E43));
        var aoes = cycle.ActiveAOEs(0, player).ToArray().OrderBy(a => a.Activation).ToArray();
        check(aoes.Length == 3 && aoes[0].ActorID == sources[0].InstanceID && aoes[1].ActorID == sources[1].InstanceID,
            "冲锋按火神柱死亡顺序预测，重复死亡与乱序动画不会提前推进");
        check(aoes[0].Activation == world.FutureTime(5.2) && Math.Abs((aoes[1].Activation - aoes[0].Activation).TotalSeconds - 1.4) < 0.001,
            "首冲和后续冲锋使用独立判定时间");
        void Hit(int i, uint aid) => world.Execute(new ActorState.OpCastEvent(sources[i].InstanceID,
            new(new(ActionType.Spell, aid), 0, 0, 0, default, 0, 0, default)));
        Hit(0, 11103);
        Hit(0, 11103);
        check(cycle.NumCasts == 1 && cycle.ActiveAOEs(0, player).Length == 5, "首冲只结算一次并显示觉醒十字");
        Hit(0, 11104);
        check(cycle.ActiveAOEs(0, player).Length == 3, "十字伤害只移除十字预测");
        Hit(1, 11103);
        Hit(2, 11103);
        var hints = new AIHints();
        cycle.AddAIHints(0, player, default, hints);
        check(hints.GoalZones.Count == 0 && cycle.ActiveAOEs(0, player).Length == 1, "第三冲后释放路径目标，末冲危险区仍在");
        Hit(3, 11103);
        check(cycle.NumCasts == 4 && cycle.ActiveAOEs(0, player).IsEmpty, "第四冲后清空序列");
    }

    private static IEnumerable<StateMachine.State> States(StateMachine.State initial)
    {
        var visited = new HashSet<StateMachine.State>();
        var pending = new Stack<StateMachine.State>();
        pending.Push(initial);
        while (pending.TryPop(out var state))
        {
            if (!visited.Add(state))
                continue;
            yield return state;
            foreach (var next in state.NextStates ?? [])
                pending.Push(next);
        }
    }

    private static void Headsman(Action<bool, string> check)
    {
        var world = World();
        var player = Create(world, 1, slot: 0);
        var info = BossModuleRegistry.RegisteredModules.Values.Single(i => i.ModuleType.Name == "D112FourHeadsmen");
        var boss = Create(world, 2, info.PrimaryActorOID);
        using var module = Program.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        module.StateMachine.Start(world.CurrentTime);
        check(module.Components.OfType<CleanseHint>().Count() == 2, "四手刑吏状态机同时激活两种死宣驱散");
        var status = new ActorStatus(5185, 0, world.FutureTime(10), boss.InstanceID);
        var hints = new AIHints();
        foreach (var cleanse in module.Components.OfType<CleanseHint>())
        {
            cleanse.OnStatusGain(player, ref status);
            cleanse.AddAIHints(0, player, default, hints);
        }
        check(hints.ShouldCleanse[0], "真实模块处理 5185 驱散");
    }

    private static void EventState(DirectoryInfo directory, Action<bool, string> check)
    {
        var world = World();
        var boss = Create(world, 200, 0xBAB);
        world.Execute(new ActorState.OpEventState(boss.InstanceID, 7));
        check(boss.EventState == 7, "事件状态应用于当前实体");

    }
}

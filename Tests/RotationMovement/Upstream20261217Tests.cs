using BossMod;
using BossMod.ActionTweaks;
using BossMod.ActionTweaks.CustomCombos;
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
        Suggestions(directory, check);
        PartyFiltering(check);
        Prediction(check);
        Magnetism(check);
        Meteor(check);
        Uwu(check);
        AttributeReplay(directory, check);
        Headsman(check);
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
            world.Execute(new PartyState.OpModify(slot, new(id, id, false, "fixture")));
        return world.Actors.Find(id)!;
    }

    private static void Suggestions(DirectoryInfo directory, Action<bool, string> check)
    {
        var world = World();
        var player = Create(world, 1, slot: 0);
        player.Class = Class.SAM;
        var enemy = Create(world, 2, 0xBAB);
        var real = new AIHints();
        var original = new AIHints.Enemy(enemy, 1, true);
        real.Enemies[enemy.CharacterSpawnIndex] = original;
        real.PotentialTargets.Add(original);
        real.HighestPotentialTargetPriority = 1;
        real.SetCleanseDeadline(0, world.FutureTime(4));
        real.GoalZones.Add(_ => 19);
        var db = new RotationDatabase(directory, new FileInfo(Path.Combine(directory.FullName, "empty-defaults.json")));
        using var bosses = new BossModuleManager(world);
        using var suggestions = new AutorotationSuggestions(world, real, db, bosses);
        var preset = new Preset("suggestion-fixture");
        var movementBuilt = 0;
        preset.AddModule(typeof(NormalMovement), NormalMovement.Definition(), (m, p) => { ++movementBuilt; return new NormalMovement(m, p); });
        var outputBuilt = 0;
        preset.AddModule(typeof(SuggestionProbe), new("probe", "", "", "", RotationModuleQuality.Good, new(~0ul), 100),
            (m, p) => { ++outputBuilt; return new SuggestionProbe(m, p); });
        db.Presets.UserPresets.Add(preset);
        var previousMovement = NormalMovement.Instance;
        for (var i = 0; i < 3; ++i)
        {
            suggestions.Update([preset.Name], 0, false);
            var suggested = suggestions.HintsFor(preset.Name)!;
            check(suggested.GoalZones.Count == 1, "建议每帧清理目标区，不累积旧目标");
            check(!ReferenceEquals(suggested.FindEnemy(enemy), original) && suggested.FindEnemy(enemy)?.ForbidDOTs == true, "建议修改克隆敌人");
            check(!original.ForbidDOTs && original.Priority == 1 && real.GoalZones.Count == 1, "建议不影响实际循环提示");
            check(suggested.ShouldCleanseAt(0, out var deadline) && deadline == world.FutureTime(4), "建议保留驱散期限");
        }
        check(movementBuilt == 0 && ReferenceEquals(NormalMovement.Instance, previousMovement), "建议不构造移动模块，不覆盖移动负责方");
        check(outputBuilt == 1, "同一预设反复激活不重建循环模块");
        var config = new ConfigRoot();
        config.Initialize();
        using (var slots = new SlotComboService(world, suggestions, config))
        {
            slots.Initialize();
            check(!slots.Enabled && !config.Get<CustomComboConfig>().Hotbars.Enabled, "自定义连招和独立布局默认关闭");
            check(typeof(SlotComboService).GetField("_executeSlotHook", All)!.GetValue(slots) == null, "关闭时不安装连招Hook");
            slots.Connect((h, f) => h.ActionsToExecute.Entries.FirstOrDefault(e => f(e.Action)));
            var combo = new SlotCombo { Preset = preset.Name, Actions = [(uint)BossMod.SAM.AID.Hakaze] };
            check(slots.Resolve(combo).Action == (uint)BossMod.SAM.AID.Gyofu, "白名单按技能升级链匹配建议");
            combo.Actions = [(uint)BossMod.SAM.AID.Jinpu];
            check(slots.Resolve(combo).Action == 0, "不允许的建议不会替换热键栏");
            world.Client.ComboState = new((uint)BossMod.SAM.AID.Hakaze, 10);
            check(slots.Resolve(combo).Action == (uint)BossMod.SAM.AID.Jinpu, "无匹配建议时继续原始连击");
            combo.Enabled = false;
            check(slots.Resolve(combo).Action == 0, "禁用格子恢复原始行为");
            world.Client.ComboState = default;
        }
        using (var turbo = new TurboHotbars(config))
        {
            turbo.Initialize();
            check(!config.Get<ActionTweaksConfig>().TurboHotbars, "按住连发默认关闭");
            check(typeof(TurboHotbars).GetField("_checkHotbarBindingsHook", All)!.GetValue(turbo) == null, "关闭时不安装连发Hook");
        }
        check(CustomComboData.Canonical((uint)BossMod.SAM.AID.Gyofu) == (uint)BossMod.SAM.AID.Hakaze, "晓风升级归并至刃风");
        check(CustomComboData.DisplayAction((uint)BossMod.SAM.AID.Hakaze, 100) == (uint)BossMod.SAM.AID.Gyofu, "高等级显示晓风");
        check(CustomComboData.DisplayAction((uint)BossMod.SAM.AID.Hakaze, 1) == (uint)BossMod.SAM.AID.Hakaze, "低等级保留刃风");
        var replacement = new Preset(preset.Name);
        replacement.AddModule(typeof(SuggestionProbe), new("replacement", "", "", "", RotationModuleQuality.Good, new(~0ul), 100),
            (m, p) => { ++outputBuilt; return new SuggestionProbe(m, p); });
        db.Presets.UserPresets[0] = replacement;
        suggestions.Update([preset.Name], 0, false);
        check(outputBuilt == 2, "同名的新预设替换旧模块");
        db.Presets.UserPresets.Clear();
        suggestions.Update([preset.Name], 0, false);
        check(suggestions.HintsFor(preset.Name) == null, "删除预设清理旧建议");
        db.Presets.UserPresets.Add(replacement);
        suggestions.Update([preset.Name], 0, false);
        world.Execute(new PartyState.OpModify(0, default));
        suggestions.Update([preset.Name], 0, false);
        check(suggestions.HintsFor(preset.Name) == null, "登出清理旧建议");
        var intermediate = typeof(SlotComboService).GetNestedType("HotbarUIIntermediate", All)!;
        check(Marshal.SizeOf(intermediate) == 0x43 && Marshal.OffsetOf(intermediate, "ActionId") == 0x14, "窄布局保持固定客户端声明的尺寸与偏移");
        check(typeof(RotationModuleManager).GetConstructor([typeof(RotationDatabase), typeof(BossModuleManager), typeof(AIHints), typeof(int)]) != null, "保留原循环管理器构造入口");
    }

    private sealed class SuggestionProbe(RotationModuleManager manager, Actor player) : RotationModule(manager, player)
    {
        public override void Execute(StrategyValues strategy, ref Actor? primaryTarget, float delay, bool moving)
        {
            foreach (var enemy in Hints.PotentialTargets)
                enemy.ForbidDOTs = true;
            Hints.GoalZones.Add(_ => 1);
            Hints.ActionsToExecute.Push(ActionID.MakeSpell(BossMod.SAM.AID.Gyofu), Player, 1000);
        }
    }

    private static void PartyFiltering(Action<bool, string> check)
    {
        var world = World();
        using var module = BossModuleRegistry.CreateModuleForActor(world, Create(world, 200, 0xBAB), BossModuleInfo.Maturity.Contributed)!;
        foreach (var include in new[] { false, true })
        {
            var cleanse = new CleanseHint(module, 200, includeAlliance: include);
            var doom = new DoomHint(module, 200, includeAlliance: include);
            foreach (var slot in new[] { 0, 7, 8, 23, 24 })
            {
                var actor = world.Party[slot] ?? Create(world, (ulong)(slot + 1), slot: slot);
                var status = new ActorStatus(200, 0, world.FutureTime(5), 0);
                cleanse.OnStatusGain(actor, ref status);
                doom.OnStatusGain(actor, ref status);
                var hints = new AIHints();
                cleanse.AddAIHints(0, actor, default, hints);
                doom.AddAIHints(0, actor, default, hints);
                var expected = include || slot < 8 || slot >= 24;
                check(hints.ShouldCleanseAt(slot, out _) == expected, "驱散队伍与NPC过滤 " + slot + "/" + include);
                check(hints.HasDoom(slot, out _) == expected, "治疗死宣队伍与NPC过滤 " + slot + "/" + include);
                cleanse.OnStatusLose(actor, ref status);
                doom.OnStatusLose(actor, ref status);
            }
        }
    }

    private sealed class PredictedProbe(BossModule module) : SimpleGenericAOE(module, 1, new AOEShapeCircle(3))
    {
        public void Start(WPos position) => Predict(position, default, WorldState.FutureTime(5));
    }
    private static void Prediction(Action<bool, string> check)
    {
        var world = World();
        var actor = Create(world, 1, 0xBAB);
        using var module = BossModuleRegistry.CreateModuleForActor(world, actor, BossModuleInfo.Maturity.Contributed)!;
        var predicted = new PredictedProbe(module);
        predicted.Start(new(2, 0));
        check(predicted.ActiveAOEs(0, actor).Length == 1, "单AOE预测立即可查询");
        predicted.OnCastFinished(actor, new ActorCastInfo { Action = new(ActionType.Spell, 1) });
        check(predicted.ActiveAOEs(0, actor).Length == 0, "施法取消或结束清理预测");
        predicted.Start(default);
        predicted.OnEventCast(actor, new(new(ActionType.Spell, 1), 0, 0, 0, default, 0, 0, default));
        check(predicted.ActiveAOEs(0, actor).Length == 0 && predicted.NumCasts == 1, "瞬发事件结算并清理预测");
        var source = Create(world, 2);
        var active = true;
        var zone = new Voidzone(module, 3, _ => active ? [source] : []) { ActivationDelay = 5 };
        var aoe = zone.ActiveAOEs(0, actor)[0];
        check(aoe.Activation == world.FutureTime(5), "持续地面AOE延迟生效");
        zone.Update();
        check(zone.ActiveAOEs(0, actor)[0].Activation == aoe.Activation, "更新不会不断延后地面AOE");
        var hints = new AIHints(); zone.AddAIHints(0, actor, default, hints);
        check(hints.TemporaryObstacles.Count == 0 && hints.ForbiddenZones.Count == 1, "延迟生效前不创建即时障碍");
        active = false; zone.Update();
        check(zone.ActiveAOEs(0, actor).Length == 0, "来源消失后清理延迟AOE");
    }

    private static void Magnetism(Action<bool, string> check)
    {
        var world = World(); var player = Create(world, 1, slot: 0);
        var boss = Create(world, 2, 0x3D18, position: new(-600, -300));
        using var module = BossModuleRegistry.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        module.StateMachine.Start(world.CurrentTime);
        var magnetism = module.Components.OfType<GenericKnockback>().Single();
        var center = module.Center;
        check(magnetism.TrajectoryUnsafe(0, player, center + new WDir(-6, 0), center + new WDir(6, 0)), "磁力击退不能穿越中央死亡区");
        check(!magnetism.TrajectoryUnsafe(0, player, center + new WDir(-6, 7), center + new WDir(6, 7)), "磁力击退允许绕开中央死亡区");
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
        using var module = BossModuleRegistry.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        module.StateMachine.Start(world.CurrentTime);
        var meteor = module.Components.OfType<GenericLineOfSightAOE>().Single();
        var comet = Create(world, 3, 0x936, position: boss.Position + new WDir(10, 0));
        meteor.OnActorCreated(comet);
        var cast = new ActorCastInfo { Action = new(ActionType.Spell, 1756), Location = boss.PosRot.XYZ(), TotalTime = 10 };
        meteor.OnCastStarted(boss, cast);
        check(meteor.Blockers.Count == 0, "刚生成但未落地的彗星不提供遮挡");
        meteor.OnEventCast(comet, new(new(ActionType.Spell, 768), 0, 0, 0, default, 0, 0, default));
        check(meteor.Blockers.Count == 1 && meteor.Safezones.Count > 0, "彗星落地事件更新实际安全区");
        meteor.OnEventCast(comet, new(new(ActionType.Spell, 769), 0, 0, 0, default, 0, 0, default));
        check(meteor.Blockers.Count == 0, "彗星碎裂事件移除遮挡");
        meteor.OnCastFinished(boss, cast);
        check(meteor.Origin == null && meteor.Safezones.Count == 0, "陨石取消或结束后没有残留安全区");
    }

    private static void Uwu(Action<bool, string> check)
    {
        var world = World(); var player = Create(world, 1, slot: 0, position: new(100, 100));
        using var module = BossModuleRegistry.CreateModuleForActor(world, Create(world, 2, 0x2212, position: new(100, 100)), BossModuleInfo.Maturity.Contributed)!;
        const string ns = "BossMod.Stormblood.Ultimate.UWU.";
        var party = Component(module, ns + "PartyPositioning");
        var nails = Component(module, ns + "P2Nails");
        var cycle = (GenericAOEs)Component(module, ns + "P2CrimsonCyclone2");
        var killed = (List<WPos>)nails.GetType().GetField("KilledOrder", All)!.GetValue(nails)!;
        for (var i = 0; i < 4; ++i)
        {
            var rotation = (i * 90).Degrees();
            var source = Create(world, (ulong)(i + 10), 0x221A, position: module.Center - rotation.ToDirection() * 20);
            source.PosRot.W = rotation.Rad;
            killed.Add(module.Center);
            cycle.OnActorPlayActionTimelineEvent(source, 0x1E43);
        }
        check(cycle.ActiveAOEs(0, player).Length > 0, "绝神兵四冲锋在实际读条前预测");
        var hints = new AIHints(); cycle.AddAIHints(0, player, default, hints);
        check(hints.GoalZones.Count == 2 && hints.ForbiddenZones.Count > 0, "绝神兵多冲锋提供安全扇区和路径目标");
        for (var i = 0; i < 4; ++i)
            cycle.OnEventCast(module.PrimaryActor, new(ActionID.MakeSpell(BossMod.Stormblood.Ultimate.UWU.AID.CrimsonCyclone), 0, 0, 0, default, 0, 0, default));
        check(cycle.NumCasts == 4 && cycle.ActiveAOEs(0, player).Length == 0, "四次冲锋结算后清理预测");
        hints.Clear(); cycle.AddAIHints(0, player, default, hints);
        check(hints.GoalZones.Count == 0 && hints.ForbiddenZones.Count == 0, "冲锋结束释放走位约束");
        module.ClearComponents(c => c.GetType().Name == "P2CrimsonCyclone2");
        var disappear = States(module.StateMachine.Phases[1].InitialState).Single(state => (state.ID & 0x00FFFFFF) == 0x042000);
        disappear.Enter?.Invoke();
        check(module.Components.Any(c => c.GetType().Name == "P2CrimsonCyclone2"), "伊弗利特消失即激活预测组件，不等下一状态");
        module.StateMachine.Phases[4].Enter?.Invoke();
        check(module.Components.Any(c => c.GetType().Name == "P1EyeOfTheStorm"), "神兵末阶段实际激活风眼");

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
        using var module = BossModuleRegistry.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        module.StateMachine.Start(world.CurrentTime);
        check(module.Components.OfType<CleanseHint>().Count() == 2, "四手刑吏状态机同时激活两种死宣驱散");
        var status = new ActorStatus(5185, 0, world.FutureTime(10), boss.InstanceID);
        var hints = new AIHints();
        foreach (var cleanse in module.Components.OfType<CleanseHint>())
        {
            cleanse.OnStatusGain(player, ref status);
            cleanse.AddAIHints(0, player, default, hints);
        }
        check(hints.ShouldCleanseAt(0, out var deadline) && deadline == status.ExpireAt, "真实模块处理新增5185死宣");
    }

    private sealed class AttributeProbe(BossModule module) : BossComponent(module)
    {
        public uint Flags;
        public override void OnActorModeAttributeFlags(Actor actor, uint flags) => Flags = flags;
    }
    private static void AttributeReplay(DirectoryInfo directory, Action<bool, string> check)
    {
        var world = World(); var boss = Create(world, 1, 0xBAB);
        using var module = BossModuleRegistry.CreateModuleForActor(world, boss, BossModuleInfo.Maturity.Contributed)!;
        var probe = new AttributeProbe(module); module.Components.Add(probe);
        world.Execute(new ActorState.OpModeAttributeFlags(boss.InstanceID, 0x01020304));
        check(probe.Flags == 0x01020304, "AMAF世界事件转发到真实Boss组件");
        foreach (var format in new[] { ReplayLogFormat.TextCondensed, ReplayLogFormat.BinaryUncompressed, ReplayLogFormat.BinaryCompressed })
        {
            string path;
            using (var recorder = new ReplayRecorder(world, format, true, directory, "amaf"))
            {
                path = recorder.LogPath;
                world.Execute(new ActorState.OpModeAttributeFlags(boss.InstanceID, 0xA1B2C3D4));
            }
            float progress = 0;
            var replay = ReplayParserLog.Parse(path, ref progress, default);
            check(replay.Ops.OfType<ActorState.OpModeAttributeFlags>().Any(op => op.Flags == 0xA1B2C3D4), "AMAF回放往返保留完整32位标志 " + format);
        }
    }
}

using System.Reflection;
using BossMod;
using BossMod.Autorotation;
using BossMod.Autorotation.xan;
using Sage = BossMod.Autorotation.xan.SGE;

static class DotTargetingTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly record struct Selection(Targeting Targeting, AOEStrategy AOE) : IStrategyCommon;

    public static void Run(PlanManager manager, Actor player, AIHints hints, Action<bool, string> check)
    {
        var oldClass = player.Class;
        var oldLevel = player.Level;
        var oldPosition = player.PosRot;
        var oldTarget = player.TargetID;
        var oldCombat = player.InCombat;
        var oldStatuses = player.Statuses;
        var oldPending = player.PendingStatuses;
        var oldFrame = manager.WorldState.Frame;
        var cooldowns = manager.WorldState.Client.Cooldowns.ToArray();
        try
        {
            player.Level = 100;
            player.PosRot = default;
            player.InCombat = true;
            player.Statuses = new ActorStatus[Actor.NumStatuses];
            player.PendingStatuses = [];
            manager.WorldState.Frame = new(DateTime.UnixEpoch.AddDays(3), 0, 0, 0, 0, 1);
            Array.Clear(manager.WorldState.Client.Cooldowns);
            Actor Enemy(ulong id, int index, float x) => new(id, 0, index, 0, "DoT fixture", 0, ActorType.Enemy, Class.None, 100,
                new(x, 0, 0, 0), 1, new(10000, 10000, 0, 10000, 10000), true);
            var first = Enemy(0xD07001, 20, 10);
            var second = Enemy(0xD07002, 22, 15);
            player.TargetID = first.InstanceID;

            CheckSelectors(manager, player, hints, first, second, check);
            CheckHealersAndBard(manager, player, hints, first, second, check);
            CheckSageEukrasia(manager, player, hints, first, second, check);
            CheckKageSage(manager, player, hints, first, check);
        }
        finally
        {
            player.Class = oldClass;
            player.Level = oldLevel;
            player.PosRot = oldPosition;
            player.TargetID = oldTarget;
            player.InCombat = oldCombat;
            player.Statuses = oldStatuses;
            player.PendingStatuses = oldPending;
            manager.WorldState.Frame = oldFrame;
            cooldowns.CopyTo(manager.WorldState.Client.Cooldowns, 0);
            hints.Clear();
        }
    }

    private static void AddEnemies(AIHints hints, params Actor[] actors)
    {
        hints.Clear();
        foreach (var actor in actors)
        {
            var enemy = new AIHints.Enemy(actor, 0, false);
            hints.Enemies[actor.CharacterSpawnIndex] = enemy;
            hints.PotentialTargets.Add(enemy);
        }
    }

    private static void CheckSelectors(PlanManager manager, Actor player, AIHints hints, Actor first, Actor second, Action<bool, string> check)
    {
        foreach (var type in new[] { typeof(Sage), typeof(WHM), typeof(SCH), typeof(AST), typeof(BRD), typeof(BLM), typeof(SAM) })
        {
            var module = (JobModule)Activator.CreateInstance(type, manager, player)!;
            var select = type.GetMethod("SelectDotTarget", Hidden)!.MakeGenericMethod(typeof(float));
            var automatic = new Selection(Targeting.Auto, AOEStrategy.AOE);
            Func<Actor?, float> timer = actor => actor == null ? float.MaxValue : actor == first ? 25f : 0f;
            (AIHints.Enemy? Target, float Timer) Select(Selection strategy, float range = 25)
                => ((AIHints.Enemy?, float))select.Invoke(module, [strategy, hints.FindEnemy(first), timer, 2, range])!;

            AddEnemies(hints, first, second);
            check(Select(automatic).Target?.Actor == second, type.Name + " 两怪在射程内时选择缺 DoT 的 B");
            check(Select(new(Targeting.Manual, AOEStrategy.AOE)).Target?.Actor == first, type.Name + " 手动策略保持当前目标");
            check(Select(new(Targeting.Auto, AOEStrategy.ForceST)).Target?.Actor == first, type.Name + " 强制单体保持当前目标");
            var position = second.PosRot;
            second.PosRot.X = 40;
            check(Select(automatic).Target?.Actor == first, type.Name + " 排除射程外的 B");
            second.PosRot = position;
            second.IsDead = true;
            check(Select(automatic).Target?.Actor == first, type.Name + " 排除死亡的 B");
            second.IsDead = false;
            second.IsTargetable = false;
            check(Select(automatic).Target?.Actor == first, type.Name + " 排除不可选中的 B");
            second.IsTargetable = true;
            hints.FindEnemy(second)!.ForbidDOTs = true;
            check(Select(automatic).Target?.Actor == first, type.Name + " 排除禁止 DoT 的 B");
            hints.FindEnemy(first)!.ForbidDOTs = true;
            check(Select(automatic).Target == null && Select(automatic).Timer == float.MaxValue, type.Name + " 无有效目标返回跳过计时");
            AddEnemies(hints, first, second);
            check(Select(automatic, 6).Target == null, type.Name + " 按技能实际范围筛选目标");
            var third = new Actor(0xD07003, 0, 24, 0, "third", 0, ActorType.Enemy, Class.None, 100, new(18, 0, 0, 0), 1,
                new(1000, 1000, 0, 10000, 10000), true);
            AddEnemies(hints, first, second, third);
            check(Select(automatic).Target == null && Select(automatic).Timer == float.MaxValue, type.Name + " 保留两目标 DoT 数量上限");
        }
    }

    private static StrategyValues Strategy(Type type)
    {
        var definition = (RotationModuleDefinition)type.GetMethod("Definition")!.Invoke(null, null)!;
        var strategy = new StrategyValues(definition.Configs);
        for (var i = 0; i < definition.Configs.Count; ++i)
        {
            var name = definition.Configs[i].InternalName;
            if (name == "Targeting")
                ((StrategyValueTrack)strategy.Values[i]).Option = (int)Targeting.Auto;
            if (name == "Kardia")
                ((StrategyValueTrack)strategy.Values[i]).Option = (int)Sage.KardiaStrategy.Manual;
        }
        return strategy;
    }

    private static void CheckHealersAndBard(PlanManager manager, Actor player, AIHints hints, Actor first, Actor second, Action<bool, string> check)
    {
        foreach (var (type, job, statuses, actions) in new[]
        {
            (typeof(WHM), Class.WHM, new[] { (uint)BossMod.WHM.SID.Dia }, new[] { (uint)BossMod.WHM.AID.Aero }),
            (typeof(SCH), Class.SCH, new[] { (uint)BossMod.SCH.SID.Biolysis }, new[] { (uint)BossMod.SCH.AID.Bio1 }),
            (typeof(AST), Class.AST, new[] { (uint)BossMod.AST.SID.CombustIII }, new[] { (uint)BossMod.AST.AID.Combust }),
            (typeof(BRD), Class.BRD, new[] { (uint)BossMod.BRD.SID.Stormbite, (uint)BossMod.BRD.SID.CausticBite }, new[] { (uint)BossMod.BRD.AID.Windbite, (uint)BossMod.BRD.AID.VenomousBite }),
        })
        {
            player.Class = job;
            Array.Clear(first.Statuses);
            Array.Clear(second.Statuses);
            for (var i = 0; i < statuses.Length; ++i)
                first.Statuses[i] = new(statuses[i], 0, manager.WorldState.FutureTime(25), player.InstanceID);
            AddEnemies(hints, first, second);
            var module = (JobModule)Activator.CreateInstance(type, manager, player)!;
            Actor? target = first;
            module.Execute(Strategy(type), ref target, 0, false);
            var dots = hints.ActionsToExecute.Entries.Where(e => actions.Contains(e.Action.ID)).ToArray();
            check(dots.Length > 0 && dots.All(e => e.Target == second), type.Name + " 实际循环向 B 提交 DoT");
            check(dots.All(e => e.Priority > BasexanPriority()), type.Name + " DoT 高于普通填充动作");

            if (job == Class.BRD)
                continue;
            int RefreshCount(float buffLeft, float dotLeft, bool forbid = false)
            {
                AddEnemies(hints, first);
                hints.PotentialTargets[0].ForbidDOTs = forbid;
                player.Statuses[1] = new((uint)BossMod.AST.SID.Divination, 0, manager.WorldState.FutureTime(buffLeft), player.InstanceID);
                first.Statuses[0] = new(statuses[0], 0, manager.WorldState.FutureTime(dotLeft), player.InstanceID);
                Actor? current = first;
                module.Execute(Strategy(type), ref current, 0, false);
                return hints.ActionsToExecute.Entries.Count(e => actions.Contains(e.Action.ID));
            }
            check(RefreshCount(0, 25) == 0 && RefreshCount(10, 25) == 0, type.Name + " 团辅未开启或仍有余量时不抢刷");
            check(RefreshCount(1, 25) == 1 && RefreshCount(1, 1) == 1, type.Name + " 团辅末尾刷新一次，双重到期也不重复");
            check(RefreshCount(1, 25, true) == 0, type.Name + " 团辅末尾也尊重禁用 DoT 的目标");
            player.Statuses[1] = default;
        }

        static float BasexanPriority() => ActionQueue.Priority.High + 2;
    }

    private static void CheckSageEukrasia(PlanManager manager, Actor player, AIHints hints, Actor first, Actor second, Action<bool, string> check)
    {
        player.Class = Class.SGE;
        Array.Clear(first.Statuses);
        Array.Clear(second.Statuses);
        first.Statuses[0] = new((uint)BossMod.SGE.SID.EukrasianDosisIII, 0, manager.WorldState.FutureTime(25), player.InstanceID);
        var module = new Sage(manager, player);
        var strategy = Strategy(typeof(Sage));
        void Execute()
        {
            AddEnemies(hints, first, second);
            Actor? target = first;
            module.Execute(strategy, ref target, 0, false);
        }
        Execute();
        check(hints.ActionsToExecute.Entries.Any(e => e.Action == ActionID.MakeSpell(BossMod.SGE.AID.Eukrasia) && e.Priority > ActionQueue.Priority.High + 2), "贤者为缺 DoT 的 B 优先准备均衡");
        player.Statuses[0] = new((uint)BossMod.SGE.SID.Eukrasia, 0, manager.WorldState.FutureTime(30), player.InstanceID);
        Execute();
        var dot = hints.ActionsToExecute.Entries.Single(e => e.Action == ActionID.MakeSpell(BossMod.SGE.AID.EukrasianDosis));
        check(dot.Target == second, "均衡后显式均衡注药锁定 B 的动作目标");
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == ActionID.MakeSpell(BossMod.SGE.AID.Dosis) || e.Action == ActionID.MakeSpell(BossMod.SGE.AID.Dyskrasia)), "均衡期间填充技能不消费均衡刷新 A");
        var best = hints.ActionsToExecute.FindBest(manager.WorldState, player, manager.WorldState.Client.Cooldowns, 0, hints, 0, true);
        check(best.Action == dot.Action && best.Target == second, "真实动作队列优先选中 B 的均衡注药");

        second.PendingStatuses.Add(new(new(1, 0, player.InstanceID, manager.WorldState.FutureTime(1), false), (uint)BossMod.SGE.SID.EukrasianDosisIII, 0));
        Execute();
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == dot.Action), "待确认 DoT 阻止重复均衡注药");
        second.PendingStatuses.Clear();
        second.Statuses[0] = new((uint)BossMod.SGE.SID.EukrasianDosisIII, 0, manager.WorldState.FutureTime(25), player.InstanceID);
        Execute();
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == dot.Action), "双方已有自己的 DoT 时跳过刷新");
        player.Statuses[1] = new((uint)BossMod.AST.SID.Divination, 0, manager.WorldState.FutureTime(1), player.InstanceID);
        Execute();
        check(hints.ActionsToExecute.Entries.Count(e => e.Action == dot.Action) == 1, "贤者在团辅末尾只提交一次均衡注药");
        player.Statuses[1] = default;
        second.Statuses[0] = new((uint)BossMod.SGE.SID.EukrasianDosisIII, 0, manager.WorldState.FutureTime(25), 0xD07099);
        Execute();
        check(hints.ActionsToExecute.Entries.Any(e => e.Action == dot.Action && e.Target == second), "其他玩家的 DoT 不替代自己的 DoT");
        second.IsDead = true;
        Execute();
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == dot.Action), "均衡期间目标死亡时不回退刷新 A");
        second.IsDead = false;
        second.PosRot.X = 40;
        Execute();
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == dot.Action), "均衡期间 B 出射程时不回退刷新 A");
        second.PosRot.X = 15;
        Array.Clear(player.Statuses);
        second.Statuses[0] = new((uint)BossMod.SGE.SID.EukrasianDosisIII, 0, manager.WorldState.FutureTime(25), player.InstanceID);
        Execute();
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == ActionID.MakeSpell(BossMod.SGE.AID.Eukrasia)), "双方 DoT 完整时不重复准备均衡");
        first.Statuses[0] = new((uint)BossMod.SGE.SID.EukrasianDosis, 0, manager.WorldState.FutureTime(1), player.InstanceID);
        first.PendingStatuses.Add(new(new(2, 0, player.InstanceID, manager.WorldState.FutureTime(1), false), (uint)BossMod.SGE.SID.EukrasianDosisIII, 0));
        Execute();
        check(!hints.ActionsToExecute.Entries.Any(e => e.Action == ActionID.MakeSpell(BossMod.SGE.AID.Eukrasia)), "旧等级 DoT 即将到期时优先识别升级 DoT 的待确认状态");
        first.PendingStatuses.Clear();
        first.Statuses[0] = new((uint)BossMod.SGE.SID.EukrasianDosisIII, 0, manager.WorldState.FutureTime(25), player.InstanceID);
    }

    private static void CheckKageSage(PlanManager manager, Actor player, AIHints hints, Actor target, Action<bool, string> check)
    {
        var type = typeof(BossMod.Autorotation.kage.KageSGE);
        var module = new BossMod.Autorotation.kage.KageSGE(manager, player);
        type.GetField("Eukrasia", Hidden)!.SetValue(module, true);
        var gcds = type.GetMethod("GCDs", Hidden)!;
        foreach (var option in new[]
        {
            BossMod.Autorotation.kage.KageSGE.DotStrategy.TargetOnly,
            BossMod.Autorotation.kage.KageSGE.DotStrategy.Delay,
        })
        {
            AddEnemies(hints, target);
            var strategy = new BossMod.Autorotation.kage.KageSGE.Strategy
            {
                Dot = new(option, new StrategyValueTrack(), ActionQueue.Priority.Medium)
            };
            gcds.Invoke(module, [strategy, hints.FindEnemy(target), 0]);
            check(hints.ActionsToExecute.Entries.Count == 0, "Kage 贤者跳过不需刷新或已禁用的 DoT，策略 " + option);
        }
    }
}

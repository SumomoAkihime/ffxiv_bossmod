using System.Reflection;
using System.Text.Json;
using BossMod;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;

static class AutoDutyRangeTests
{
    public static void Run(Program.Selection manager, AIHints hints, Actor boss, Dictionary<string, Delegate> endpoints, Action<bool, string> check)
    {
        const string active = "AutoDuty";
        const string passive = "AutoDuty Passive";
        var target = typeof(StayCloseToTarget).FullName!;
        var party = typeof(StayCloseToPartyRole).FullName!;
        var movement = typeof(NormalMovement).FullName!;
        var world = manager.WorldState;
        var player = manager.Player!;
        var tank = world.Party[1]!;
        var saved = (player.Class, boss.HitboxRadius, world.Frame);
        bool Call(string method, params object[] args) => (bool)endpoints["BossMod.Presets." + method].DynamicInvoke(args)!;
        bool Range(string name, string value) => Call("AddTransientStrategy", name, target, "range", value);
        Preset Find(string name) => manager.Database.FindPresetByName(name)!;
        Preset.ModuleSettings Module(string name, string type) => Find(name).Modules.Single(m => m.Type.FullName == type);
        int Overrides(string name, string type) => Module(name, type).TransientSettings.Count;
        string Json(string name, bool edge = false) => JsonSerializer.Serialize(new
        {
            Name = name,
            Modules = new Dictionary<string, object[]>
            {
                [target] = edge ? [new { Track = "range", Option = "OnHitbox" }] : [],
                [party] = [new { Track = "range", Option = "20" }],
                [movement] = [new { Track = "Destination", Option = "Explicit", Target = "PointAbsolute", Offset1 = 10 }],
            }
        });
        void Tick()
        {
            hints.Clear();
            hints.ForcedTarget = boss;
            manager.Tick();
        }
        float Score(float x) => hints.GoalZones.Sum(g => g(boss.Position + new WDir(x, 0)));

        manager.Clear();
        try
        {
            player.Class = Class.WHM;
            boss.HitboxRadius = 3;
            check(!Range("unknown", "10") && !Range(active, "OnHitbox"), "未知预设不接受任意策略或预写贴圈");
            check(Range(active, "2.6") && Range(active, "10") && Range(passive, "12"), "模拟 AutoDuty 先为两份预设下发距离");
            check(Call("Create", Json(active), true) && Call("SetActive", active), "同帧创建并独占激活距离预设");
            Tick();
            check(Overrides(active, target) == 1 && Score(13) == 0.5f && Score(13.1f) == 0, "首次启用使用最后一次距离和敌人判定半径");
            ++world.Frame.Index;
            check(Call("Create", Json(passive), true) && Overrides(passive, target) == 0, "未创建预设的预写不能跨帧污染后续创建");
            check(Call("ClearTransientStrategy", active, target, "range"), "清除首次距离");
            Tick();
            check(hints.GoalZones.Count == 0, "未设置距离时不奖励贴圈");
            check(Range(active, "1") && Range(active, "1.0"), "接受 AutoDuty 最小值及等价小数");
            Tick();
            check(Score(0) == 0.5f && Score(4) == 0.5f && Score(4.1f) == 0, "1 米是圆形范围，不是贴圈");
            check(Range(active, "OnHitbox"), "显式贴圈可以下发");
            Tick();
            check(Score(0) == 0 && Score(3) == 0.5f && Score(4.1f) == 0, "显式贴圈保留环形评分");
            check(Range(active, "30.0") && Range(active, "2.6"), "允许距离上限与职业默认值");
            foreach (var invalid in new[] { "0", "0.9", "30.1", "2.65", "2,6", "NaN", "Infinity", "" })
                check(!Range(active, invalid), "拒绝无效距离 " + invalid);
            Tick();
            check(Overrides(active, target) == 1 && Score(5.5f) == 0.5f && Score(5.7f) == 0, "无效写入保留最后一次合法值且覆盖不堆积");
            check(Call("AddTransientStrategy", active, party, "Role", "Tank"), "普通路径指定坦克");
            Tick();
            check(hints.GoalZones.Count == 2 && hints.GoalZones.Sum(g => g(tank.Position)) == 1, "对敌和队友各自评分，队友距离取预设的 20 米");
            check(Call("AddTransientStrategy", active, party, "range", "None"), "队友距离可单独关闭");
            Tick();
            check(hints.GoalZones.Count == 1 && Score(3) == 0.5f, "只有职能没有距离时不给队友贴圈加分");
            check(Call("ClearTransientStrategy", active, party, "range"), "清除队友距离覆盖");
            check(Call("AddTransientStrategy", active, party, "Role", "None") && hints.ForcedMovement is { X: > 0 },
                "首领节点停用跟坦克，不撤回独立的显式坐标移动");
            Tick();
            check(hints.GoalZones.Count == 1, "停用队友跟随后保留敌人距离");
            check(Range(passive, "20") && Call("SetActiveList", new List<string> { passive, active, active })
                && manager.Presets.Count == 2 && Overrides(active, target) == 1 && Overrides(passive, target) == 1,
                "预设启用前写入有效，列表重排与去重保留仍在使用的距离");
            var snapshot = Find(active).MakeClone(includeTransient: false);
            check(snapshot.Modules.All(m => m.TransientSettings.Count == 0), "回放快照不能继承实战瞬态");
            check(Overrides(active, target) == 1, "共享数据库的回放结束不清除实战策略");
            check(Call("AddTransientStrategy", active, movement, "Destination", "None") && Call("SetActive", passive)
                && Overrides(active, target) == 0 && Overrides(active, party) == 0 && Overrides(active, movement) == 1,
                "独占切换只清理退出预设的距离和职能");
            check(Call("SetActive", passive) && Overrides(passive, target) == 1, "重复选择同一预设不清空距离");
            check(Call("Deactivate", passive) && Overrides(passive, target) == 0, "停用后清除临时距离");
            check(Call("SetActive", active) && Call("AddTransientStrategy", active, party, "Role", "Tank")
                && Call("ClearTransientModuleStrategies", active, party) && Overrides(active, party) == 0, "按模块清理职能");
            Tick();
            check(hints.GoalZones.Count == 0 && hints.ForcedMovement == null, "重新启用无旧贴圈且保留其他模块的停止策略");
            check(Call("AddTransientStrategy", active, movement, "Destination", "Pathfind") && Range(active, "2.6"), "准备异步距离切换");
            hints.Clear();
            hints.PathfindMapCenter = default;
            hints.PathfindMapBounds = new ArenaBoundsSquare(15);
            hints.ForcedTarget = boss;
            manager.Tick();
            var owner = manager.Driver!;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var task = (Task)owner.GetType().GetField("_pathfind", flags)!.GetValue(owner)!;
            int Generation() => (int)owner.GetType().GetField("_pathfindGeneration", flags)!.GetValue(owner)!;
            var generation = Generation();
            check(Range(active, "2.6") && Generation() == generation && manager.Driver == owner, "重复下发距离不重置寻路");
            check(Range(active, "10") && Generation() != generation && manager.Driver == null, "改变距离后旧路径失效");
            task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            check(!(bool)owner.GetType().GetMethod("TakePathfindResult", flags)!.Invoke(owner, [null])!, "旧任务完结后不可接管新目标");
            check(Range(active, "20") && Call("SetForceDisabled") && Overrides(active, target) == 0, "总停止结束当前距离覆盖");
            check(Call("Create", Json(active, true), true) && Call("SetActive", active) && Range(active, "10")
                && Call("ClearTransientPresetStrategies", active), "重新导入显式贴圈后可清除整份临时策略");
            Tick();
            check(Score(0) == 0 && Score(3) == 0.5f, "整份清理恢复序列化的 OnHitbox");
            check(Range(active, "10") && Call("ClearActive") && Overrides(active, target) == 0, "清空活动列表结束距离覆盖");
            check(Call("Create", Json(active, true).Replace("OnHitbox", "1.0"), true) && Call("SetActive", active),
                "创建带等价小数的距离预设");
            Tick();
            check(Score(0) == 0.5f && Score(4.1f) == 0, "预设导入和 IPC 对 1.0 使用相同语义");
            check(Range(active, "10"), "界面切换前设置距离");
            manager.Deactivate(Find(active));
            check(Overrides(active, target) == 0, "通过界面关闭预设同样结束距离覆盖");
        }
        finally
        {
            manager.Clear();
            hints.Clear();
            (player.Class, boss.HitboxRadius, world.Frame) = saved;
            Call("Delete", active);
            Call("Delete", passive);
        }
    }
}

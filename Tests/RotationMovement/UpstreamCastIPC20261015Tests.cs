using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using BossMod;
using BossMod.AI;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;

static class UpstreamCastIPC20261015Tests
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type Internal(string name) => typeof(AIHints).Assembly.GetType(name, true)!;

    public static void Run(PlanManager manager, Actor player, object ai, Action<bool, string> check)
    {
        Program.Suite(nameof(TestConfiguration), () => TestConfiguration(check));
        Program.Suite(nameof(TestConcurrentConfiguration), () => TestConcurrentConfiguration(check));
        Program.Suite(nameof(TestMovement), () => TestMovement(manager, player, check));
        Program.Suite(nameof(TestCastBlocking), () => TestCastBlocking(manager, check));
        Program.Suite(nameof(TestIPC), () => TestIPC(manager, ai, check));
        Program.Suite(nameof(TestCastHistory), () => TestCastHistory(check));
    }

    static void TestConfiguration(Action<bool, string> check)
    {
        var root = new ConfigRoot(); root.Initialize();
        var node = root.Get<ActionTweaksConfig>();
        string[] Args(string value) => [nameof(ActionTweaksConfig), nameof(ActionTweaksConfig.AnimationLockDelayMax), value];
        var file = new FileInfo(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "config.json"));
        file.Directory!.Create();
        root.LoadFromFile(file);
        int Saved()
        {
            root.Flush();
            var copy = new ConfigRoot();
            copy.Initialize();
            copy.LoadFromFile(file);
            return copy.Get<ActionTweaksConfig>().AnimationLockDelayMax;
        }
        var changed = 0;
        using var subscription = root.Modified.Subscribe(() => ++changed);
        check(root.ConsoleCommand(Args("25")).Count == 0 && Saved() == 25, "永久配置写入后可重新读取");
        changed = 0;
        check(root.SetTransient(Args("30")).Count == 0 && node.AnimationLockDelayMax == 30, "临时配置立即生效");
        check(root.SetTransient(Args("40")).Count == 0 && node.AnimationLockDelayMax == 40, "重复覆盖更新当前值");
        check(Saved() == 25, "保存期间不持久化临时值");
        check(root.ClearTransient() == 1 && node.AnimationLockDelayMax == 25 && root.ClearTransient() == 0, "清理恢复第一次覆盖前的用户值");
        check(changed >= 3, "覆盖与恢复触发变更通知");
        root.SetTransient(Args("30"));
        check(root.SetTransient(Args("invalid")).Count > 0 && node.AnimationLockDelayMax == 30, "无效数值不破坏已有覆盖");
        check(root.SetTransient([nameof(ActionTweaksConfig)]).Count > 0 && root.SetTransient(["missing", "field", "0"]).Count > 0, "拒绝缺参和未知字段");
        check(root.ClearTransient() == 1 && node.AnimationLockDelayMax == 25, "错误输入后仍恢复用户原值");
        root.SetTransient(Args("30"));
        node.AnimationLockDelayMax = 35;
        node.Modified.Fire();
        check(Saved() == 35 && root.ClearTransient() == 0 && node.AnimationLockDelayMax == 35, "用户修改优先于旧临时覆盖");
        check(root.ConsoleCommand(Args("45"), false).Count == 0 && node.AnimationLockDelayMax == 45 && Saved() == 35, "save=false 只调整运行时值");
        check(root.ClearTransient() == 1 && node.AnimationLockDelayMax == 35, "清理非持久化配置");
        var keep = node.PreventMovingWhileCasting;
        root.SetTransient([nameof(ActionTweaksConfig), nameof(ActionTweaksConfig.PreventMovingWhileCasting), (!keep).ToString()]);
        root.SetTransient(Args("40"));
        check(node.PreventMovingWhileCasting != keep && root.ClearTransient() == 2 && node.PreventMovingWhileCasting == keep, "多字段独立恢复");
    }

    // Only the three public cast-timer fields are backed by native-shaped memory; no game hooks or functions are invoked.
    sealed unsafe class LiveCast : IDisposable
    {
        public readonly ActionManagerEx Amex = (ActionManagerEx)RuntimeHelpers.GetUninitializedObject(typeof(ActionManagerEx));
        readonly Type nativeType;
        readonly IntPtr memory;
        public LiveCast()
        {
            var pointer = typeof(ActionManagerEx).GetField("_inst", All)!;
            nativeType = pointer.FieldType.GetElementType()!;
            memory = Marshal.AllocHGlobal(Marshal.SizeOf(nativeType));
            new Span<byte>((void*)memory, Marshal.SizeOf(nativeType)).Clear();
            pointer.SetValue(Amex, Pointer.Box((void*)memory, pointer.FieldType));
            Set(0, false);
        }
        public void Set(float remaining, bool interrupts)
        {
            Marshal.WriteInt32(memory, Marshal.OffsetOf(nativeType, "CastSpellId").ToInt32(), remaining > 0 ? 119 : 0);
            Marshal.WriteInt32(memory, Marshal.OffsetOf(nativeType, "CastTimeTotal").ToInt32(), BitConverter.SingleToInt32Bits(remaining));
            Marshal.WriteInt32(memory, Marshal.OffsetOf(nativeType, "CastTimeElapsed").ToInt32(), 0);
            Amex.MoveMightInterruptCast = interrupts;
        }
        public void Dispose() => Marshal.FreeHGlobal(memory);
    }

    static void TestConcurrentConfiguration(Action<bool, string> check)
    {
        var root = new ConfigRoot(); root.Initialize();
        var node = root.Get<ActionTweaksConfig>();
        string[] Args(string value) => [nameof(ActionTweaksConfig), nameof(ActionTweaksConfig.AnimationLockDelayMax), value];
        root.SetTransient(Args("30"));
        var gate = (System.Threading.Lock)typeof(ConfigRoot).GetField("_lock", All)!.GetValue(root)!;
        using var started = new ManualResetEventSlim();
        Task<int> clear;
        lock (gate)
        {
            clear = Task.Run(() => { started.Set(); return root.ClearTransient(); });
            check(started.Wait(TimeSpan.FromSeconds(5)) && !clear.IsCompleted, "清理操作等待配置门闩");
            root.ConsoleCommand(Args("35"));
        }
        check(clear.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult() == 0 && node.AnimationLockDelayMax == 35,
            "并发清理保留已确认的永久值");
        root.SetTransient(Args("40"));
        root.ConsoleCommand(Args("40"));
        check(root.ClearTransient() == 0 && node.AnimationLockDelayMax == 40, "显式确认临时同值也转为永久值");
        var tasks = Enumerable.Range(0, 16).Select(i => Task.Run(() => root.SetTransient(Args(i % 2 == 0 ? "30" : "45")))).ToArray();
        Task.WaitAll(tasks);
        check(tasks.All(t => t.Result.Count == 0) && root.ClearTransient() == 1 && node.AnimationLockDelayMax == 40, "并发覆盖只保留一份原值");
    }

    static void TestMovement(PlanManager manager, Actor player, Action<bool, string> check)
    {
        using var live = new LiveCast();
        var previous = ActionManagerEx.Instance;
        var previousCast = player.CastInfo;
        var previousPosition = player.PosRot;
        var previousFrame = manager.WorldState.Frame;
        var aiConfig = Service.Config._nodes[Internal("BossMod.AI.AIConfig")];
        var forbidField = aiConfig.GetType().GetField("ForbidMovement")!;
        var previousForbid = forbidField.GetValue(aiConfig);
        var hints = manager.Hints;
        var now = DateTime.UnixEpoch.AddDays(1);
        var mover = (MovementOverride)RuntimeHelpers.GetUninitializedObject(typeof(MovementOverride));
        var controller = Activator.CreateInstance(Internal("BossMod.AI.AIController"), manager.WorldState, live.Amex, mover)!;
        void Set(string field, object? value) => controller.GetType().GetField(field, All)!.SetValue(controller, value);
        void Tick(double seconds, NormalMovement.CastStrategy? policy = null)
        {
            hints.Clear();
            controller.GetType().GetMethod("Update")!.Invoke(controller, [player, hints, now.AddSeconds(seconds), policy, float.MaxValue]);
        }
        try
        {
            ActionManagerEx.Instance = live.Amex; player.CastInfo = null; player.PosRot = default;
            forbidField.SetValue(aiConfig, false);
            Set("NaviTargetPos", (WPos?)new WPos(10, 0));
            Set("NaviLeewaySeconds", 0f);
            live.Set(2, true); Tick(0, NormalMovement.CastStrategy.Greedy);
            check(hints.ForcedMovement == null && !hints.HoldCasts, "世界快照尚无施法时仍保护客户端新读条");
            Tick(.1, NormalMovement.CastStrategy.Leeway);
            check(hints.ForcedMovement is { X: > 0 } && hints.HoldCasts && hints.MaxCastTime == 0, "紧急移动触发停步保护");
            live.Set(0, false); Tick(.3);
            check(hints.ForcedMovement is { X: > 0 } && hints.HoldCasts, "打断后继续移动时延长停步保护");
            player.PosRot = new(10, 0, 0, 0); Tick(.5);
            check(hints.ForcedMovement == null && hints.HoldCasts && hints.MaxCastTime == 0, "到达目标后继续保护停步窗口");
            Tick(.81);
            check(!hints.HoldCasts, "连续停步超过 0.5 秒解除保护");
            player.PosRot = default; live.Set(.4f, false); Tick(1.1);
            check(hints.ForcedMovement is { X: > 0 } && !hints.HoldCasts, "滑步窗口不触发停步保护");

            live.Set(2, true); Set("NaviTargetPos", (WPos?)new WPos(10, 0)); Set("NaviLeewaySeconds", 3f); Tick(2);
            check(hints.ForcedMovement == null, "基础 AI 以客户端实时读条和导航余量决定停步");
            Set("NaviLeewaySeconds", 1f); Tick(2.1);
            check(hints.ForcedMovement is { X: > 0 } && hints.HoldCasts, "基础 AI 急迫移动抢占并发出停步保护");
            live.Set(0, true); controller.GetType().GetMethod("Clear")!.Invoke(controller, null);
            Set("NaviTargetPos", (WPos?)new WPos(10, 0)); Set("NaviLeewaySeconds", 1f); Tick(3);
            check(hints.ForcedMovement == null && !hints.HoldCasts, "即将施法时普通移动等待且 Clear 取消旧保护");
            Set("AllowInterruptingCastByMovement", true); Tick(3.05);
            check(hints.ForcedMovement is { X: > 0 }, "显式移动覆盖保留强制朝向机制抢占能力");
            Set("AllowInterruptingCastByMovement", false);
            Set("NaviLeewaySeconds", 0f); Tick(3.1);
            check(hints.ForcedMovement is { X: > 0 } && hints.HoldCasts, "即将施法时零余量允许紧急移动");
            hints.Clear(); hints.ForceCancelCastMechanic = true; Set("NaviTargetPos", null);
            controller.GetType().GetMethod("Update")!.Invoke(controller, [player, hints, now.AddSeconds(4), null, float.MaxValue]);
            check(hints.ForceCancelCastMechanic, "基础 AI 不擦除机制及其他模块的取消施法请求");
            live.Set(2, true); mover.UserMove = new(1, 0); Set("NaviTargetPos", (WPos?)new WPos(10, 0)); Tick(5);
            check(hints.ForcedMovement == null, "人工输入时基础 AI 不注入第二份移动");
        }
        finally
        {
            ActionManagerEx.Instance = previous; player.CastInfo = previousCast; player.PosRot = previousPosition;
            manager.WorldState.Frame = previousFrame; forbidField.SetValue(aiConfig, previousForbid); hints.Clear();
        }
    }

    static void TestCastBlocking(PlanManager manager, Action<bool, string> check)
    {
        using var live = new LiveCast();
        var config = ActionManagerEx.Config;
        var previous = config.PreventMovingWhileCasting;
        var hints = manager.Hints;
        typeof(ActionManagerEx).GetField("_ws", All)!.SetValue(live.Amex, manager.WorldState);
        typeof(ActionManagerEx).GetField("_hints", All)!.SetValue(live.Amex, hints);
        bool AutoBlocked() => (bool)typeof(ActionManagerEx).GetMethod("ShouldBlockAutoMovementForCast", All)!.Invoke(live.Amex, null)!;
        bool Wait(bool input, bool auto, bool moving, bool manual) =>
            (bool)typeof(ActionManagerEx).GetMethod("WaitForMovementStop", All)!.Invoke(null, [input, auto, moving, manual])!;
        bool Refused(bool manual, ActionID action, ulong target) =>
            (bool)typeof(ActionManagerEx).GetMethod("IsRefusedAutoCast", All)!.Invoke(live.Amex, [manual, action, target])!;
        void Record(ActionID action, ulong target, bool manual, uint status) =>
            typeof(ActionManagerEx).GetMethod("RememberAutoCastStatus", All)!.Invoke(live.Amex, [action, target, manual, status]);
        var rsr = (RotationSolverRebornModule)RuntimeHelpers.GetUninitializedObject(typeof(RotationSolverRebornModule));
        var subscriber = typeof(RotationSolverRebornModule).GetField("_autorotationActive", All)!;
        bool hasFunction = false, active = false, throws = false;
        subscriber.SetValue(rsr, OfflineProxy.Create(subscriber.FieldType, (method, _) =>
        {
            if (method.Name == "get_HasFunction") return hasFunction;
            if (method.Name == "InvokeFunc") return throws ? throw new InvalidOperationException("IPC unavailable") : active;
            throw new NotSupportedException(method.Name);
        }));
        typeof(ActionManagerEx).GetField("_rsr", All)!.SetValue(live.Amex, rsr);
        typeof(RotationSolverRebornModule).GetField("_isInstalled", All)!.SetValue(rsr, true);
        typeof(RotationSolverRebornModule).GetField("_nextInstalledCheckMs", All)!.SetValue(rsr, long.MaxValue);
        bool Blocked()
        {
            // Each assertion simulates the next RSR polling interval without sleeping.
            typeof(RotationSolverRebornModule).GetField("_nextAutorotationCheckMs", All)!.SetValue(rsr, 0L);
            return AutoBlocked() && live.Amex.PreventMovingWhileCasting;
        }
        try
        {
            config.PreventMovingWhileCasting = true; live.Set(2, true); hints.Clear();
            check(Blocked() && AutoBlocked(), "普通读条同时保护输入与自动移动");
            config.PreventMovingWhileCasting = false;
            check(!Blocked() && AutoBlocked(), "#842 关闭手动滑步保护后自动移动仍会停步");
            check(Wait(false, true, true, false) && !Wait(false, true, false, false), "#842 仅在自动移动尚未停稳时推迟施法");
            check(!Wait(false, true, true, true) && Wait(true, false, true, true), "#842 保留玩家输入但仍服从机制静止要求");
            var spell = ActionID.MakeSpell(BossMod.WHM.AID.Aero);
            Record(spell, 7, false, 1);
            check(Refused(false, spell, 7) && !Refused(false, spell, 8) && !Refused(true, spell, 7)
                && !Refused(false, ActionID.MakeSpell(BossMod.SCH.AID.Bio1), 7), "#842 拒绝记录仅对同一自动技能和目标生效");
            Record(spell, 7, false, 0);
            check(!Refused(false, spell, 7), "#842 可用后清掉拒绝记录");
            Record(spell, 7, true, 1);
            check(!Refused(false, spell, 7), "#842 手动队列的拒绝不会污染下一次自动施法");
            config.PreventMovingWhileCasting = true;
            hints.ForcedMovement = new(1, 0, 0);
            check(Blocked(), "未明确抢占的移动不会绕过读条保护");
            hints.HoldCasts = true;
            check(!Blocked() && !AutoBlocked(), "急迫躲避的移动和停步保护联合信号绕过自动移动阻塞");
            hints.ForcedMovement = null;
            check(Blocked(), "已停步时仍保护真实读条");

            check(Blocked(), "RSR 无接口时保留本地施法移动保护");
            hasFunction = true; active = true;
            check(!Blocked() && AutoBlocked(), "RSR 循环激活时由其负责滑步输入保护");
            active = false; check(Blocked(), "RSR 循环关闭时恢复本地保护");
            active = true; throws = true;
            check(Blocked(), "RSR IPC 异常不会绕过本地施法保护");
        }
        finally { config.PreventMovingWhileCasting = previous; hints.Clear(); }
    }

    static void TestIPC(PlanManager manager, object ai, Action<bool, string> check)
    {
        var endpoints = new Dictionary<string, Delegate>();
        var registrations = new Dictionary<string, Type>();
        var serviceProperty = typeof(Service).GetProperty("PluginInterface")!;
        var originalService = serviceProperty.GetValue(null);
        var config = Service.Config.Get<ActionTweaksConfig>();
        var originalValue = config.AnimationLockDelayMax;
        var originalHasSubscribers = Service.Config.Modified.HaveSubscribers();
        var movement = (MovementOverride)RuntimeHelpers.GetUninitializedObject(typeof(MovementOverride));
        IDisposable? provider = null;
        serviceProperty.SetValue(null, OfflineProxy.Create(serviceProperty.PropertyType, (method, args) =>
        {
            if (method.Name != "GetIpcProvider") throw new NotSupportedException(method.Name);
            var name = (string)args![0]!; registrations[name] = method.ReturnType;
            return OfflineProxy.Create(method.ReturnType, (m, a) =>
            {
                if (m.Name is "RegisterFunc" or "RegisterAction") endpoints[name] = (Delegate)a![0]!;
                else if (m.Name is "UnregisterFunc" or "UnregisterAction") endpoints.Remove(name);
                else if (m.Name != "SendMessage") throw new NotSupportedException(m.Name);
                return null;
            });
        }));
        try
        {
            var obstacles = RuntimeHelpers.GetUninitializedObject(Internal("BossMod.Pathfinding.ObstacleMapManager"));
            provider = (IDisposable)Activator.CreateInstance(Internal("BossMod.IPCProvider"), manager.Bossmods, manager.Hints, manager, movement, ai, obstacles)!;
            object? Invoke(string name, params object?[] args) => endpoints["BossMod." + name].DynamicInvoke(args);
            check(registrations["BossMod.Configuration"].GenericTypeArguments[0] == typeof(IReadOnlyList<string>)
                && registrations["BossMod.Configuration.SetTransient"].GenericTypeArguments[0] == typeof(IReadOnlyList<string>), "新旧配置 IPC 都接受只读列表调用方");
            check(Invoke("Configuration.SetTransient", (object)new[] { nameof(ActionTweaksConfig), nameof(ActionTweaksConfig.AnimationLockDelayMax), "40" }) is List<string> { Count: 0 }
                && config.AnimationLockDelayMax == 40, "新临时配置 IPC 可由数组调用");
            check((int)Invoke("Configuration.ClearTransient")! == 1 && config.AnimationLockDelayMax == originalValue, "IPC 清理返回恢复字段数");
            manager.Hints.Clear(); manager.Hints.HoldCasts = true;
            check((bool)Invoke("Movement.IsMoving")!, "外部循环在停步保护期仍得到移动中信号");
            manager.Hints.Clear(); check(!(bool)Invoke("Movement.IsMoving")!, "提示清理后移动状态不残留");
            movement.UserMove = new(1, 0); check((bool)Invoke("Movement.IsMoveRequested")!, "人工移动 IPC 使用真实输入状态");
            Invoke("Configuration.SetTransient", new List<string> { nameof(ActionTweaksConfig), nameof(ActionTweaksConfig.AnimationLockDelayMax), "40" });
            var setter = endpoints["BossMod.Configuration.SetTransient"];
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            var blocked = new BlockingArguments([nameof(ActionTweaksConfig), nameof(ActionTweaksConfig.AnimationLockDelayMax), "41"], entered, release);
            var late = Task.Run(() => setter.DynamicInvoke(new object?[] { blocked }));
            try
            {
                check(entered.Wait(TimeSpan.FromSeconds(5)), "IPC 卸载：调用已进入闭包但仍在物化外部参数");
                provider.Dispose();
            }
            finally { release.Set(); }
            var lateResult = (List<string>)late.GetAwaiter().GetResult()!;
            check(lateResult.Count > 0 && Service.Config.ClearTransient() == 0 && config.AnimationLockDelayMax == originalValue,
                "IPC 卸载：已经进入的延迟调用不能重新写入临时配置");
            check(config.AnimationLockDelayMax == originalValue && endpoints.Count == 0, "IPC 提供器卸载清理接口并恢复临时配置");
            provider.Dispose(); check(config.AnimationLockDelayMax == originalValue, "重复卸载幂等");
            check(Service.Config.Modified.HaveSubscribers() == originalHasSubscribers, "卸载不留下新的配置监听器");
        }
        finally
        {
            provider?.Dispose(); config.AnimationLockDelayMax = originalValue;
            serviceProperty.SetValue(null, originalService); manager.Hints.Clear();
        }
    }

    sealed class BlockingArguments(string[] values, ManualResetEventSlim entered, ManualResetEventSlim release) : IReadOnlyList<string>
    {
        public int Count => values.Length;
        public string this[int index] => values[index];
        public IEnumerator<string> GetEnumerator()
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("IPC arguments timeout");
            return ((IEnumerable<string>)values).GetEnumerator();
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    static void TestCastHistory(Action<bool, string> check)
    {
        var tracker = new CastTracker(); var action = new ActionID(ActionType.Spell, 119);
        tracker.OnCastStart(action, 1, default, 2); tracker.OnEffect(2);
        check(tracker.History[0].Outcome == CastTracker.Outcome.Casting, "无关动作效果不结束当前施法记录");
        tracker.OnEffect(1);
        check(tracker.History[0].Outcome == CastTracker.Outcome.Completed, "匹配动作序列按真实效果包结算");
        tracker.OnCastStart(action, 2, default, 2); tracker.Update(new(.1f, 0), 0, true, false);
        check(tracker.History[^1] is { Outcome: CastTracker.Outcome.Interrupted, AutoMoveFrames: 1, RemainingAtEnd: 2 }, "打断帧的自动移动计入施法中断原因");
        tracker.OnCastStart(action, 3, default, .1f); tracker.Update(default, 0, false, false);
        check(tracker.History[^1].Outcome == CastTracker.Outcome.NoEffect, "自然读条结束不误记移动打断");
        tracker.Clear(); check(tracker.History.Count == 0, "清理施法历史");
        for (uint i = 0; i < 25; ++i) { tracker.OnCastStart(action, i, default, 1); tracker.OnEffect(i); }
        check(tracker.History.Count == CastTracker.MaxEntries && tracker.History[0].Sequence == 5, "施法历史按固定上限丢弃最旧记录");
    }
}

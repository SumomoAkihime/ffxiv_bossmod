using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using BossMod;
using BossMod.AI;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;
using BossMod.Pathfinding;
using Dalamud.Bindings.ImGui;

partial class Program
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int checks, failures;
    static void Check(bool value, string message)
    {
        ++checks;
        if (!value)
            throw new Exception(message);
    }
    static Type Internal(string name) => typeof(AIHints).Assembly.GetType(name, true)!;
    static object? Call(object obj, string name, params object?[] args) => obj.GetType().GetMethod(name, All)!.Invoke(obj, args);
    static void Set(object obj, string name, object? value) => obj.GetType().GetField(name, All)!.SetValue(obj, value);
    static T Get<T>(object obj, string name) => (T)obj.GetType().GetField(name, All)!.GetValue(obj)!;
    internal static void Suite(string name, Action run)
    {
        var before = checks;
        var previousFailures = failures;
        try
        {
            run();
            if (previousFailures == failures)
                Console.WriteLine($"PASS {name} ({checks - before})");
        }
        catch (Exception ex)
        {
            ++failures;
            Console.Error.WriteLine($"FAIL {name}\n{ex.GetBaseException()}");
        }
    }

    public static BossModule? CreateModuleForActor(WorldState ws, Actor boss, BossModuleInfo.Maturity minimum)
        => BossModuleRegistry.FindByOID(boss.OID)?.Maturity >= minimum ? BossModuleRegistry.CreateModuleForActor(ws, boss) : null;

    static partial void RunAdditional(PlanManager manager, Actor player, Actor boss, AIHints hints, BossModule module);
    static partial void RunMovement(Selection selection, PlanManager plan, AIHints hints, Actor player, Actor boss, object ai);
    private static string? autoDutyDirectory;
    private static readonly Dictionary<string, Type> Registrations = [];

    static int Main(string[] args)
    {
        if (args.Length is not (2 or 4) || args[0] != "--sqpack" || args.Length == 4 && args[2] != "--autoduty")
            return 2;
        autoDutyDirectory = args.Length == 4 ? args[3] : null;
        var dev = Environment.GetEnvironmentVariable("DALAMUD_HOME") ?? throw new InvalidOperationException("DALAMUD_HOME");
        AssemblyLoadContext.Default.Resolving += (_, name) => File.Exists(Path.Combine(dev, name.Name + ".dll"))
            ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dev, name.Name + ".dll")) : null;
        Run(args[1]);
        Console.WriteLine($"Checks {checks}, failed suites {failures}");
        return failures == 0 ? 0 : 1;
    }

    private static readonly Dictionary<string, Delegate> Endpoints = [];
    static void InstallServices()
    {
        // Replace only the Dalamud boundary. Real plugin delegates and all movement logic run locally.
        foreach (var property in new[] { "CommandManager", "Condition", "PluginInterface", "SigScanner" })
        {
            var service = typeof(Service).GetProperty(property)!;
            service.SetValue(null, OfflineProxy.Create(service.PropertyType, (method, args) =>
            {
                if (method.Name == "GetStaticAddressFromSig") return IntPtr.Zero;
                if (method.Name is "add_ConditionChange" or "remove_ConditionChange") return null;
                if (method.Name == "get_Item") return false;
                if (method.Name is "AddHandler" or "RemoveHandler") return true;
                if (method.Name == "GetIpcSubscriber")
                    return OfflineProxy.Create(method.ReturnType, (m, _) => throw new NotSupportedException(m.Name));
                if (method.Name != "GetIpcProvider") throw new NotSupportedException(method.Name);
                var name = (string)args![0]!;
                Registrations[name] = method.ReturnType;
                return OfflineProxy.Create(method.ReturnType, (m, a) =>
                {
                    if (m.Name is "RegisterFunc" or "RegisterAction") Endpoints.Add(name, (Delegate)a![0]!);
                    else if (m.Name is "UnregisterFunc" or "UnregisterAction") Endpoints.Remove(name);
                    else if (m.Name != "SendMessage") throw new NotSupportedException(m.Name);
                    return null;
                });
            }));
        }
    }

    static void Run(string sqpack)
    {
        using var data = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { DefaultExcelLanguage = Lumina.Data.Language.ChineseSimplified });
        Service.LuminaGameData = data;
        Service.Config.Initialize();
        Service.WindowSystem = new("offline");
        InstallServices();
        var imgui = ImGui.CreateContext();
        try
        {
            var world = new WorldState(10000000, "offline") { Frame = new(DateTime.UnixEpoch.AddDays(2), 0, 0, 0, 0, 1) };
            Actor Create(ulong id, int index, uint oid, ActorType type, WPos p)
            {
                world.Execute(new ActorState.OpCreate(id, oid, index, 0, "fixture", 0, type, type == ActorType.Player ? Class.PLD : Class.None, 100, new(p.X, 0, p.Z, 0), .5f, new(1000, 1000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0, 0));
                return world.Actors.Find(id)!;
            }
            var player = Create(1, 0, 0, ActorType.Player, default);
            world.Execute(new PartyState.OpModify(0, new(1, 1, false)));
            var master = Create(2, 2, 0, ActorType.Player, new(12, 0));
            world.Execute(new PartyState.OpModify(1, new(2, 2, false)));
            var boss = Create(20, 4, 0xffff2101, ActorType.Enemy, default);
            using var bossmods = new BossModuleManager(world);
            var hints = new AIHints();
            var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "../../../../../temp/v2-validation", Guid.NewGuid().ToString("N"))).FullName;
            using var manager = new PlanManager(new PlanDatabase(Path.Combine(temp, "plans")), bossmods, hints);
            var db = new PresetDatabase(Path.Combine(temp, "presets"), new(Path.Combine(AppContext.BaseDirectory, "DefaultRotationPresets.json")));
            Suite("Manor Steward", () => Check(BossModuleRegistry.FindByOID(0x112) is { GroupID: 6, NameID: 427 }, "庄园总管注册使用正确的 BNpcName"));
            Suite("Built-in presets", () =>
            {
                Check(db.DefaultPresets.Count == 3, "预设反序列化丢失");
                Check(db.FindPresetByName("VBM Default")!.Modules.Count == 21, "职业注册不全");
                Check(db.FindPresetByName("VBM AI")!.Modules.Any(m => m.Type == typeof(NormalMovement)), "移动没有加载");
                Check(RotationModuleRegistry.Modules.Count > 57, "生成的职业注册表异常");
            });
            Suite("Live movement and IPC", () => Motion(manager, db, hints, player, boss));
            using var module = new EntryProbe(world, boss);
            Suite("MechanicSafetyTests", () => MechanicSafetyTests.Run(module, player, Check));
            Suite("RadarDrawingTests", () => RadarDrawingTests.Run(Check));
            Suite("UpstreamCore20260922Tests", () => UpstreamCore20260922Tests.Run(Check));
            Suite("UpstreamBoard20260922Tests", () => UpstreamBoard20260922Tests.Run(Check));
            Suite("UpstreamHealing20260922Tests", () => UpstreamHealing20260922Tests.Run(manager, player, hints, Check));
            Suite("BoardUpstreamTests", () => BoardUpstreamTests.Run(Check));
            Suite("UpstreamSeptemberTests", () => UpstreamSeptemberTests.Run(Check));
            Suite("CastrumUpstreamTests", () => CastrumUpstreamTests.Run(Check));
            Suite("ThirdBoardUpstreamTests", () => ThirdBoardUpstreamTests.Run(Check));
            Suite("UCOBUpstreamTests", () => UCOBUpstreamTests.Run(Check));
            Suite("UCOBSeptemberTests", () => UCOBSeptemberTests.Run(Check));
            Suite("RotationSeptemberTests", () => RotationSeptemberTests.Run(manager, player, hints, Check));
            Suite("PrePullMigrationTests", () => PrePullMigrationTests.Run(Check));
            Suite("UpstreamBoard20261008Tests", () => UpstreamBoard20261008Tests.Run(Check));
            Suite("UpstreamRadar20261008Tests", () => UpstreamRadar20261008Tests.Run(Check));
            Suite("UpstreamUCOB20261008Tests", () => UpstreamUCOB20261008Tests.Run(Check));
            Suite("UpstreamEden20261015Tests", () => UpstreamEden20261015Tests.Run(Check));
            Suite("UpstreamKage20261015Tests", () => UpstreamKage20261015Tests.Run(manager, player, boss, hints, Check));
            Suite("UpstreamHETrials20261015Tests", () => UpstreamHETrials20261015Tests.Run(Check));
            Suite("UpstreamQuest20261015Tests", () => UpstreamQuest20261015Tests.Run(world, player, hints, Check));
            Suite("UpstreamOmega20261024Tests", () => UpstreamOmega20261024Tests.Run(Check));
            Suite("DotTargetingTests", () => DotTargetingTests.Run(manager, player, hints, Check));
            Suite("EncounterGoalSnapshotTests", () => CheckEncounterGoalSnapshots().GetAwaiter().GetResult());
            RunAdditional(manager, player, boss, hints, module);
        }
        finally { ImGui.DestroyContext(imgui); }
    }

    static unsafe void Motion(PlanManager plan, PresetDatabase db, AIHints hints, Actor player, Actor boss)
    {
        var world = plan.WorldState;
        var amex = RuntimeHelpers.GetUninitializedObject(Internal("BossMod.ActionManagerEx"));
        var ptr = amex.GetType().GetField("_inst", All)!.FieldType;
        // Only the zero-valued action manager cast fields are read. Never call native hooks.
        var memory = NativeMemory.AllocZeroed((nuint)Marshal.SizeOf(ptr.GetElementType()!));
        try
        {
            Set(amex, "_inst", Pointer.Box(memory, ptr));
            Set(amex, "_animLockTweak", Activator.CreateInstance(amex.GetType().GetField("_animLockTweak", All)!.FieldType));
            var movement = RuntimeHelpers.GetUninitializedObject(Internal("BossMod.MovementOverride"));
            var externalPath = new[] { false };
            Set(movement, "_navmeshPathIsRunning", externalPath);
            Set(movement, "_navRebornPathIsRunning", new bool[1]);
            using var ai = (IDisposable)Activator.CreateInstance(Internal("BossMod.AI.AIManager"), world, hints, plan.Bossmods, db, plan, amex, movement)!;
            var obstacles = RuntimeHelpers.GetUninitializedObject(Internal("BossMod.Pathfinding.ObstacleMapManager"));
            using var ipc = (IDisposable)Activator.CreateInstance(Internal("BossMod.IPCProvider"), plan.Bossmods, hints, plan, movement, ai, obstacles)!;
            var selection = new Selection(ai, db, plan);
            Suite("Movement owner", () => TestOwner(selection, hints, player, externalPath));
            Suite("AutoDuty", () => AutoDutyRangeTests.Run(selection, hints, boss, Endpoints, Check));
            RunMovement(selection, plan, hints, player, boss, ai);
            ipc.Dispose();
            Check(Endpoints.Count == 0, "卸载后 IPC 注册仍在");
        }
        finally { NativeMemory.Free(memory); }
    }

    static void TestOwner(Selection manager, AIHints hints, Actor player, bool[] externalPath)
    {
        var output = new Preset("职业输出");
        output.AddModule(typeof(OutputProbe), new("probe", "", "", "", RotationModuleQuality.Good, new(~0ul), 100), (m, p) => new OutputProbe(m, p));
        Preset MovePreset(string name, NormalMovement.DestinationStrategy strategy)
        {
            var p = new Preset(name);
            var index = p.AddModule(typeof(NormalMovement), NormalMovement.Definition(), (m, a) => new NormalMovement(m, a));
            p.Modules[index].SerializedSettings.Add(new(0, (int)NormalMovement.Track.Destination, new StrategyValueTrack { Option = (int)strategy, Target = StrategyTarget.PointAbsolute, Offset1 = 10 }));
            return p;
        }
        void Tick() { hints.Clear(); manager.Tick(); }
        var movement = MovePreset("任意名称", NormalMovement.DestinationStrategy.Explicit);
        manager.Activate(output); manager.Activate(movement); Tick();
        Check(hints.ForcedMovement is { X: > 0 } && hints.ActionsToExecute.Entries.Count == 1, "职业与移动应同时执行");
        movement.Name = "重命名后"; Tick();
        Check(hints.ForcedMovement is { X: > 0 }, "改名不改变移动");
        manager.Deactivate(movement); Tick();
        Check(hints.ForcedMovement == null && hints.ActionsToExecute.Entries.Count == 1, "只关闭移动");
        manager.Activate(movement); manager.Deactivate(output); Tick();
        Check(hints.ForcedMovement is { X: > 0 } && hints.ActionsToExecute.Entries.Count == 0, "只关闭职业循环");
        manager.Activate(output);
        var stop = MovePreset("停止", NormalMovement.DestinationStrategy.None);
        manager.Deactivate(movement); manager.Activate(stop); manager.Activate(movement); Tick();
        Check(hints.ForcedMovement == null && hints.ActionsToExecute.Entries.Count == 1, "首个移动模块明确停止");
        manager.Deactivate(stop); Tick();
        Check(hints.ForcedMovement is { X: > 0 }, "解除停止后恢复");
        externalPath[0] = true; Tick(); externalPath[0] = false;
        Check(hints.ForcedMovement == null && hints.ActionsToExecute.Entries.Count == 1, "让出外部导航");
        foreach (var mode in new[] { AIHints.SpecialMode.Pyretic, AIHints.SpecialMode.NoMovement })
        {
            hints.Clear(); hints.ImminentSpecialMode = (mode, manager.WorldState.CurrentTime, DateTime.MaxValue);
            manager.Tick();
            Check(hints.ForcedMovement == null, "静止机制 " + mode);
        }
        Tick();
        player.PendingKnockbacks.Add(default);
        try { Tick(); Check(hints.ForcedMovement == null, "击退待结算不移动"); }
        finally { player.PendingKnockbacks.Clear(); }
        manager.Stop(); Tick();
        Check(hints.ActionsToExecute.Entries.Count == 0 && hints.ForcedMovement == null, "总停止");
        manager.Clear();
    }

    internal sealed class Selection(object ai, PresetDatabase presets, PlanManager plan)
    {
        public WorldState WorldState => plan.WorldState;
        public Actor? Player => plan.Player;
        public PresetDatabase Database => presets;
        public IReadOnlyList<Preset> Presets => (IReadOnlyList<Preset>)ai.GetType().GetProperty("ActivePresets")!.GetValue(ai)!;
        public bool IsForceDisabled => (bool)ai.GetType().GetProperty("IsForceDisabled")!.GetValue(ai)!;
        public object? Driver => Get<object?>(ai, "_presetMovement");
        public void Tick() => Call(ai, "Update");
        public void Activate(Preset p) => Call(ai, "Activate", p, false);
        public void Clear() => Call(ai, "Clear");
        public void Deactivate(Preset p) => Call(ai, "Deactivate", p);
        public void Stop() => Call(ai, "SetForceDisabled");
    }
}

sealed class OutputProbe(IRotationModuleHost m, Actor p) : JobModule(m, p)
{
    public override void Execute(StrategyValues s, ref Actor? target, float delay, bool moving) => Hints.ActionsToExecute.Push(new ActionID(ActionType.Spell, 9), Player, 1000);
}

public class OfflineProxy : DispatchProxy
{
    private Func<MethodInfo, object?[]?, object?> _handler = null!;
    public static object Create(Type type, Func<MethodInfo, object?[]?, object?> handler)
    {
        var result = DispatchProxy.Create(type, typeof(OfflineProxy));
        ((OfflineProxy)result)._handler = handler;
        return result;
    }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => _handler(method!, args);
}

[ModuleInfo(BossModuleInfo.Maturity.WIP, PrimaryActorOID = 0xffff2101, Expansion = BossModuleInfo.Expansion.Global, Category = BossModuleInfo.Category.Dungeon)]
public sealed class EntryProbe(WorldState w, Actor a) : BossModule(w, a, default, new ArenaBoundsCircle(20));
public sealed class EntryProbeStates : StateMachineBuilder { public EntryProbeStates(EntryProbe m) : base(m) { TrivialPhase(); } }

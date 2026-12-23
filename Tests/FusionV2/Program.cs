using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using BossMod;
using BossMod.AI;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;

var dev = Environment.GetEnvironmentVariable("DALAMUD_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher/addon/Hooks/dev");
AssemblyLoadContext.Default.Resolving += (_, name) => File.Exists(Path.Combine(dev, name.Name + ".dll"))
    ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dev, name.Name + ".dll")) : null;

static void Check(bool ok, string description)
{
    if (!ok)
        throw new InvalidOperationException(description);
}

static Preset WithMovement(string name, NormalMovement.DestinationStrategy destination)
{
    var preset = new Preset(name);
    var index = preset.AddModule(typeof(NormalMovement), NormalMovement.Definition(), static (host, player) => new NormalMovement(host, player));
    preset.Modules[index].SerializedSettings.Add(new(default, (int)NormalMovement.Track.Destination, new StrategyValueTrack { Option = (int)destination }));
    return preset;
}

var stop = WithMovement("first", NormalMovement.DestinationStrategy.None);
var move = WithMovement("second", NormalMovement.DestinationStrategy.Pathfind);
var jobs = new Preset("jobs");
jobs.AddModule(typeof(StayCloseToTarget), StayCloseToTarget.Definition(), static (host, player) => new StayCloseToTarget(host, player));
Check(Preset.Compose([]) == null, "空选择不应激活模块");
Check(ReferenceEquals(Preset.Compose([jobs]), jobs), "单预设保留原始实例");
var combined = Preset.Compose([jobs, stop, move])!;
Check(combined.Modules.Count == 2 && ReferenceEquals(combined.Modules[1], stop.Modules[0]), "首个 None 不可由后续移动模块覆盖");
Check(ReferenceEquals(Preset.Compose([move, stop])!.Modules.Single(), move.Modules[0]), "按用户选择顺序决定移动控制权");
stop.Modules[0].TransientSettings.Add(new(default, 0, new StrategyValueTrack { Option = 1 }));
Check(combined.ActiveStrategyOverrides(1, default).Option(NormalMovement.Track.Destination).As<NormalMovement.DestinationStrategy>() == NormalMovement.DestinationStrategy.Pathfind,
    "组合后应立即读取新下发的临时策略");
stop.Modules[0].TransientSettings.Clear();
Check(combined.ActiveStrategyOverrides(1, default).Option(NormalMovement.Track.Destination).As<NormalMovement.DestinationStrategy>() == NormalMovement.DestinationStrategy.None,
    "清除临时策略后应恢复 None");
foreach (var def in new[] { StayCloseToTarget.Definition(), StayCloseToPartyRole.Definition() })
{
    var track = (StrategyConfigTrack)def.Configs.Single(c => c.InternalName == "range");
    var options = track.Options.Select(o => o.InternalName).ToList();
    Check(options.Count == 293 && options.Distinct().Count() == options.Count, "距离选项缺失或重名");
    Check(options[0] == "None" && options[1] == "1.1" && options[290] == "30" && options[291] == "1" && options[292] == "OnHitbox", "距离索引须保持兼容");
}

// Exercise the implementation used by IPC without making its helpers public plugin API.
var proximity = typeof(StayCloseToTarget).Assembly.GetType("BossMod.Autorotation.MiscAI.ProximityRange", true)!;
var parseDistance = proximity.GetMethod("Parse")!.CreateDelegate<Func<string, int>>();
foreach (var (wire, expected) in new[] { ("1.0", 291), ("1.1", 1), ("3.50", 25), ("30.0", 290), ("0", -1), ("30.1", -1), ("1.01", -1), ("2,5", -1) })
    Check(parseDistance(wire) == expected, $"距离参数 {wire} 解析错误");

var session = WithMovement("session", NormalMovement.DestinationStrategy.Pathfind);
session.AddModule(typeof(StayCloseToTarget), StayCloseToTarget.Definition(), static (host, player) => new StayCloseToTarget(host, player));
session.AddModule(typeof(StayCloseToPartyRole), StayCloseToPartyRole.Definition(), static (host, player) => new StayCloseToPartyRole(host, player));
foreach (var module in session.Modules)
    module.TransientSettings.Add(new(default, 0, new StrategyValueTrack { Option = 1 }));
var roleSettings = session.Modules.Single(m => m.Type == typeof(StayCloseToPartyRole));
roleSettings.TransientSettings.Add(new(default, 1, new StrategyValueTrack { Option = 291 }));
var endSession = proximity.GetMethod("EndSession")!.CreateDelegate<Action<Preset>>();
var active = Preset.Compose([session, move])!;
Check(active.Modules.Sum(m => m.TransientSettings.Count) == 4, "组合不得丢失启用前下发的策略");
endSession(session);
endSession(session);
Check(active.Modules.Where(m => m.Type != typeof(NormalMovement)).All(m => m.TransientSettings.Count == 0), "退出应清理两种距离以及职能");
var owner = active.Modules.Single(m => m.Type == typeof(NormalMovement));
Check(owner.TransientSettings.Count == 1 && owner.SerializedSettings.Count == 1, "不可清理其他模块的临时或持久策略");

var hold = new CastSettleHold();
var now = DateTime.UnixEpoch;
Check(!hold.Update(now, false, true, out _), "静止不能触发停步保护");
Check(hold.Update(now, true, true, out var started) && started, "紧急移动必须抑制重复读条");
Check(!hold.Update(now.AddSeconds(1), false, false, out _), "停止后保护必须释放");

var schema = PlanPresetConverter.PresetSchema;
Check(schema.CurrentVersion == 8 && PlanPresetConverter.PlanSchema.CurrentVersion == 8, "预设与计划版本不兼容");
var installed = new FileInfo(Path.Combine(AppContext.BaseDirectory, "DefaultRotationPresets.json"));
var original = File.ReadAllBytes(installed.FullName);
var shipped = schema.Load(installed);
using (shipped.document)
{
    var presets = shipped.payload.EnumerateArray().ToDictionary(p => p.GetProperty("Name").GetString()!);
    var pld = presets["VBM Default"].GetProperty("Modules").GetProperty("BossMod.Autorotation.xan.PLD");
    Check(pld.EnumerateArray().Any(s => s.GetProperty("Track").GetString() == "Intervene" && s.GetProperty("Option").GetString() == "Delay"), "调停必须留给手动操作");
    Check(presets.ContainsKey("VBM AI") && presets.ContainsKey("VBM Multibox"), "缺少移动预设");
}
Check(original.SequenceEqual(File.ReadAllBytes(installed.FullName)), "加载不得修改内置文件");

var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "temp", "fusion-v2-" + Guid.NewGuid().ToString("N")));
try
{
    var path = Path.Combine(temp.FullName, "user.json");
    const string legacy = """{"version":7,"payload":[{"Name":"legacy","Modules":{"BossMod.Autorotation.kage.KageBLM":[{"Track":"LeyLines","Option":"ASAP"}]}}]}""";
    File.WriteAllText(path, legacy, new UTF8Encoding(false));
    var migrated = schema.Load(new(path));
    using (migrated.document)
        Check(migrated.payload[0].GetProperty("Modules").GetProperty("BossMod.Autorotation.kage.KageBLM")[0].GetProperty("Option").GetString() == "Force", "旧 Kage 策略升级失败");
    Check(File.ReadAllText(path, Encoding.UTF8) == legacy && !File.Exists(path + ".v7"), "只读迁移不得重写原件");
    try
    {
        schema.Save(new(path), _ => throw new InvalidOperationException("interrupted"));
        throw new Exception("没有模拟到中断");
    }
    catch (InvalidOperationException e) when (e.Message == "interrupted") { }
    Check(File.ReadAllText(path, Encoding.UTF8) == legacy, "序列化失败不应截断旧文件");
    schema.Save(new(path), writer => { writer.WriteStartArray(); writer.WriteEndArray(); });
    Check(File.ReadAllText(ConfigFiles.BackupPath(path), Encoding.UTF8) == legacy, "替换时必须保留上次有效配置");
    const string future = """{"version":999,"payload":[]}""";
    File.WriteAllText(path, future, new UTF8Encoding(false));
    try
    {
        schema.Load(new(path));
        throw new Exception("误接受未来版本");
    }
    catch (ArgumentException) { }
    Check(File.ReadAllText(path, Encoding.UTF8) == future, "不支持的版本必须保持原样");
}
finally
{
    foreach (var file in temp.EnumerateFiles())
        file.Delete();
    temp.Delete();
}
Console.WriteLine("Fusion V2 regression checks passed.");

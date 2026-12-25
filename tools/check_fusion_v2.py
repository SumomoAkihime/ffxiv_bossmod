"""Fusion V2 静态检查。只读源码与清单，不加载插件或执行回归用例。"""
import json
from pathlib import Path
import re
import sys
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "BossMod"


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    project = ElementTree.parse(SOURCE / "BossModReborn.csproj")
    require(project.findtext(".//AssemblyName") == "BossMod", "程序集身份改变")
    plugin = json.loads(read("BossMod/BossMod.json"))
    require(plugin["InternalName"] == "BossMod" and plugin["Author"] == "veyn&Sumomo", "插件身份不符")
    lock = next(iter(json.loads(read("BossMod/packages.lock.json"))["dependencies"].values()))
    refs = {item.get("Include"): item.get("Version") for item in project.findall(".//PackageReference")}
    require(refs == {name: info["resolved"] for name, info in lock.items() if info["type"] == "Direct"}, "直接依赖锁不一致")
    compiler = project.find(".//PackageReference[@Include='Microsoft.Net.Compilers.Toolset']")
    generator = ElementTree.parse(SOURCE.parent / "BossMod.SourceGen/BossMod.SourceGen.csproj")
    roslyn = generator.find(".//PackageReference[@Include='Microsoft.CodeAnalysis.CSharp']")
    require(compiler is not None and compiler.get("PrivateAssets") == "all" and roslyn is not None
            and compiler.get("Version") == roslyn.get("Version") == "5.9.0", "构建期编译器与源生成器的 Roslyn 版本或隔离设置异常")
    require(refs.get("RebornMaterial") == "7.5.8.28", "UI 版本与基线不符")
    require(project.find(".//None[@Update='DefaultRotationPresets.json']/CopyToOutputDirectory") is not None, "缺少内置预设复制项")
    require("DefaultRotationPresets.json" in read("BossMod/Plugin/Plugin.cs"), "预设加载路径错误")
    for resource in project.findall(".//EmbeddedResource"):
        path = resource.get("Include").replace("\\", "/")
        if "*" not in path:
            require((SOURCE / path).is_file(), "缺少资源 " + path)

    definitions = {}
    for folder in ("Rotations", "Movement/PresetModules"):
        for path in (SOURCE / "Automation" / folder).rglob("*.cs"):
            source = read(path)
            namespace = re.search(r"namespace ([\w.]+);", source)[1]
            for name in re.findall(r"\[PresetModule\]\s+public (?:sealed )?class (\w+)\(IRotationModuleHost manager, Actor player\)", source):
                key = f"{namespace}.{name}"
                require(key not in definitions, "重复注册 " + key)
                require("static RotationModuleDefinition Definition()" in source, "缺少模块定义 " + key)
                definitions[key] = source
    baseline = json.loads(read("sync/fusion-v2.json"))
    jobs = set(baseline["v1Jobs"])
    require(len(jobs) == 57 and jobs.issubset(definitions), "缺少 V1 职业模块 " + str(sorted(jobs.difference(definitions))))
    presets = json.loads(read("BossMod/DefaultRotationPresets.json"))
    migrations = read("BossMod/Automation/Planner/PlanPresetConverter.cs").count("res.Converters.Add(")
    require(presets["version"] == migrations == 8, "内置预设与迁移版本不一致")
    modules = {entry["Name"]: entry["Modules"] for entry in presets["payload"]}
    require(len(modules) == len(presets["payload"]), "预设名称冲突")
    for name, contents in modules.items():
        for kind, settings in contents.items():
            require(kind in definitions, f"{name} 缺少模块 {kind}")
            if ".MiscAI." in kind:
                for setting in settings:
                    require('"' + setting["Track"] + '"' in definitions[kind], f"{name} 缺少策略 {kind} {setting['Track']}")
    require(len(modules["VBM Default"]) == 21, "默认职业数改变")
    pld = modules["VBM Default"]["BossMod.Autorotation.xan.PLD"]
    require([v.get("Option") for v in pld if v["Track"] == "Intervene"] == ["Delay"], "调停策略改变")
    for name in ("VBM AI", "VBM Multibox"):
        movement = modules[name]["BossMod.Autorotation.MiscAI.NormalMovement"]
        require(any(s["Track"] == "Destination" and s["Option"] == "Pathfind" for s in movement), name + " 未启用寻路")
    endpoints = []
    for path in (SOURCE / "Integrations").glob("IPCProvider*.cs"):
        endpoints.extend(re.findall(r'\bRegister\("([^"]+)"', read(path)))
    require(len(set(endpoints)) == len(endpoints), "IPC 注册重名")
    expected = set(baseline["v1Ipc"])
    require(not expected.difference(endpoints), "旧 IPC 缺失 " + str(sorted(expected.difference(endpoints))))
    nav = read("BossMod/Pathfinding/NavigationDecision.cs")
    search = nav.split("private static NavigationDecision Search(", 1)[1].split("private static void AvoidForbiddenZone", 1)[0]
    require("Task.Run(() => Search(ctx, input))" in nav and not re.search(r"\b(?:hints|player|Actor|AIHints)\b", search), "后台搜索依赖帧状态")
    require("zone.shapeDistance != null" in nav and "if (lenZones == 0)" in nav, "空禁区防护缺失")
    require(not list((SOURCE / "Modules/RealmReborn/Alliance/A14Phlegethon").glob("*.cs")), "重复注册 Phlegethon")
    movement = read("BossMod/Automation/Movement/AIBehaviour.cs")
    take = movement.split("private bool TakePathfindResult", 1)[1].split("private Targeting", 1)[0]
    require(take.index("_pathfindTaskGeneration != _pathfindGeneration") < take.index("decision = task.Result"), "失效路径可能被采用")
    require("if (!task.IsCompletedSuccessfully)" in take and "++_pathfindGeneration;" in movement, "异步错误或代次隔离缺失")
    selector = read("BossMod/Automation/Planner/PlanWindow.cs").split("internal static bool DrawRotationSelector(", 1)[1].split("private void DrawPositional(", 1)[0]
    require("var selected = ai.ActivePresets.Contains(p);" in selector
            and "M3Button(p.Name, style: selected ? M3ButtonStyle.Filled : M3ButtonStyle.Outlined)" in selector,
            "预设按钮必须按各自的激活状态绘制")
    require('M3Button(Loc.T("Disabled"), style: disabled ? M3ButtonStyle.Danger : M3ButtonStyle.Outlined)' in selector,
            "总停用按钮必须显示实际暂停状态")
    manager = read("BossMod/Automation/Movement/AIManager.cs")
    require("if (!next.Contains(p))" in manager and "PresetDeactivated?.Invoke(p)" in manager, "退出事件必须按实际移除项触发")
    require("movement.ForbidMovement" in manager and "_movement.FollowPathActive()" in manager, "停止或外部导航让出缺失")
    ipc = read("BossMod/Integrations/IPCProvider.Presets.cs")
    require("ai.PresetDeactivated += ProximityRange.EndSession" in ipc and "ai.PresetDeactivated -= ProximityRange.EndSession" in ipc, "距离会话未绑定退出事件")
    distance = read("BossMod/Automation/Movement/PresetModules/StayCloseToTarget.cs")
    require("if (option == 0)" in distance and "if (option == OnHitbox)" in distance, "未设置与贴圈必须分开")
    stormblood = SOURCE / "Modules/Stormblood"
    octet = read(stormblood / "Ultimate/UCOB/P3GrandOctet.cs")
    require("DiveOrder != 0 || Casters.Count != 5" in octet and "Casters.Add(actor);" in octet and "AOEs.RemoveAll(aoe => aoe.ActorID == caster.InstanceID) > 0" in octet, "八连俯冲过早分配或清理错误")
    require("hints.ForbiddenZones.Clear()" not in read(stormblood / "Ultimate/UWU/P1Mesohigh.cs") and "NeedsIntercept(target)" in read(stormblood / "Ultimate/UWU/P2SearingWind.cs"), "接线不可清空其他机制禁区")
    discharge = read(stormblood / "Raid/O12NOmegaMF/O12NOmegaMF.cs").split("class Discharger(", 1)[1].split("class GroundZero(", 1)[0]
    require(all(token in discharge for token in ("s.Source == caster", "OnActorDestroyed", "IsImmune(", "UnsafeDischarges")), "连续放电的来源、免疫或销毁清理缺失")
    require(all(f'[new("{code}"u8)] = ParsePartyAllianceIndex' in read("BossMod/Replay/ReplayParserLog.cs") for code in ("PALI", "ALGI")), "回放联盟分组不兼容")
    require("tank.TargetID == actor.InstanceID" in read(SOURCE / "Modules/Shadowbringers/Alliance/A14WalkingFortress/A14WalkingFortress.cs"), "激光来源必须匹配标记者")
    twister = read(stormblood / "Ultimate/UCOB/Twister.cs")
    require("hints.ForcedMovement = Vector3.Zero;" in twister and "hints.GoalZonesEnabled = false;" in twister, "旋风快照前后移动保护缺失")
    require("Plan.Targeting.AddRange(targeting)" in read("BossMod/Automation/Planner/Timeline/CooldownPlannerColumns.cs"), "刷新后计划目标丢失")
    print(f"静态核对通过，含 {len(definitions)} 个预设模块声明、{len(modules)} 份内置预设、{len(expected)} 个旧 IPC 名称。")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()

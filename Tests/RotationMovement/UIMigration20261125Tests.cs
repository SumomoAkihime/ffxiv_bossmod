using System.Collections;
using System.Reflection;
using System.Text.Json;
using BossMod;
using BossMod.Autorotation;
using BossMod.RebornUI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

static class UIMigration20261125Tests
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type Internal(string name) => typeof(InterfaceConfig).Assembly.GetType("BossMod.RebornUI." + name, true)!;
    static object? Field(object value, string name) => value.GetType().GetField(name, All)!.GetValue(value);

    public static void Run(Program.Selection manager, Action<bool, string> check)
    {
        Program.Suite(nameof(Configuration), () => Configuration(check));
        Program.Suite(nameof(RotationState), () => RotationState(manager, check));
        Program.Suite(nameof(WindowOwnership), () => WindowOwnership(check));
        Program.Suite(nameof(SettingsAndLocalization), () => SettingsAndLocalization(manager.WorldState, check));
        Program.Suite(nameof(InitializationFailure), () => InitializationFailure(manager, check));
    }

    static void Configuration(Action<bool, string> check)
    {
        var root = new ConfigRoot();
        root.Initialize();
        var file = new FileInfo(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "ui.json"));
        file.Directory!.Create();
        root.LoadFromFile(file);
        var config = root.Get<InterfaceConfig>();
        check(config.TextScale == 1 && config.ElementScale == 1 && config.PaddingScale == 1 && config.MotionScale == 1, "界面配置的字号、控件、间距与动画采用上游默认值");
        check(!config.CompactSettings && config.InlineDescriptions && !config.IconSidebar, "界面默认布局、说明与侧栏设置正确");
        config.TextScale = 1.25f;
        config.ElementScale = 0.9f;
        config.MotionScale = 0;
        config.IconSidebar = true;
        config.Modified.Fire();
        root.Flush();
        var loaded = new ConfigRoot();
        loaded.Initialize();
        loaded.LoadFromFile(file);
        var restored = loaded.Get<InterfaceConfig>();
        check(restored.TextScale == 1.25f && restored.ElementScale == 0.9f && restored.MotionScale == 0 && restored.IconSidebar, "新增界面设置经本地ConfigNode序列化完整往返");
        using var data = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
        check(!data.RootElement.GetRawText().Contains("UiAccentColor"), "M3 接口属性不重复序列化");
    }

    static void RotationState(Program.Selection manager, Action<bool, string> check)
    {
        var original = manager.Presets.ToArray();
        try
        {
            manager.Clear();
            check(manager.Presets.Count == 0 && !manager.IsForceDisabled, "无预设状态");
            var first = new Preset("职业");
            var second = new Preset("移动");
            manager.Activate(first);
            manager.Activate(second);
            check(manager.Presets.SequenceEqual([first, second]), "多选保留顺序");
            manager.Deactivate(first);
            check(manager.Presets.SequenceEqual([second]), "移除一项保留其他预设");
            manager.Stop();
            check(manager.IsForceDisabled && manager.Presets.Count == 0, "总停止清空选择");
        }
        finally
        {
            manager.Clear();
            foreach (var preset in original)
                manager.Activate(preset);
        }
    }

    static void WindowOwnership(Action<bool, string> check)
    {
        var system = Service.WindowSystem!;
        using var inner = new ProbeWindow();
        var wrap = Internal("FoldHost").GetMethod("Wrap", All)!.MakeGenericMethod(typeof(ProbeWindow));
        var actions = Array.CreateInstance(wrap.GetParameters()[5].ParameterType.GetElementType()!, 0);
        var host = (BossMod.RebornUI.RebornPanelWindow)wrap.Invoke(null, ["UI test", new System.Numerics.Vector2(400, 300), new WindowSizeConstraints(), null, null, actions])!;
        try
        {
            check(!system.Windows.Contains(inner) && system.Windows.Contains(host), "折叠宿主接管窗口注册且保留原窗口实例");
            host.OnOpen();
            host.PreOpenCheck();
            check(inner.OpenCount == 1 && inner.PreCount == 1 && host.IsOpen, "折叠宿主转发生命周期与打开状态");
            host.GetType().GetMethod("OnCloseRequested", All)!.Invoke(host, null);
            host.OnClose();
            check(!inner.IsOpen && inner.CloseCount == 1, "关闭宿主只向原窗口发送一次关闭回调");
            host.Dispose();
            check(system.Windows.Contains(inner) && !system.Windows.Contains(host), "释放折叠宿主后恢复原窗口注册");
            host.Dispose();
            check(system.Windows.Count(window => ReferenceEquals(window, inner)) == 1, "重复清理保持原窗口唯一注册");
        }
        finally { host.Dispose(); }
    }

    static void SettingsAndLocalization(WorldState world, Action<bool, string> check)
    {
        var assembly = typeof(InterfaceConfig).Assembly;
        var loc = assembly.GetType("BossMod.Loc", true)!;
        var t = loc.GetMethod("T", All, [typeof(string)])!;
        check(t.Invoke(null, ["untranslated fixture"]) is "untranslated fixture", "未知翻译保留原文");
        check(assembly.GetManifestResourceNames().Any(n => n.Contains("zh", StringComparison.OrdinalIgnoreCase)), "嵌入中文资源");
        check(Service.Config._nodes.ContainsKey(typeof(InterfaceConfig)), "界面配置已注册");
    }

    static void InitializationFailure(Program.Selection manager, Action<bool, string> check)
    {
        var existing = Service.WindowSystem!.Windows.ToArray();
        var wrap = Internal("FoldHost").GetMethod("Wrap", All)!.MakeGenericMethod(typeof(ProbeWindow));
        var actions = Array.CreateInstance(wrap.GetParameters()[5].ParameterType.GetElementType()!, 0);
        var host = wrap.Invoke(null, ["Missing", new System.Numerics.Vector2(400, 300), new WindowSizeConstraints(), null, null, actions]);
        check(host == null && existing.SequenceEqual(Service.WindowSystem!.Windows), "找不到窗口时不注册残缺宿主");
    }

    sealed class ProbeWindow() : UIWindow("ui-migration-probe", false, new(400, 300))
    {
        public int OpenCount;
        public int CloseCount;
        public int PreCount;
        public override void Draw() { }
        public override void OnOpen() => ++OpenCount;
        public override void OnClose() => ++CloseCount;
        public override void PreOpenCheck() { ++PreCount; IsOpen = true; }
    }
}

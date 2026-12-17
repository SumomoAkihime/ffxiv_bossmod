using BossMod.ActionTweaks.CustomCombos;
using FFXIVClientStructs.FFXIV.Client.UI;
using BossMod.Autorotation;
using Dalamud.Common;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using System.IO;
using System.Reflection;
using System.Threading;

namespace BossMod;

public sealed class Plugin : IAsyncDalamudPlugin
{
    public string Name => "Boss Mod";

    private readonly IDalamudPluginInterface _dalamud;
    private readonly ICommandManager CommandManager;
    private readonly string _gameVersion = "unknown";

    private AutorotationSuggestions _suggestions = null!;
    private SlotComboService _slotCombos = null!;
    private ComboHotbarService _comboHotbars = null!;
    private ActionTweaks.TurboHotbars _turboHotbars = null!;

    private RotationDatabase _rotationDB = null!;
    private WorldState _ws = null!;
    private AIHints _hints = null!;
    private BossModuleManager _bossmod = null!;
    private ZoneModuleManager _zonemod = null!;
    private AIHintsBuilder _hintsBuilder = null!;
    private MovementOverride _movementOverride = null!;
    private ActionManagerEx _amex = null!;
    private WorldStateGameSync _wsSync = null!;
    private RotationModuleManager _rotation = null!;
    private AI.AIManager _ai = null!;
    private AI.Broadcast _broadcast = null!;
    private IPCProvider _ipc = null!;
    private DTRProvider _dtr = null!;
    private MultiboxManager _mbox = null!;
    private PartyRolesManager _partyRoles = null!;
    private TimeSpan _prevUpdateTime;
    private DateTime _throttleJump;
    private DateTime _throttleInteract;
    private DateTime _throttleFateSync;
    private DateTime _throttleLeaveDuty;

    private WorldOverlayNode? _worldOverlayNode;

    // windows
    private ConfigUI _configUI = null!; // TODO: should be a proper window!
    private uint _cachedTerritoryId;
    private bool _cachedIsDeepDungeon;
    private BossModuleMainWindow _wndBossmod = null!;
    private BossModuleHintsWindow _wndBossmodHints = null!;
    private BossModulePrePullHintsWindow _wndBossmodPrePullHints = null!;
    private ZoneModuleWindow _wndZone = null!;
    private ReplayManagementWindow _wndReplay = null!;
    private UIRotationWindow _wndRotation = null!;
    private MainDebugWindow _wndDebug = null!;
    private RotationSolverRebornModule _rsr = null!;

    public Plugin(IDalamudPluginInterface dalamud, ICommandManager commandManager, ISigScanner sigScanner, IDataManager dataManager)
    {
        _dalamud = dalamud;
        CommandManager = commandManager;

        if (!dalamud.ConfigDirectory.Exists)
        {
            dalamud.ConfigDirectory.Create();
        }

        var dalamudRoot = dalamud.GetType().Assembly.
                GetType("Dalamud.Service`1", true)!.MakeGenericType(dalamud.GetType().Assembly.GetType("Dalamud.Dalamud", true)!).
                GetMethod("Get")!.Invoke(null, BindingFlags.Default, null, [], null);
        var dalamudStartInfo = dalamudRoot?.GetType().GetProperty("StartInfo", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(dalamudRoot) as DalamudStartInfo;
        _gameVersion = dalamudStartInfo?.GameVersion?.ToString() ?? "unknown";

        InteropGenerator.Runtime.Resolver.GetInstance.Setup(sigScanner.SearchBase, _gameVersion, new(dalamud.ConfigDirectory.FullName + "/cs.json"));
        FFXIVClientStructs.Interop.Generated.Addresses.Register();
        Dx11ArenaRenderer.Initialize(_dalamud.UiBuilder.DeviceHandle);

        dalamud.Create<Service>();
        Service.LogHandlerDebug = msg => Service.Logger.Debug(msg);
        Service.LogHandlerVerbose = msg => Service.Logger.Verbose(msg);
        Service.LuminaGameData = dataManager.GameData;
        Service.WindowSystem = new("bmr");
        Loc.Initialize();
    }

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await Task.Run(InteropGenerator.Runtime.Resolver.GetInstance.Resolve, cancellationToken);

        await Task.Run(() =>
        {
            Service.Config.Initialize();
            Service.Config.LoadFromFile(_dalamud.ConfigFile);

            _rotationDB = new(new(_dalamud.ConfigDirectory.FullName + "/autorot"), new(_dalamud.AssemblyLocation.DirectoryName! + "/DefaultRotationPresets.json"));
        }, cancellationToken);

        await Service.Framework.RunOnFrameworkThread(InitOnFrameworkThread);
    }

    private unsafe void InitOnFrameworkThread()
    {
        //Service.Device = pluginInterface.UiBuilder.Device;
        Service.Condition.ConditionChange += OnConditionChanged;
        MultiboxUnlock.Exec();
        Camera.Instance = new();
        _worldOverlayNode = new();
        Dx11ArenaRenderer.SetWorldOverlayNode(_worldOverlayNode);

        Service.Config.Modified.Subscribe(() => Task.Run(() => Service.Config.SaveToFile(_dalamud.ConfigFile)));

        CommandManager.AddHandler("/bmr", new CommandInfo(OnCommand) { HelpMessage = "Show boss mod settings UI" });

        ActionDefinitions.Instance.UnlockCheck = QuestUnlocked; // ensure action definitions are initialized and set unlock check functor (we don't really store the quest progress in clientstate, for now at least)

        var qpf = (ulong)FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance()->PerformanceCounterFrequency;
        _rsr = new(_dalamud);
        _ws = new(qpf, _gameVersion);
        _hints = new();
        _bossmod = new(_ws);
        _zonemod = new(_ws);
        _hintsBuilder = new(_ws, _bossmod, _zonemod, _rsr);
        _movementOverride = new(_dalamud);
        _amex = new(_ws, _hints, _movementOverride, _rsr);
        _wsSync = new(_ws, _amex);
        _rotation = new(_rotationDB, _bossmod, _hints);
        _suggestions = new(_ws, _hints, _rotationDB, _bossmod);
        _slotCombos = new(_ws, _suggestions, Service.Config);
        _comboHotbars = new(Service.ClientState, Service.GameConfig, Service.Config);
        _turboHotbars = new(Service.Config);
        _amex.ConnectCombos(_slotCombos, _suggestions);
        _slotCombos.Initialize();
        _comboHotbars.Initialize();
        _turboHotbars.Initialize();
        Service.CustomCombos = new(_ws, _rotationDB, _slotCombos, _comboHotbars);
        _ai = new(_rotation, _amex, _movementOverride);
        _broadcast = new();
        _ipc = new(_bossmod, _hints, _rotation, _amex, _movementOverride, _ai, _hintsBuilder.Obstacles);
        _dtr = new(_rotation, _ai);
        _mbox = new(_rotation, _ws);
        _partyRoles = new(_ws);
        _wndBossmod = new(_bossmod, _zonemod);
        Service.BossModWindow = _wndBossmod;
        _wndBossmodHints = new(_bossmod, _zonemod);
        _wndBossmodPrePullHints = new(_bossmod);
        _wndZone = new(_zonemod);
        var config = Service.Config.Get<ReplayManagementConfig>();
        var defaultReplayDir = new DirectoryInfo(_dalamud.ConfigDirectory.FullName + "/replays");
        var replayDir = string.IsNullOrEmpty(config.ReplayFolder) ? defaultReplayDir.FullName : config.ReplayFolder;
        _wndReplay = new ReplayManagementWindow(_ws, _bossmod, _rotationDB, defaultReplayDir);
        _configUI = new(Service.Config, _ws, new DirectoryInfo(replayDir), _rotationDB);
        _wndRotation = new(_rotation, _amex, () => OpenConfigUI("Autorotation presets"));
        _wndDebug = new(_ws, _rotation, _zonemod, _amex, _movementOverride, _hintsBuilder, _dalamud, _rsr);

        RebornUI.MaterialUI.Start(_dalamud, _ws, _rotationDB, _rotation, _ai, new DirectoryInfo(replayDir));

        _dalamud.UiBuilder.DisableAutomaticUiHide = true;
        _dalamud.UiBuilder.Draw += DrawUI;
        _dalamud.UiBuilder.OpenMainUi += OpenDefaultConfigUI;
        _dalamud.UiBuilder.OpenConfigUi += OpenDefaultConfigUI;
    }

    public async ValueTask DisposeAsync()
    {
        await Service.Framework.RunOnFrameworkThread(() =>
        {
            _dalamud.UiBuilder.Draw -= DrawUI;
            _dalamud.UiBuilder.OpenMainUi -= OpenDefaultConfigUI;
            _dalamud.UiBuilder.OpenConfigUi -= OpenDefaultConfigUI;
            Service.CustomCombos = null;
            _turboHotbars.Dispose();
            _slotCombos.Dispose();
            _comboHotbars.Dispose();
            _suggestions.Dispose();
            _wndBossmod.Dispose();
            RebornUI.MaterialUI.Stop();
            Service.Condition.ConditionChange -= OnConditionChanged;
            Dx11ArenaRenderer.SetWorldOverlayNode(null);
            _worldOverlayNode?.Dispose();
            _worldOverlayNode = null;
            Dx11ArenaRenderer.Shutdown();
        });

        _wndDebug.Dispose();
        _wndRotation.Dispose();
        _wndReplay.Dispose();
        _wndZone.Dispose();
        _wndBossmodPrePullHints.Dispose();
        _wndBossmodHints.Dispose();
        _configUI.Dispose();
        _partyRoles.Dispose();
        _mbox.Dispose();
        _dtr.Dispose();
        _ipc.Dispose();
        _ai.Dispose();
        _rotation.Dispose();
        _wsSync.Dispose();
        _amex.Dispose();
        _movementOverride.Dispose();
        _hintsBuilder.Dispose();
        _zonemod.Dispose();
        _bossmod.Dispose();
        ActionDefinitions.Instance.Dispose();
        CommandManager.RemoveHandler("/bmr");
        GarbageCollection();
    }

    private void OnCommand(string cmd, string args)
    {
        Service.Log($"OnCommand: {cmd} {args}");
        var split = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (split.Length == 0)
        {
            OpenConfigUI();
            return;
        }

        switch (split[0].ToUpperInvariant())
        {
            case "D":
                _wndDebug.IsOpen = true;
                _wndDebug.BringToFront();
                break;
            case "CFG":
                var output = Service.Config.ConsoleCommand(new ArraySegment<string>(split, 1, split.Length - 1));
                foreach (var msg in output)
                {
                    Service.ChatGui.Print(msg);
                }

                break;
            case "GC":
                GarbageCollection();
                break;
            case "R":
                HandleReplayCommand(split);
                break;
            case "AR":
                ParseAutorotationCommands(split);
                break;
            case "RADAR" when split.Length == 2 && split[1].Equals("RESET", StringComparison.OrdinalIgnoreCase):
                Service.BossModWindow?.RecenterWindow();
                break;
            case "RESETCOLORS":
                ResetColors();
                break;
            case "RESTOREROTATION":
                ToggleRestoreRotation();
                break;
            case "TOGGLEANTICHEAT":
                ToggleAnticheat();
                break;
        }
    }

    private bool HandleReplayCommand(string[] messageData)
    {
        if (messageData.Length == 1)
        {
            _wndReplay.SetVisible(!_wndReplay.IsOpen);
        }
        else
        {
            switch (messageData[1].ToUpperInvariant())
            {
                case "ON":
                    _wndReplay.StartRecording("", true);
                    break;
                case "OFF":
                    _wndReplay.StopRecording();
                    break;
                default:
                    Service.ChatGui.Print($"[BMR] Unknown replay command: {messageData[1]}");
                    break;
            }
        }
        return false;
    }

    private static void ResetColors()
    {
        var defaultConfig = ColorConfig.DefaultConfig;
        var currentConfig = Service.Config.Get<ColorConfig>();
        var fields = typeof(ColorConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);

        for (var i = 0; i < fields.Length; ++i)
        {
            ref var field = ref fields[i];
            var value = field.GetValue(defaultConfig);
            if (value is Color or Color[])
            {
                field.SetValue(currentConfig, value);
            }
        }

        currentConfig.Modified.Fire();
        Service.Log("Colors have been reset to default values.");
    }

    private static bool ToggleAnticheat()
    {
        var config = Service.Config.Get<ActionTweaksConfig>();
        config.ActivateAnticheat = !config.ActivateAnticheat;
        config.Modified.Fire();
        Service.Log($"The animation lock anticheat is now {(config.ActivateAnticheat ? "enabled" : "disabled")}");
        return true;
    }

    private static bool ToggleRestoreRotation()
    {
        var config = Service.Config.Get<ActionTweaksConfig>();
        config.RestoreRotation = !config.RestoreRotation;
        config.Modified.Fire();
        Service.Log($"Restore character orientation after action use is now {(config.RestoreRotation ? "enabled" : "disabled")}");
        return true;
    }

    private void OpenDefaultConfigUI() => OpenConfigUI();

    private void OpenConfigUI(string showTab = "")
    {
        if (RebornUI.MaterialUI.OpenSettings(showTab))
            return;
        _configUI.ShowTab(showTab);
        _ = new UISimpleWindow("BossModReborn", _configUI.Draw, true, new(300, 300));
    }

    private void DrawUI()
    {
        RebornUI.MaterialUI.BeginFrame();
        var tsStart = DateTime.Now;
        var moveImminent = _movementOverride.IsMoveRequested() && (!_amex.PreventMovingWhileCasting || _movementOverride.IsForceUnblocked());

        _dtr.Update();
        Camera.Instance?.Update();
        _wsSync.Update(_prevUpdateTime);
        _partyRoles.Update();
        _bossmod.Update();
        _zonemod.ActiveModule?.Update();
        _hintsBuilder.Update(_hints, PartyState.PlayerSlot, moveImminent);
        _amex.QueueManualActions();
        _rotation.Update(_amex.AnimationLockDelayEstimate, _movementOverride.IsMoving(), Service.Condition[ConditionFlag.DutyRecorderPlayback]);
        _ai.Update();
        _broadcast.Update();
        _amex.FinishActionGather();

        var uiHidden = Service.GameGui.GameUiHidden || Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Service.Condition[ConditionFlag.WatchingCutscene78] || Service.Condition[ConditionFlag.WatchingCutscene];
        UpdateScreenRiskBorder(uiHidden);
        if (!uiHidden)
        {
            Service.WindowSystem?.Draw();
        }

        ExecuteHints();

        Camera.Instance?.DrawWorldPrimitives();
        _prevUpdateTime = DateTime.Now - tsStart;
    }

    private void UpdateScreenRiskBorder(bool uiHidden)
    {
        var config = BossModuleManager.Config;
        var module = _bossmod.ActiveModule;
        var pc = _ws.Party[PartyState.PlayerSlot];
        var enabled = config.ShowScreenRiskBorder && !uiHidden && module != null && pc != null && !pc.IsDead;
        var haveRisks = enabled && config.ScreenRiskBorderIntensity > 0f && module!.HasRiskHintsForPlayer(PartyState.PlayerSlot, pc!);

        Camera.Instance?.UpdateScreenRiskBorder(enabled, haveRisks, Colors.Enemy, config.ScreenRiskBorderIntensity);
    }

    private unsafe bool QuestUnlocked(uint link)
    {
        if (link == 0)
        {
            return true;
        }
        var territoryId = FFXIVClientStructs.FFXIV.Client.Game.GameMain.Instance()->CurrentTerritoryTypeId;
        if (territoryId != _cachedTerritoryId)
        {
            _cachedTerritoryId = territoryId;
            _cachedIsDeepDungeon = Service.LuminaRow<Lumina.Excel.Sheets.TerritoryType>(territoryId)?.TerritoryIntendedUse.RowId == 31u;
        }
        return _cachedIsDeepDungeon || FFXIVClientStructs.FFXIV.Client.Game.UI.UIState.Instance()->IsUnlockLinkUnlockedOrQuestCompleted(link);
    }

    private unsafe void ExecuteHints()
    {
        _movementOverride.DesiredDirection = _hints.ForcedMovement;
        _movementOverride.MisdirectionThreshold = _hints.MisdirectionThreshold;
        _movementOverride.DesiredSpinDirection = _hints.SpinDirection;

        var targetSystem = FFXIVClientStructs.FFXIV.Client.Game.Control.TargetSystem.Instance();
        SetTarget(_hints.ForcedTarget, &targetSystem->Target);
        SetTarget(_hints.ForcedFocusTarget, &targetSystem->FocusTarget);
        if (_hints.WantClearTarget)
            targetSystem->Target = null;
        if (_hints.WantClearFocusTarget)
            targetSystem->FocusTarget = null;

        foreach (var s in _hints.StatusesToCancel)
        {
            var res = FFXIVClientStructs.FFXIV.Client.Game.StatusManager.ExecuteStatusOff(s.statusId, s.sourceId != default ? (uint)s.sourceId : 0xE0000000);
            Service.Log($"[ExecHints] Canceling status {s.statusId} from {s.sourceId:X} -> {res}");
        }
        if (_hints.WantJump && _ws.CurrentTime > _throttleJump)
        {
            //Service.Log($"[ExecHints] Jumping...");
            FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance()->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 2);
            _throttleJump = _ws.FutureTime(0.1d);
        }

        if (_hints.ShouldLeaveDuty && _ws.CurrentTime >= _throttleLeaveDuty)
        {
            EventFramework.LeaveCurrentContent(false);
            _throttleLeaveDuty = _ws.FutureTime(1d);
        }

        if ((AI.AIManager.Instance?.Beh != null || Autorotation.MiscAI.NormalMovement.Instance != null) && CheckInteractRange(_ws.Party.Player(), _hints.InteractWithTarget))
        {
            // many eventobj interactions "immediately" start some cast animation (delayed by server roundtrip), and if we keep trying to move toward the target after sending the interact request, it will be canceled and force us to start over
            _movementOverride.DesiredDirection = default;

            if (_amex.EffectiveAnimationLock == 0 && _ws.CurrentTime >= _throttleInteract)
            {
                FFXIVClientStructs.FFXIV.Client.Game.Control.TargetSystem.Instance()->InteractWithObject(GetActorObject(_hints.InteractWithTarget), false);
                _throttleInteract = _ws.FutureTime(1.1d);
            }
        }

        HandleFateSync();
        HandleQTE();
    }

    private unsafe void SetTarget(Actor? target, FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject** targetPtr)
    {
        if (target == null || !target.IsTargetable)
        {
            return;
        }

        var obj = GetActorObject(target);

        // 50 in-game units is the maximum distance before nameplates stop rendering (making the mob effectively untargetable)
        // targeting a mob that isn't visible is bad UX
        if (_ws.Party.Player() is { } player)
        {
            var distSq = (player.PosRot.XYZ() - target.PosRot.XYZ()).LengthSquared();
            if (distSq < 2500f)
            {
                *targetPtr = obj;
            }
        }
    }

    private unsafe bool CheckInteractRange(Actor? player, Actor? target)
    {
        var playerObj = GetActorObject(player);
        var targetObj = GetActorObject(target);
        if (playerObj == null || targetObj == null)
        {
            return false;
        }

        // treasure chests have no client-side interact range check at all; just assume they use the standard "small" range, seems to be accurate from testing
        return targetObj->ObjectKind is FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind.Treasure
            ? player?.DistanceToHitbox(target) <= 2.09f
            : EventFramework.Instance()->CheckInteractRange(playerObj, targetObj, 1, false);
    }

    // Compatibility layout and signature from FFXIVClientStructs 73c88ae0d115db0d859ffff2a55c106d7e268526.
    [StructLayout(LayoutKind.Explicit, Size = 0x268)]
    private unsafe struct QTEMash
    {
        [FieldOffset(0x238)] public uint State;
        [FieldOffset(0x258)] public FFXIVClientStructs.FFXIV.Component.GUI.AtkComponentGaugeBar* ProgressBar;
    }

    [StructLayout(LayoutKind.Explicit, Size = 0x278)]
    private struct QTEKeep
    {
        [FieldOffset(0x268)] public float Progress;
    }

    private nint _qteMashComplete;

    private unsafe void HandleQTE()
    {
        if (sizeof(FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase) != 0x238
            || !Service.Config.Get<ClassShared.SharedActionsConfig>().AutoQTE)
            return;

        var units = RaptureAtkUnitManager.Instance()->AllLoadedUnitsList;
        for (var i = 0; i < units.Count; i++)
        {
            var entry = units.Entries[i].Value;
            if (entry == null || !entry->IsReady || !entry->IsVisible)
                continue;

            if (MemoryExtensions.StartsWith(entry->Name, "_QTEMash"u8))
            {
                var mash = (QTEMash*)entry;
                if (mash->State == 1 && mash->ProgressBar != null)
                {
                    // sets internal state variable to 2 (= success), which triggers QTE (parent addon) success callback on next draw; also does ui teardown
                    if (_qteMashComplete == 0 && !Service.SigScanner.TryScanText("E8 ?? ?? ?? ?? 33 C9 E8 ?? ?? ?? ?? 33 D2 48 8B CF", out _qteMashComplete))
                        continue;
                    mash->ProgressBar->SetGaugeValue(mash->ProgressBar->MaxValue, 0, true);
                    var complete = (delegate* unmanaged<QTEMash*, void>)_qteMashComplete;
                    complete(mash);
                }
            }
            // _QTEKeep, _QTEKeepTime
            else if (MemoryExtensions.StartsWith(entry->Name, "_QTEKeep"u8))
            {
                ((QTEKeep*)entry)->Progress = 100;
            }

            // TODO: other variants?
        }
    }

    private unsafe void HandleFateSync()
    {
        var fm = FateManager.Instance();
        var fate = fm->CurrentFate;
        if (fate == null)
        {
            return;
        }

        var shouldDoSomething = _hints.WantFateSync switch
        {
            AIHints.FateSync.Enable => !fm->IsSyncedToFate(fate),
            AIHints.FateSync.Disable => fm->IsSyncedToFate(fate),
            _ => false
        };

        if (shouldDoSomething && _ws.CurrentTime >= _throttleFateSync)
        {
            fm->LevelSync();
            _throttleFateSync = _ws.FutureTime(0.5f);
        }
    }

    private unsafe FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject* GetActorObject(Actor? actor)
    {
        if (actor == null)
        {
            return null;
        }

        var obj = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectManager.Instance()->Objects.IndexSorted[actor.SpawnIndex].Value;
        if (obj == null)
        {
            return null;
        }

        if (obj->EntityId != actor.InstanceID)
        {
            Service.Log($"[ExecHints] Unexpected actor: expected {actor.InstanceID:X} at #{actor.SpawnIndex}, but found {obj->EntityId:X}");
        }

        return obj;
    }

    private void ParseAutorotationCommands(string[] cmd)
    {
        switch (cmd.Length > 1 ? cmd[1].ToUpperInvariant() : "")
        {
            case "CLEAR":
                Service.Log($"Console: clearing autorotation presets '{_rotation.PresetNames}'");
                _rotation.Clear();
                break;
            case "DISABLE":
                Service.Log($"Console: force-disabling from presets '{_rotation.PresetNames}'");
                _rotation.SetForceDisabled();
                break;
            case "SET":
                if (cmd.Length <= 2)
                {
                    Service.Log("Specify an autorotation preset name.");
                }
                else
                {
                    ParseAutorotationSetCommand(cmd[1..], false);
                }

                break;
            case "TOGGLE":
                ParseAutorotationSetCommand(cmd.Length > 2 ? cmd[1..] : [""], true);
                break;
            case "UI":
                _wndRotation.SetVisible(!_wndRotation.IsOpen);
                break;
        }
    }

    private void ParseAutorotationSetCommand(string[] presetName, bool toggle)
    {
        if (presetName.Length < 2)
        {
            Service.Log("No valid preset name provided.");
            return;
        }

        var userInput = string.Join(" ", presetName, 1, presetName.Length - 1).Trim();
        if (userInput == "null" || string.IsNullOrWhiteSpace(userInput))
        {
            _rotation.Clear();
            Service.Log("Cleared autorotation presets.");
            return;
        }
        var normalizedInput = userInput.ToUpperInvariant();
        Preset? preset = null;
        foreach (var p in _rotation.Database.Presets.AllPresets)
        {
            if (p.Name.Trim().Equals(normalizedInput, StringComparison.OrdinalIgnoreCase))
            {
                preset = p;
                break;
            }
        }
        preset ??= RotationModuleManager.ForceDisable;
        if (preset != null)
        {
            Service.Log($"Console: {(toggle ? "toggle" : "set")} changes presets from '{_rotation.PresetNames}' with '{preset.Name}'");
            if (preset == RotationModuleManager.ForceDisable)
                _rotation.SetForceDisabled();
            else if (toggle)
                _rotation.Toggle(preset);
            else
                _rotation.Activate(preset);
        }
        else
        {
            Service.ChatGui.PrintError($"Failed to find preset '{presetName}'");
        }
    }

    private static void OnConditionChanged(ConditionFlag flag, bool value)
    {
        Service.Log($"Condition change: {flag}={value}");
    }

    public static void GarbageCollection()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}

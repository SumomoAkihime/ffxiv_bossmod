using BossMod.Autorotation;

namespace BossMod.AI;

sealed class AIManager : IDisposable
{
    public static AIManager? Instance;
    public readonly PresetDatabase Presets;
    public readonly WorldState WorldState;
    public readonly AIController Controller;
    private readonly AIHints _hints;
    private readonly BossModuleManager _bossmods;
    private readonly AutomovementHost _host;
    private readonly AICommands _commands;
    private static readonly AIConfig _config = Service.Config.Get<AIConfig>();
    private readonly AIManagementWindow _wndAI;
    private readonly AIPresetModules _presetModules;
    private readonly ActionManagerEx _amex;
    private readonly MovementOverride _movement;
    private readonly EventSubscription _presetModified;
    private readonly PlanManager _planner;
    private readonly List<Preset> _active = [];
    public IReadOnlyList<Preset> ActivePresets => _active;
    public event Action<Preset>? PresetDeactivated;
    public bool IsForceDisabled { get; private set; }
    private AIBehaviour? _presetMovement;
    private (Actor Player, Class Job, ulong Target, ulong Interaction, int? Layer, Actor Master)? _source;
    public int MasterSlot = PartyState.PlayerSlot; // non-zero means corresponding player is master
    public AIBehaviour? Beh;
    public Preset? Preset { get; private set; }

    public float ForceMovementIn => (_presetMovement ?? Beh)?.ForceMovementIn ?? float.MaxValue;
    public string GetAIPreset => Preset?.Name ?? string.Empty;

    public AIManager(WorldState ws, AIHints hints, BossModuleManager bossmods, PresetDatabase presets, PlanManager planner, ActionManagerEx amex, MovementOverride movement)
    {
        Instance = this;
        _planner = planner;
        planner.UnsafePullOrDeath += SetForceDisabled;
        planner.CombatEnded += OnCombatEnd;
        WorldState = ws;
        Presets = presets;
        _hints = hints;
        _bossmods = bossmods;
        _amex = amex;
        _movement = movement;
        _wndAI = new AIManagementWindow(this);
        _host = new(planner, ws, hints, bossmods, () => _presetModules?.WantsLoSFix ?? false);
        _presetModules = new(_host, planner);
        Controller = new(ws, amex, movement);
        // A saved follow preference must never start combat automation on load.
        _presetModified = presets.PresetModified.Subscribe(OnPresetModified);
        _commands = new(this);
    }

    public void SetAIPreset(Preset? p) => ReplacePresets(p == null ? [] : [p]);

    public void Activate(Preset preset, bool exclusive = false)
    {
        if (exclusive)
            ReplacePresets([preset]);
        else if (!_active.Contains(preset))
            ReplacePresets([.. _active, preset]);
    }

    public void Deactivate(Preset preset) => ReplacePresets(_active.Where(p => p != preset).ToList());

    public void Clear() => ReplacePresets([]);
    public void SetForceDisabled() => ReplacePresets([], true);

    public void ReplacePresets(List<Preset> next, bool disabled = false)
    {
        if (_active.SequenceEqual(next) && disabled == IsForceDisabled)
            return;

        ResetMovement();
        _presetModules.Clear();
        foreach (var p in _active)
            if (!next.Contains(p))
                PresetDeactivated?.Invoke(p);
        _active.Clear();
        _active.AddRange(next);
        IsForceDisabled = disabled;
        _planner.PresetOverride = disabled || next.Count != 0;
        Preset = Autorotation.Preset.Compose(next);
    }

    public void InvalidateMovementGoals(Preset preset, bool proximityOnly)
    {
        // A range override changes path scores, never an explicit movement order.
        if (_active.Contains(preset) && !(proximityOnly && _presetMovement?.HasExplicitDestination == true))
            ResetMovement();
    }

    private void ResetMovement()
    {
        _presetMovement?.Dispose();
        _presetMovement = null;
        _source = null;
        Beh?.ResetNavigation();
        Controller.Clear();
        if (_hints.ForcedMovementSource == HintSource.Automovement)
            _hints.SetForcedMovement(null, HintSource.Automovement);
    }

    public Preset? FindPreset(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        var allpresets = Presets.AllPresets;
        var count = allpresets.Count;
        for (var i = 0; i < count; ++i)
        {
            var p = allpresets[i];
            if (p.Name.Trim().Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return p;
            }
        }
        return null;
    }

    private void OnPresetModified(Preset? prev, Preset? curr)
    {
        if (prev == null || !_active.Contains(prev))
            return;
        var next = _active.ToList();
        if (curr == null)
            next.Remove(prev);
        else
            next[next.IndexOf(prev)] = curr;
        ReplacePresets(next);
    }

    private void OnCombatEnd()
    {
        if (IsForceDisabled ? PlanManager.Config.ResumePlanOnCombatEnd : PlanManager.Config.ClearPresetOnCombatEnd)
            Clear();
    }

    public void Dispose()
    {
        _planner.UnsafePullOrDeath -= SetForceDisabled;
        _planner.CombatEnded -= OnCombatEnd;
        Clear();
        SwitchToIdle();
        _presetModified.Dispose();
        _presetModules.Dispose();
        _host.Dispose();
        _wndAI.Dispose();
        _commands.Dispose();
        Instance = null;
    }

    public void Update()
    {
        if (!WorldState.Party.Members[MasterSlot].IsValid() && (Beh != null || MasterSlot != PartyState.PlayerSlot))
        {
            SwitchToIdle();
        }

        var player = WorldState.Party.Player();
        if (IsForceDisabled || player == null || player.IsDead || WorldState.Party.Members[PartyState.PlayerSlot].InCutscene
            || Service.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.DutyRecorderPlayback])
        {
            ResetMovement();
            _presetModules.Clear();
            return;
        }

        var master = WorldState.Party[MasterSlot] ?? player;
        var movement = _presetModules.Execute(Preset, Preset != null || _config.AllowActions && Beh?.AfkMode == false,
            _amex.AnimationLockDelayEstimate, _movement.IsMoving());
        var source = (player, player.Class, _hints.ForcedTarget?.InstanceID ?? player.TargetID,
            _hints.InteractWithTarget?.InstanceID ?? 0UL, _hints.PathfindMapArenaProjectionLayer, master);
        if (_source != source || (_presetMovement != null) != movement.Destination.HasValue)
            ResetMovement();
        _source = source;

        // None is an explicit stop, never a request to fall back to manual follow.
        if (movement.ForbidMovement || _config.ForbidMovement || !movement.IgnoreSpecialModes && player.PendingKnockbacks.Count != 0
            || _config.ForbidAIMovementMounted && player.MountId != 0
            || WorldState.Client.Flying || _movement.FollowPathActive())
        {
            ResetMovement();
            return;
        }
        var driver = movement.Destination.HasValue
            ? _presetMovement ??= new AIBehaviour(Controller, WorldState, _hints, _bossmods)
            : Beh;
        if (driver == null)
            return;
        driver.Execute(player, master, Preset != null, movement);
        Controller.Update(player, _hints, WorldState.CurrentTime, movement.Cast, movement.CastExpireIn);
    }

    public void SwitchToIdle()
    {
        Beh?.Dispose();
        Beh = null;
        MasterSlot = PartyState.PlayerSlot;
        ResetMovement();
        _wndAI.UpdateTitle();
    }

    public void SwitchToFollow(int masterSlot)
    {
        SwitchToIdle();
        MasterSlot = WorldState.Party[masterSlot]?.Name == null ? 0 : masterSlot;
        Beh = new AIBehaviour(Controller, WorldState, _hints, _bossmods);
        _wndAI.UpdateTitle();
    }
}

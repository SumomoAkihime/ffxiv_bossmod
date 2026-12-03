using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.AI;

sealed class AIManagementWindow : UIWindow
{
    private static readonly AIConfig _config = Service.Config.Get<AIConfig>();
    private const string _windowID = "###AI debug window";
    private static readonly string[] _positionals = [Loc.Tr("Any"), Loc.Tr("Flank"), Loc.Tr("Rear"), Loc.Tr("Front")];
    private static readonly M3Segment[] _positionalSegments = [new(Loc.Tr("Any")), new(Loc.Tr("Flank")), new(Loc.Tr("Rear")), new(Loc.Tr("Front"))];
    private static readonly M3Segment[] _modeSegments =
    [
        new(Loc.Tr("Full"), FontAwesomeIcon.Running, Loc.Tr("Dodges mechanics, follows and goes to positionals.")),
        new(Loc.Tr("Positional only"), FontAwesomeIcon.Crosshairs, Loc.Tr("Only moves you to your target's flank or rear while you're in melee range. Never dodges mechanics or follows.")),
    ];

    private readonly AIManager _manager;
    private readonly EventSubscriptions _subscriptions;
    private bool _distancesExpanded;

    public AIManagementWindow(AIManager manager) : base(_windowID, false, new(100f, 100f))
    {
        WindowName = $"{Loc.Tr("Automovement")} {Loc.Tr("Off")}{_windowID}";
        _manager = manager;
        _subscriptions = new
        (
            _config.Modified.ExecuteAndSubscribe(() => IsOpen = _config.DrawUI)
        );
        RespectCloseHotkey = false;
    }

    protected override void Dispose(bool disposing)
    {
        _subscriptions.Dispose();
        base.Dispose(disposing);
    }

    public void SetVisible(bool vis)
    {
        if (_config.DrawUI != vis)
        {
            _config.DrawUI = vis;
            _config.Modified.Fire();
        }
    }

    public override void Draw()
    {
        if (M3.IsInitialized)
        {
            DrawThemed();
        }
        else
        {
            DrawClassic();
        }
    }

    public override void OnClose() => SetVisible(false);

    public void UpdateTitle() => WindowName = $"{Loc.Tr("Automovement")}: {(_manager.Beh != null ? Loc.Tr("On") : Loc.Tr("Off"))}{_windowID}";

    private void DrawThemed()
    {
        var full = _config.MovementMode == AIMovementMode.Full;
        var positionalsUsed = !full || _config.FollowTarget;
        var modified = false;

        AIControls.EnabledRow(_manager, false);
        modified |= AIControls.FollowRow(AIControls.Label(nameof(AIConfig.FollowSlot)), null, _config, _manager.WorldState);

        var mode = (int)_config.MovementMode;
        if (M3Widgets.RowSegmented($"{AIControls.Label(nameof(AIConfig.MovementMode))}###ai_mode", ref mode, _modeSegments) && mode != (int)_config.MovementMode)
        {
            _config.MovementMode = (AIMovementMode)mode;
            modified = true;
        }

        AIControls.DrawPresetStatus(_manager);

        M3Widgets.SectionLabel(Loc.Tr("Quick toggles"));
        var flow = new M3Flow();
        modified |= ToggleChip(ref flow, "##ai_pause", Loc.Tr("Pause movement"), FontAwesomeIcon.Pause, ref _config.ForbidMovement, nameof(AIConfig.ForbidMovement));
        modified |= ToggleChip(ref flow, "##ai_follow_target", Loc.Tr("Follow target"), FontAwesomeIcon.Crosshairs, ref _config.FollowTarget, nameof(AIConfig.FollowTarget), full);
        modified |= ToggleChip(ref flow, "##ai_mounted", Loc.Tr("Idle while mounted"), FontAwesomeIcon.Horse, ref _config.ForbidAIMovementMounted, nameof(AIConfig.ForbidAIMovementMounted));

        M3Widgets.SectionLabel(Loc.Tr("Positional"));
        var positional = (int)_config.DesiredPositional;
        if (M3Widgets.RowSegmented($"{AIControls.Label(nameof(AIConfig.DesiredPositional))}###ai_positional", ref positional, _positionalSegments, enabled: positionalsUsed) && positional != (int)_config.DesiredPositional)
        {
            _config.DesiredPositional = (Positional)positional;
            modified = true;
        }

        using (var card = M3ExpandableCard.Begin("ai_distances", Loc.Tr("Distances and timing"), ref _distancesExpanded, FontAwesomeIcon.RulerHorizontal))
        {
            if (card.Expanded)
            {
                var followTarget = full && _config.FollowTarget;
                modified |= Slider(nameof(AIConfig.MaxDistanceToTarget), ref _config.MaxDistanceToTarget, 30f, "%.1f y", 0.1f, followTarget);
                modified |= Slider(nameof(AIConfig.MinDistance), ref _config.MinDistance, 25f, "%.1f y", 0.1f, followTarget);
                modified |= Slider(nameof(AIConfig.MaxDistanceToSlot), ref _config.MaxDistanceToSlot, 30f, "%.1f y", 0.1f, full);
                modified |= Slider(nameof(AIConfig.PreferredDistance), ref _config.PreferredDistance, 3f, "%.1f y", 0.1f, true);
                var delay = (float)_config.MoveDelay;
                if (Slider(nameof(AIConfig.MoveDelay), ref delay, 2f, "%.2f s", 0.05f, true))
                {
                    _config.MoveDelay = delay;
                    modified = true;
                }
                modified |= M3Widgets.RowSwitch($"{AIControls.Label(nameof(AIConfig.DisableObstacleMaps))}###ai_obstacles", ref _config.DisableObstacleMaps);
            }
        }

        M3Text.Draw(NavigationText(), M3TextStyle.Faint);

        if (modified)
        {
            _config.Modified.Fire();
        }
    }

    private static bool ToggleChip(ref M3Flow flow, string id, string label, FontAwesomeIcon icon, ref bool value, string field, bool enabled = true)
    {
        flow.Next(M3Widgets.ChipWidth(label, icon));
        if (!M3Widgets.Chip(id, label, value, icon, AIControls.Tooltip(field), enabled: enabled))
        {
            return false;
        }

        value = !value;
        return true;
    }

    private static bool Slider(string field, ref float value, float max, string format, float step, bool enabled)
        => M3Widgets.RowDragFloat($"{AIControls.Label(field)}###ai_{field}", ref value, 0f, max, format, enabled: enabled, step: step);

    private void DrawClassic()
    {
        var full = _config.MovementMode == AIMovementMode.Full;
        var modified = false;

        var on = _manager.Beh != null;
        if (ImGui.Checkbox(Loc.Tr("Automovement"), ref on))
        {
            AIControls.SetEnabled(_manager, on);
        }
        ImGui.SameLine();
        ImGui.TextUnformatted(AIControls.Status(_manager).Text);

        ImGui.SetNextItemWidth(250f);
        modified |= AIControls.ClassicFollowCombo(AIControls.Label(nameof(AIConfig.FollowSlot)), _config, _manager.WorldState);
        ClassicHint(nameof(AIConfig.FollowSlot));

        ImGui.TextUnformatted(AIControls.Label(nameof(AIConfig.MovementMode)));
        ClassicHint(nameof(AIConfig.MovementMode));
        ImGui.SameLine();
        if (ImGui.RadioButton(Loc.Tr("Full"), full) && !full)
        {
            _config.MovementMode = AIMovementMode.Full;
            modified = true;
        }
        ImGui.SameLine();
        if (ImGui.RadioButton(Loc.Tr("Positional only"), !full) && full)
        {
            _config.MovementMode = AIMovementMode.PositionalOnly;
            modified = true;
        }

        ImGui.SetNextItemWidth(250f);
        AIControls.DrawPresetStatus(_manager);

        ImGui.Separator();
        modified |= ClassicCheckbox(Loc.Tr("Pause movement"), ref _config.ForbidMovement, nameof(AIConfig.ForbidMovement));
        ImGui.SameLine();
        using (ImRaii.Disabled(!full))
        {
            modified |= ClassicCheckbox(Loc.Tr("Follow target"), ref _config.FollowTarget, nameof(AIConfig.FollowTarget));
        }
        ImGui.SameLine();
        modified |= ClassicCheckbox(Loc.Tr("Idle while mounted"), ref _config.ForbidAIMovementMounted, nameof(AIConfig.ForbidAIMovementMounted));
        ImGui.SameLine();
        modified |= ClassicCheckbox(Loc.Tr("Don't load obstacle maps"), ref _config.DisableObstacleMaps, nameof(AIConfig.DisableObstacleMaps));

        ImGui.Separator();
        using (ImRaii.Disabled(full && !_config.FollowTarget))
        {
            ImGui.SetNextItemWidth(150f);
            var positional = (int)_config.DesiredPositional;
            if (ImGui.Combo(AIControls.Label(nameof(AIConfig.DesiredPositional)), ref positional, _positionals, _positionals.Length))
            {
                _config.DesiredPositional = (Positional)positional;
                modified = true;
            }
            ClassicHint(nameof(AIConfig.DesiredPositional));
            ImGui.SameLine();
        }

        if (ImGui.CollapsingHeader(Loc.Tr("Distances and timing")))
        {
            var followTarget = full && _config.FollowTarget;
            modified |= ClassicSlider(nameof(AIConfig.MaxDistanceToTarget), ref _config.MaxDistanceToTarget, 30f, "%.1f y", followTarget);
            modified |= ClassicSlider(nameof(AIConfig.MinDistance), ref _config.MinDistance, 25f, "%.1f y", followTarget);
            modified |= ClassicSlider(nameof(AIConfig.MaxDistanceToSlot), ref _config.MaxDistanceToSlot, 30f, "%.1f y", full);
            modified |= ClassicSlider(nameof(AIConfig.PreferredDistance), ref _config.PreferredDistance, 3f, "%.1f y", true);
            var delay = (float)_config.MoveDelay;
            if (ClassicSlider(nameof(AIConfig.MoveDelay), ref delay, 2f, "%.2f s", true))
            {
                _config.MoveDelay = delay;
                modified = true;
            }
        }

        ImGui.TextUnformatted(NavigationText());

        if (modified)
        {
            _config.Modified.Fire();
        }
    }

    private static bool ClassicCheckbox(string label, ref bool value, string field)
    {
        var changed = ImGui.Checkbox(label, ref value);
        ClassicHint(field);
        return changed;
    }

    private static bool ClassicSlider(string field, ref float value, float max, string format, bool enabled)
    {
        using var disabled = ImRaii.Disabled(!enabled);
        ImGui.SetNextItemWidth(200f);
        var changed = ImGui.SliderFloat(AIControls.Label(field), ref value, 0f, max, format);
        ClassicHint(field);
        return changed;
    }

    private static void ClassicHint(string field)
    {
        var tooltip = AIControls.Tooltip(field);
        if (tooltip.Length > 0 && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(tooltip);
        }
    }

    private string NavigationText()
    {
        if (_manager.Controller.NaviTargetPos is not { } destination)
        {
            return Loc.Tr("Not moving");
        }

        var player = _manager.WorldState.Party.Player();
        return player != null
            ? Loc.Tr("Moving to {0:F1}, {1:F1} ({2:F1} y away)", destination.X, destination.Z, (destination - player.Position).Length())
            : Loc.Tr("Moving to {0:F1}, {1:F1}", destination.X, destination.Z);
    }
}

using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using RebornMaterial;

namespace BossMod.AI;

internal static class AIControls
{
    private static readonly AIConfig _config = Service.Config.Get<AIConfig>();
    private static readonly ConfigTypeMetadata _metadata = GeneratedConfigMetadata.Get<AIConfig>();

    public static string Label(string field) => Loc.Tr(_metadata.FieldsByName[field].Display?.Label ?? field);

    public static string Tooltip(string field) => Loc.Tr(_metadata.FieldsByName[field].Display?.Tooltip ?? "");

    public static (string Text, M3Severity? Severity) Status(AIManager ai)
    {
        if (ai.Beh == null)
        {
            return (Loc.Tr("Off"), null);
        }

        if (_config.ForbidMovement)
        {
            return (Loc.Tr("On, movement paused"), M3Severity.Warning);
        }

        if (_config.MovementMode == AIMovementMode.PositionalOnly)
        {
            return (Loc.Tr("On, positional only"), M3Severity.Success);
        }

        if (ai.MasterSlot == PartyState.PlayerSlot)
        {
            return (Loc.Tr("On, following you"), M3Severity.Success);
        }

        var master = ai.WorldState.Party[ai.MasterSlot];
        return (master != null ? Loc.Tr("On, following {0} (slot {1})", master.Name, ai.MasterSlot + 1) : Loc.Tr("On"), M3Severity.Success);
    }

    public static string ShortStatus(AIManager ai)
        => ai.Beh == null ? Loc.Tr("Off") : _config.ForbidMovement ? Loc.Tr("Paused") : _config.MovementMode == AIMovementMode.PositionalOnly ? Loc.Tr("Positional") : Loc.Tr("On");

    public static void SetEnabled(AIManager ai, bool enabled)
    {
        ai.SetConfigEnabled(enabled);
        _config.Modified.Fire();
    }

    public static string SlotLabel(WorldState ws, int slot)
    {
        if (slot == PartyState.PlayerSlot)
        {
            return Loc.Tr("Slot {0}: You", slot + 1);
        }

        var name = ws.Party[slot]?.Name;
        return name == null ? Loc.Tr("Slot {0}: empty", slot + 1) : Loc.Tr("Slot {0}: {1}", slot + 1, name);
    }

    public static int FollowedSlot(AIConfig config)
        => AIManager.Instance is { Beh: not null } ai ? ai.MasterSlot : Math.Clamp(config.FollowSlot, 0, PartyState.MaxPartySize - 1);

    public static void SetFollowSlot(AIConfig config, int slot)
    {
        config.FollowSlot = slot;
        if (AIManager.Instance is { Beh: not null } ai)
        {
            ai.SwitchToFollow(slot);
        }
    }

    public static bool FollowRow(string label, string? supporting, AIConfig config, WorldState ws, bool enabled = true)
    {
        var slot = FollowedSlot(config);
        if (!M3Widgets.RowCombo($"{label}###ai_follow", ref slot, PartyState.MaxPartySize, i => SlotLabel(ws, i), supporting, enabled: enabled))
        {
            return false;
        }

        SetFollowSlot(config, slot);
        return true;
    }

    public static bool ClassicFollowCombo(string label, AIConfig config, WorldState ws)
    {
        var slot = FollowedSlot(config);
        if (!ImGui.BeginCombo($"{label}###ai_follow", SlotLabel(ws, slot)))
        {
            return false;
        }

        var changed = false;
        for (var i = 0; i < PartyState.MaxPartySize; ++i)
        {
            if (ImGui.Selectable(SlotLabel(ws, i), i == slot))
            {
                SetFollowSlot(config, i);
                changed = true;
            }
        }
        ImGui.EndCombo();
        return changed;
    }

    public static void EnabledRow(AIManager ai, bool showStatus)
    {
        var on = ai.Beh != null;
        var supporting = !showStatus ? null : on ? Status(ai).Text : Loc.Tr("Turn on to start following the selected party member. Also /bmrai on, or click the entry in the server info bar.");
        if (M3Widgets.RowSwitch($"{Loc.Tr("Automovement")}###ai_enabled", ref on, supporting))
        {
            SetEnabled(ai, on);
        }
    }

    public static void DrawPresetStatus(AIManager ai)
    {
        var manager = ai.Autorot;
        ImGui.TextUnformatted(Loc.Tr("Active autorotation presets"));
        var names = string.Join(" + ", manager.Presets.Select(p => p.Name));
        ImGui.TextUnformatted(manager.IsForceDisabled ? Loc.Tr("Force disabled") : names.Length > 0 ? names : Loc.Tr("None"));
    }


}

public sealed class AIFollowSlotRenderer : PropertyRenderer
{
    public override bool Draw(PropertyDisplayAttribute attrs, bool nested, ConfigNode node, object value, ConfigRoot root, UITree tree, WorldState ws)
    {
        var config = (AIConfig)node;
        if (M3.IsInitialized)
        {
            return AIControls.FollowRow(Loc.Tr(attrs.Label), attrs.Tooltip.Length > 0 ? Loc.Tr(attrs.Tooltip) : null, config, ws);
        }

        ConfigUI.DrawHelp(attrs.Tooltip, nested);
        return AIControls.ClassicFollowCombo(Loc.Tr(attrs.Label), config, ws);
    }
}

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.RebornUI;

internal sealed partial class SettingsWindow
{
    private static readonly (string, string)[] _availableAICommands = AI.AIManager.Commands;

    private static readonly (string, string)[] _autorotationCommands =
    [
        ( "ar clear", Loc.Tr("Clear all active presets; use the encounter plan when available") ),
        ( "ar disable", Loc.Tr("Force disable autorotation; no actions will be executed automatically even if plan is active.") ),
        ( "ar set Preset", Loc.Tr("Start executing specified preset.") ),
        ( "ar toggle", Loc.Tr("Force disable autorotation if not already; otherwise clear overrides.") ),
        ( "ar toggle Preset", Loc.Tr("Toggle the specified preset while preserving the other active presets") ),
        ( "ar ui", Loc.Tr("Toggle autorotation ui.") ),
    ];

    private static readonly (string, string)[] _availableOtherCommands =
    [
        ( "", Loc.Tr("Opens this window.") ),
        ( "restorerotation", Loc.Tr("Toggle restore character orientation after action use setting.") ),
        ( "resetcolors", Loc.Tr("Resets all colors to their default values.") ),
        ( "d", Loc.Tr("Opens the debug menu.") ),
        ( "r", Loc.Tr("Opens the replay menu.") ),
        ( "r on/off", Loc.Tr("Starts/stops recording a replay.") ),
        ( "gc", Loc.Tr("Triggers the garbage collection.") ),
        ( "radar", Loc.Tr("Toggles radar display.") ),
        ( "radar on/off", Loc.Tr("Sets radar display to on or off.") ),
        ( "radar reset", Loc.Tr("Moves the radar window back to the middle of the screen.") ),
        ( "cfg", Loc.Tr("Lists all configs; /bmr cfg <config> <field> <value> changes a setting.") )
    ];

    private static void DrawCommands()
    {
        DrawCommandCard("cmd_general", Loc.Tr("General"), FontAwesomeIcon.Terminal, "/bmr", _availableOtherCommands, 0);
        DrawCommandCard("cmd_ai", Loc.Tr("AI"), FontAwesomeIcon.Robot, "/bmrai", _availableAICommands, 1);
        DrawCommandCard("cmd_ar", Loc.Tr("Autorotation"), FontAwesomeIcon.Bolt, "/bmr", _autorotationCommands, 2);
    }

    private static void DrawCommandCard(string id, string title, FontAwesomeIcon icon, string prefix, (string, string)[] commands, int index)
    {
        using var card = M3Card.Begin(id, title, icon, M3.AccentFor(index), subtitle: Loc.Tr("Start with {0}", prefix));
        using var scope = ImRaii.PushId(id);
        var button = M3Widgets.IconButtonSize;
        foreach (var (args, description) in commands)
        {
            var command = args.Length > 0 ? $"{prefix} {args}" : prefix;
            var row = M3SettingRow.Begin(command, Loc.Tr(description), new(button, button), M3.Scheme.Primary);
            ImGui.SetCursorScreenPos(row.ControlPosition);
            _ = M3Widgets.CopyIconButton($"##{command}", command, snackbar: Loc.Tr("Copied {0}", command));
            M3SettingRow.End(row);
        }
    }
}

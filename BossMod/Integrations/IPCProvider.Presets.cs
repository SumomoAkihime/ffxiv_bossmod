using BossMod.Autorotation.MiscAI;
using BossMod.AI;
using BossMod.Autorotation;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BossMod;

sealed partial class IPCProvider
{
    private void RegisterPresets(PlanManager autorotation, AIManager ai)
    {
        IEnumerable<Type> activeAutorotModules(bool includeMultibox) => ai.ActivePresets
            .Where(p => includeMultibox || p.Name != "VBM Multibox")
            .SelectMany(p => p.Modules)
            .Select(m => m.Type);
        Register("Rotation.IsAutorotationActive", () => activeAutorotModules(true).Any(t => t.Namespace != "BossMod.Autorotation.MiscAI"));
        Register("Rotation.IsAutoTargetActive", () => activeAutorotModules(false).Any(t => t == typeof(Autorotation.MiscAI.AutoTarget)));

        var tweaksConfig = Service.Config.Get<ActionTweaksConfig>();
        Register("Rotation.ActionTweaks.IsManualQueueEnabled", () => tweaksConfig.UseManualQueue2);
        Register("Rotation.ActionTweaks.IsSmartTargetingEnabled", () => tweaksConfig.UseManualQueue2 && tweaksConfig.SmartTargeting);

        // Legacy AI only controls movement here. Preset-based targeting is reported above.
        Register("AI.IsAutoTargetEnabled", () => false);

        // AutoDuty may call SetRange for both presets immediately before creating one of them.
        // Only accept numeric target ranges for those two resources, within the same frame.
        var pendingRanges = new Dictionary<string, (uint Frame, Preset.ModuleSetting Setting)>();
        ai.PresetDeactivated += ProximityRange.EndSession;
        _disposeActions += () =>
        {
            ai.PresetDeactivated -= ProximityRange.EndSession;
            pendingRanges.Clear();
            foreach (var preset in ai.Presets.AllPresets)
                ProximityRange.EndSession(preset);
        };

        Register("Presets.ListAll", () => ai.Presets.AllPresets.Select(p => p.Name).ToList());
        Register("Presets.Get", (string name) =>
        {
            var preset = ai.Presets.FindPresetByName(name);
            return preset != null ? JsonSerializer.Serialize(preset, _jsonOptions) : null;
        });
        Register("Presets.Create", (string presetSerialized, bool overwrite) =>
        {
            if (ai.Presets.ReadOnly)
                return false;
            var node = JsonNode.Parse(presetSerialized, documentOptions: new JsonDocumentOptions() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (node == null)
            {
                return false;
            }

            // preset converter operates on array of presets; plan converter doesn't but expects an `Encounter` key in the object
            node = new JsonArray(node);

            var version = 0;
            var finfo = new FileInfo("<in-memory preset>");

            foreach (var conv in PlanPresetConverter.PresetSchema.Converters)
            {
                node = conv(node, version, finfo);
            }

            var p = node.AsArray()[0].Deserialize<Preset>(_jsonOptions);
            if (p == null || p.IncompleteImport)
            {
                return false;
            }

            var index = ai.Presets.UserPresets.FindIndex(x => x.Name == p.Name);
            if (index >= 0 && !overwrite)
            {
                return false;
            }

            if (pendingRanges.Remove(p.Name, out var pending) && index < 0 && pending.Frame == ai.WorldState.Frame.Index)
                p.Modules.Find(m => m.Type == typeof(StayCloseToTarget))?.TransientSettings.Add(pending.Setting);
            ai.Presets.Modify(index, p);
            return true;
        });
        Register("Presets.Delete", (string name) =>
        {
            if (ai.Presets.ReadOnly)
                return false;
            pendingRanges.Remove(name);
            var index = ai.Presets.UserPresets.FindIndex(x => x.Name == name);
            if (index < 0)
            {
                return false;
            }

            ai.Presets.Modify(index, null);
            return true;
        });

        Register("Presets.GetActive", () => ai.ActivePresets.Count == 1 ? ai.ActivePresets[0].Name : null);
        Register("Presets.SetActive", (string name) =>
        {
            var preset = ai.Presets.FindPresetByName(name);
            if (preset == null)
            {
                return false;
            }

            ai.Activate(preset, exclusive: true);
            return true;
        });
        Register("Presets.ClearActive", () =>
        {
            pendingRanges.Clear();
            if (ai.ActivePresets.Count == 0 && !ai.IsForceDisabled)
            {
                return false;
            }

            ai.Clear();
            return true;
        });
        Register("Presets.GetForceDisabled", () => ai.IsForceDisabled);
        Register("Presets.SetForceDisabled", () =>
        {
            pendingRanges.Clear();
            if (ai.IsForceDisabled)
            {
                return false;
            }

            ai.SetForceDisabled();
            return true;
        });
        Register("Presets.Activate", (string name) =>
        {
            var preset = ai.Presets.FindPresetByName(name);
            if (preset == null || ai.ActivePresets.Contains(preset))
                return false;
            ai.Activate(preset);
            return true;
        });
        Register("Presets.Deactivate", (string name) =>
        {
            var preset = ai.Presets.FindPresetByName(name);
            if (preset == null || !ai.ActivePresets.Contains(preset))
                return false;
            ai.Deactivate(preset);
            return true;
        });

        Register("Presets.GetActiveList", () => ai.ActivePresets.Select(p => p.Name).ToList());
        Register("Presets.SetActiveList", (List<string> names) =>
        {
            List<Preset> presets = [];
            foreach (var name in names)
            {
                var p = ai.Presets.FindPresetByName(name);
                if (p == null || p.IncompleteImport)
                {
                    Service.Log($"Presets.SetActiveList: input contained unrecognized preset name {name} - giving up");
                    return false;
                }
                if (!presets.Contains(p))
                    presets.Add(p);
            }

            if (presets.Count == 0)
                pendingRanges.Clear();
            ai.ReplacePresets(presets);
            return true;
        });

        bool addTransientStrategy(string presetName, string moduleTypeName, string trackName, string value, StrategyTarget target = StrategyTarget.Automatic, int targetParam = 0)
        {
            var mt = RotationModuleRegistry.FindType(moduleTypeName);
            if (mt == null || !RotationModuleRegistry.Modules.TryGetValue(mt, out var md))
            {
                return false;
            }

            var iTrack = md.Definition.Configs.FindIndex(td => td.InternalName == trackName);
            if (iTrack < 0)
            {
                return false;
            }

            StrategyValue tempValue;

            switch (md.Definition.Configs[iTrack])
            {
                case StrategyConfigTrack tr:
                    var iOpt = tr.Options.FindIndex(od => od.InternalName == value);
                    if (iOpt < 0 && ProximityRange.IsModule(mt) && trackName == "range")
                        iOpt = ProximityRange.Parse(value);
                    if (iOpt < 0)
                    {
                        return false;
                    }

                    tempValue = new StrategyValueTrack() { Option = iOpt, Target = target, TargetParam = targetParam };
                    break;
                case StrategyConfigFloat sc:
                    tempValue = new StrategyValueFloat() { Value = Math.Clamp(float.Parse(value), sc.MinValue, sc.MaxValue) };
                    break;
                case StrategyConfigInt si:
                    tempValue = new StrategyValueInt() { Value = Math.Clamp(long.Parse(value), si.MinValue, si.MaxValue) };
                    break;
                case var x:
                    throw new ArgumentException($"unhandled config type {x.GetType()}");
            }

            var setting = new Preset.ModuleSetting(default, iTrack, tempValue);
            var preset = ai.Presets.FindPresetByName(presetName);
            if (preset == null)
            {
                if (presetName is not ("AutoDuty" or "AutoDuty Passive") || mt != typeof(StayCloseToTarget)
                    || target != StrategyTarget.Automatic || tempValue is not StrategyValueTrack { Option: > 0 and < ProximityRange.OnHitbox })
                    return false;
                pendingRanges[presetName] = (ai.WorldState.Frame.Index, setting);
                return true;
            }
            var ms = preset.Modules.Find(m => m.Type == mt);
            if (ms == null)
                return false;

            var index = ms.TransientSettings.FindIndex(s => s.Track == iTrack);
            if (index < 0)
                ms.TransientSettings.Add(setting);
            else if (ms.TransientSettings[index] == setting)
                return true;
            else
                ms.TransientSettings[index] = setting;

            if (ProximityRange.IsModule(mt) || mt == typeof(NormalMovement))
                ai.InvalidateMovementGoals(preset, ProximityRange.IsModule(mt));
            return true;
        }
        Register("Presets.AddTransientStrategy", (string presetName, string moduleTypeName, string trackName, string value) => addTransientStrategy(presetName, moduleTypeName, trackName, value));
        Register("Presets.AddTransientStrategyTargetEnemyOID", (string presetName, string moduleTypeName, string trackName, string value, int oid) => addTransientStrategy(presetName, moduleTypeName, trackName, value, StrategyTarget.EnemyByOID, oid));

        Register("Presets.ClearTransientStrategy", (string presetName, string moduleTypeName, string trackName) =>
        {
            var mt = RotationModuleRegistry.FindType(moduleTypeName);
            if (mt == null || !RotationModuleRegistry.Modules.TryGetValue(mt, out var md))
            {
                return false;
            }

            var iTrack = md.Definition.Configs.FindIndex(td => td.InternalName == trackName);
            if (iTrack < 0)
            {
                return false;
            }

            var preset = ai.Presets.FindPresetByName(presetName);
            if (preset == null)
                return mt == typeof(StayCloseToTarget) && pendingRanges.Remove(presetName);
            var ms = preset.Modules.Find(m => m.Type == mt);
            if (ms == null)
                return false;

            var index = ms.TransientSettings.FindIndex(s => s.Track == iTrack);
            if (index < 0)
            {
                return false;
            }

            ms.TransientSettings.RemoveAt(index);
            if (ProximityRange.IsModule(mt) || mt == typeof(NormalMovement))
                ai.InvalidateMovementGoals(preset, ProximityRange.IsModule(mt));
            return true;
        });
        Register("Presets.ClearTransientModuleStrategies", (string presetName, string moduleTypeName) =>
        {
            var mt = RotationModuleRegistry.FindType(moduleTypeName);
            if (mt == null || !RotationModuleRegistry.Modules.TryGetValue(mt, out var md))
            {
                return false;
            }

            var preset = ai.Presets.FindPresetByName(presetName);
            if (preset == null)
                return mt == typeof(StayCloseToTarget) && pendingRanges.Remove(presetName);
            var ms = preset.Modules.Find(m => m.Type == mt);
            if (ms == null)
                return false;

            if ((ProximityRange.IsModule(mt) || mt == typeof(NormalMovement)) && ms.TransientSettings.Count > 0)
                ai.InvalidateMovementGoals(preset, ProximityRange.IsModule(mt));
            ms.TransientSettings.Clear();
            return true;
        });
        Register("Presets.ClearTransientPresetStrategies", (string presetName) =>
        {
            var preset = ai.Presets.FindPresetByName(presetName);
            if (preset == null)
                return pendingRanges.Remove(presetName);

            if (preset.Modules.Any(m => (ProximityRange.IsModule(m.Type) || m.Type == typeof(NormalMovement)) && m.TransientSettings.Count > 0))
                ai.InvalidateMovementGoals(preset, !preset.Modules.Any(m => m.Type == typeof(NormalMovement) && m.TransientSettings.Count > 0));
            foreach (var ms in preset.Modules)
                ms.TransientSettings.Clear();

            return true;
        });

        // Legacy AI selection must not replace the active job presets.
        Register("AI.SetPreset", (string name) => { });
        Register("AI.GetPreset", () => string.Empty);
    }
}

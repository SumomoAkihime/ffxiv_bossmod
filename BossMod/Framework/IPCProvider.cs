using BossMod.AI;
using BossMod.Autorotation;
using BossMod.Autorotation.MiscAI;
using BossMod.Pathfinding;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BossMod;

sealed class IPCProvider : IDisposable
{
    private static readonly JsonSerializerOptions _jsonOptions = Serialization.BuildSerializationOptions();
    private Action? _disposeActions;
    private readonly object _configurationGate = new();
    private bool _disposed;

    public IPCProvider(BossModuleManager bossmod, AIHints hints, RotationModuleManager autorotation, ActionManagerEx amex, MovementOverride movement, AIManager ai, ObstacleMapManager obstacles)
    {
        Register("HasModuleByDataId", (uint dataId) => BossModuleRegistry.FindByOID(dataId) != null);

        // Timeline IPC endpoints for external plugin integration (e.g. RotationSolverReborn)
        Register("HasActiveModule", () => bossmod.ActiveModule?.StateMachine.ActiveState != null);
        Register("ActiveModuleName", () => bossmod.ActiveModule?.PrimaryActor.Name.ToString());
        Register("ActiveModuleType", () => bossmod.ActiveModule?.GetType().FullName);

        Register("Crucible.PreferredKinships", CruciblePreferredKinships.Json);

        // Debug endpoint: walks the state machine and reports what it finds
        Register("Debug.TimelineWalk", () =>
        {
            var module = bossmod.ActiveModule;
            if (module == null)
            {
                return "No active module";
            }

            var sm = module.StateMachine;
            if (sm.ActiveState == null)
            {
                return "ActiveState is null";
            }

            var sb = new StringBuilder();
            sb.Append($"Phase={sm.ActivePhaseIndex} State={sm.ActiveState.ID:X}({sm.ActiveState.Name}) Dur={sm.ActiveState.Duration:F1}s Hint={sm.ActiveState.EndHint}");
            var count = 0;
            var next = sm.ActiveState;
            var foundRW = false;
            var foundTB = false;
            while (next != null && count < 20)
            {
                if (!foundRW && next.EndHint.HasFlag(StateMachine.StateHint.Raidwide))
                {
                    foundRW = true;
                    sb.Append($" | RW@{next.ID:X}({next.Name})");
                }
                if (!foundTB && next.EndHint.HasFlag(StateMachine.StateHint.Tankbuster))
                {
                    foundTB = true;
                    sb.Append($" | TB@{next.ID:X}({next.Name})");
                }
                next = next.NextStates?.Length == 1 ? next.NextStates[0] : null;
                count++;
            }
            if (!foundRW)
            {
                sb.Append(" | RW=NONE");
            }

            if (!foundTB)
            {
                sb.Append(" | TB=NONE");
            }

            if (next == null && count < 20)
            {
                sb.Append($" | Chain ended at {count} states");
            }

            if (count >= 20)
            {
                sb.Append(" | Walked 20+ states");
            }

            return sb.ToString();
        });

        Register("Timeline.NextRaidwideIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.Raidwide);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Timeline.NextTankbusterIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.Tankbuster);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Timeline.NextKnockbackIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.Knockback);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Timeline.NextDowntimeIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.DowntimeStart);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Timeline.NextDowntimeEndIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.DowntimeEnd);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Timeline.NextVulnerableIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.VulnerableStart);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Timeline.NextVulnerableEndIn", () =>
        {
            var module = bossmod.ActiveModule;
            if (module?.StateMachine.ActiveState == null)
            {
                return float.MaxValue;
            }

            var next = module.StateMachine.NextTransitionWithFlag(StateMachine.StateHint.VulnerableEnd);
            return next == DateTime.MaxValue ? float.MaxValue : (float)(next - DateTime.Now).TotalSeconds;
        });

        Register("Hints.NextDamageIn", () =>
        {
            var predicted = hints.PredictedDamage;
            return predicted.Count == 0 ? float.MaxValue : (float)(predicted[0].Activation - DateTime.Now).TotalSeconds;
        });

        Register("Hints.NextDamageType", () =>
        {
            var predicted = hints.PredictedDamage;
            return predicted.Count == 0 ? 0 : (int)predicted[0].Type;
        });

        // --- Custom OmniDuty Endpoints ---
        Register("Movement.IsMoving", () => hints.ForcedMovement != null || hints.HoldCasts);
        Register("Movement.IsMoveRequested", () => movement.IsMoveRequested());
        Register("Hints.MaxCastTime", () => hints.MaxCastTime);
        Register("Hints.ForceCancelCast", () => hints.ForceCancelCast);
        Register("Hints.ForbiddenZonesCount", () => hints.ForbiddenZones.Count);
        Register("Hints.ForbiddenZonesNextActivation", () => hints.ForbiddenZones.Count == 0 ? float.MaxValue : (float)(hints.ForbiddenZones[0].activation - DateTime.Now).TotalSeconds);
        Register("Hints.ArenaCenter", () => new Vector2(hints.PathfindMapCenter.X, hints.PathfindMapCenter.Z));
        Register("Hints.ArenaRadius", () => hints.PathfindMapBounds.Radius);
        Register("Hints.PredictedDamagePlayers", () => hints.PredictedDamage.Count == 0 ? 0ul : hints.PredictedDamage[0].Players.Raw);
        Register("Hints.ForbiddenDirectionsCount", () => hints.ForbiddenDirections.Count);
        Register("Hints.ShouldCleansePlayers", () => hints.ShouldCleanse.Raw);
        Register("Hints.InteractWithTargetOID", () => hints.InteractWithTarget?.InstanceID ?? 0ul);
        Register("Hints.RecommendedPositional", () => (int)hints.RecommendedPositional.Pos);
        Register("AI.PauseMovement", (bool pause) => Service.Config.Get<AIConfig>().ForbidMovement = pause);
        Vector3? navigationTarget()
        {
            if (autorotation.MovementModuleActive)
            {
                // Report the selected module's movement, including an explicit stop.
                return hints.ForcedMovement is { } direction && bossmod.WorldState.Party.Player() is { } player
                    ? new Vector3(player.Position.X + direction.X, 0, player.Position.Z + direction.Z) : null;
            }
            var pos = ai.Controller.NaviTargetPos;
            return pos.HasValue ? new Vector3(pos.Value.X, 0, pos.Value.Z) : null;
        }
        Register("AI.NaviTargetPos", navigationTarget);
        Register("AI.IsNavigating", () => navigationTarget() != null);
        Register("AI.PlayerSpeed", () => ai.WorldState.Client.MoveSpeed);
        // ---------------------------------

        // Type-specific damage prediction endpoints — search ALL entries for the first matching type
        Register("Hints.NextRaidwideDamageIn", () =>
        {
            var predicted = hints.PredictedDamage;
            var now = DateTime.Now;
            for (var i = 0; i < predicted.Count; ++i)
            {
                if (predicted[i].Type == AIHints.PredictedDamageType.Raidwide)
                {
                    return (float)(predicted[i].Activation - now).TotalSeconds;
                }
            }
            return float.MaxValue;
        });

        Register("Hints.NextTankbusterDamageIn", () =>
        {
            var predicted = hints.PredictedDamage;
            var now = DateTime.Now;
            for (var i = 0; i < predicted.Count; ++i)
            {
                if (predicted[i].Type == AIHints.PredictedDamageType.Tankbuster)
                {
                    return (float)(predicted[i].Activation - now).TotalSeconds;
                }
            }
            return float.MaxValue;
        });

        Register("Hints.SpecialModeIn", () =>
        {
            return hints.ImminentSpecialMode == default
                ? float.MaxValue
                : (float)(hints.ImminentSpecialMode.activation - DateTime.Now).TotalSeconds;
        });

        Register("Hints.SpecialModeType", () =>
        {
            return hints.ImminentSpecialMode == default ? 0 : (int)hints.ImminentSpecialMode.mode;
        });

        // Returns true if the destination position is safe (within arena bounds, not in a forbidden zone or temporary obstacle).
        // 'from' is the player's current world position (XZ used); 'to' is the intended destination (XZ used).
        // Use this to validate movement-ability targets before executing them.
        Register("Hints.IsPositionSafe", (Vector3 to) =>
        {
            var player = bossmod.WorldState.Party.Player();
            return player != null && !ActionDefinitions.IsDashDangerous(player.Position, new WPos(to.X, to.Z), hints);
        });

        // Same as Hints.IsPositionSafe but with an explicit source position, useful when the dash origin differs from the player's current position.
        Register("Hints.IsDashSafe", (Vector3 from, Vector3 to) =>
            !ActionDefinitions.IsDashDangerous(new WPos(from.X, from.Z), new WPos(to.X, to.Z), hints));

        // Returns true if dashing forward (or backward) by 'range' yalms from the player's current position/rotation is safe.
        // Mirrors DashFixedDistanceCheck: dest = playerPos + playerRotation * range (negated when backwards=true).
        Register("Hints.IsFixedDashSafe", (float range, bool backwards) =>
        {
            var player = bossmod.WorldState.Party.Player();
            if (player == null)
            {
                return false;
            }

            var dest = player.Position + player.Rotation.ToDirection() * range * (backwards ? -1f : 1f);
            return !ActionDefinitions.IsDashDangerous(player.Position, dest, hints);
        });

        // Returns true if backdashing 'range' yalms directly away from 'enemyPos' is safe.
        // Mirrors BackdashCheck: dir = normalize(playerPos - enemyPos), dest = playerPos + dir * range.
        Register("Hints.IsBackdashSafe", (Vector3 enemyPos, float range) =>
        {
            var player = bossmod.WorldState.Party.Player();
            if (player == null)
            {
                return false;
            }

            var dir = (player.Position - new WPos(enemyPos.X, enemyPos.Z)).Normalized();
            var dest = player.Position + dir * range;
            return !ActionDefinitions.IsDashDangerous(player.Position, dest, hints);
        });

        Register("Configuration", (IReadOnlyList<string> args, bool save) => Service.Config.ConsoleCommand(args.ToArray(), save));
        Register("Configuration.SetTransient", (IReadOnlyList<string> args) =>
        {
            var values = args.ToArray();
            lock (_configurationGate)
                return _disposed ? new List<string> { "BossMod 配置接口已关闭" } : Service.Config.SetTransient(values);
        });
        Register("Configuration.ClearTransient", () =>
        {
            lock (_configurationGate)
                return _disposed ? 0 : Service.Config.ClearTransient();
        });

        var lastModified = DateTime.Now;
        var configModified = Service.Config.Modified.Subscribe(() => lastModified = DateTime.Now);
        _disposeActions += configModified.Dispose;
        Register("Configuration.LastModified", () => lastModified);

        Register("Configuration.DisableModule", (string name, bool disable) =>
        {
            var disabledModules = Service.Config.Get<BossModuleConfig>().DisabledModules;

            if (!disable)
                return disabledModules.Remove(name);

            if (!disabledModules.Contains(name))
            {
                disabledModules.Add(name);
                return true;
            }

            return false;
        });

        Register("Rotation.ActionQueue.HasEntries", () =>
        {
            var entries = CollectionsMarshal.AsSpan(autorotation.Hints.ActionsToExecute.Entries);
            var len = entries.Length;
            for (var i = 0; i < len; ++i)
            {
                ref readonly var e = ref entries[i];
                if (!e.Manual)
                {
                    return true;
                }
            }
            return false;
        });

        IEnumerable<Type> activeAutorotModules(bool includeMultibox) => autorotation.Presets
            .Where(p => includeMultibox || p.Name != "VBM Multibox")
            .SelectMany(p => p.Modules)
            .Select(m => m.Type);
        Register("Rotation.IsAutorotationActive", () => activeAutorotModules(true).Any(t => t.Namespace != "BossMod.Autorotation.MiscAI"));
        Register("Rotation.IsAutoTargetActive", () => activeAutorotModules(false).Any(t => t == typeof(Autorotation.MiscAI.AutoTarget)));

        var tweaksConfig = Service.Config.Get<ActionTweaksConfig>();
        Register("Rotation.ActionTweaks.IsManualQueueEnabled", () => tweaksConfig.UseManualQueue);
        Register("Rotation.ActionTweaks.IsSmartTargetingEnabled", () => tweaksConfig.UseManualQueue && tweaksConfig.SmartTargets);

        // Legacy AI only controls movement here. Preset-based targeting is reported above.
        Register("AI.IsAutoTargetEnabled", () => false);

        static void endProximitySession(Preset preset)
        {
            foreach (var module in preset.Modules)
                if (ProximityRange.IsModule(module.Type))
                    module.TransientSettings.Clear();
        }

        // AutoDuty may call SetRange for both presets immediately before creating one of them.
        // Only accept numeric target ranges for those two resources, within the same frame.
        var pendingRanges = new Dictionary<string, (uint Frame, Preset.ModuleSetting Setting)>();
        autorotation.PresetDeactivated += endProximitySession;
        _disposeActions += () =>
        {
            autorotation.PresetDeactivated -= endProximitySession;
            pendingRanges.Clear();
            foreach (var preset in autorotation.Database.Presets.AllPresets)
                endProximitySession(preset);
        };

        Register("Presets.ListAll", () => autorotation.Database.Presets.AllPresets.Select(p => p.Name).ToList());
        Register("Presets.Get", (string name) =>
        {
            var preset = autorotation.Database.Presets.FindPresetByName(name);
            return preset != null ? JsonSerializer.Serialize(preset, _jsonOptions) : null;
        });
        Register("Presets.Create", (string presetSerialized, bool overwrite) =>
        {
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
            if (p == null)
            {
                return false;
            }

            var index = autorotation.Database.Presets.UserPresets.FindIndex(x => x.Name == p.Name);
            if (index >= 0 && !overwrite)
            {
                return false;
            }

            if (pendingRanges.Remove(p.Name, out var pending) && index < 0 && pending.Frame == autorotation.WorldState.Frame.Index)
                p.Modules.Find(m => m.Type == typeof(StayCloseToTarget))?.TransientSettings.Add(pending.Setting);
            autorotation.Database.Presets.Modify(index, p);
            return true;
        });
        Register("Presets.Delete", (string name) =>
        {
            pendingRanges.Remove(name);
            var index = autorotation.Database.Presets.UserPresets.FindIndex(x => x.Name == name);
            if (index < 0)
            {
                return false;
            }

            autorotation.Database.Presets.Modify(index, null);
            return true;
        });

        Register("Presets.GetActive", () => autorotation.Presets.Count == 1 ? autorotation.Presets[0].Name : null);
        Register("Presets.SetActive", (string name) =>
        {
            var preset = autorotation.Database.Presets.FindPresetByName(name);
            if (preset == null)
            {
                return false;
            }

            autorotation.Activate(preset, exclusive: true);
            return true;
        });
        Register("Presets.ClearActive", () =>
        {
            pendingRanges.Clear();
            if (autorotation.Presets.Count == 0)
            {
                return false;
            }

            autorotation.Clear();
            return true;
        });
        Register("Presets.GetForceDisabled", () => autorotation.IsForceDisabled);
        Register("Presets.SetForceDisabled", () =>
        {
            pendingRanges.Clear();
            if (autorotation.IsForceDisabled)
            {
                return false;
            }

            autorotation.SetForceDisabled();
            return true;
        });
        Register("Presets.Activate", (string name) =>
        {
            var preset = autorotation.Database.Presets.FindPresetByName(name);
            if (preset == null || autorotation.Presets.Contains(preset))
                return false;
            autorotation.Activate(preset);
            return true;
        });
        Register("Presets.Deactivate", (string name) =>
        {
            var preset = autorotation.Database.Presets.FindPresetByName(name);
            if (preset == null || !autorotation.Presets.Contains(preset))
                return false;
            autorotation.Deactivate(preset);
            return true;
        });

        Register("Presets.GetActiveList", () => autorotation.Presets.Select(p => p.Name).ToList());
        Register("Presets.SetActiveList", (List<string> names) =>
        {
            List<Preset> presets = [];
            foreach (var name in names)
            {
                var p = autorotation.Database.Presets.FindPresetByName(name);
                if (p == null)
                {
                    Service.Log($"Presets.SetActiveList: input contained unrecognized preset name {name} - giving up");
                    return false;
                }
                if (!presets.Contains(p))
                    presets.Add(p);
            }

            if (presets.Count == 0)
                pendingRanges.Clear();
            autorotation.ReplacePresets(presets);
            return true;
        });

        bool addTransientStrategy(string presetName, string moduleTypeName, string trackName, string value, StrategyTarget target = StrategyTarget.Automatic, int targetParam = 0)
        {
            var mt = Type.GetType(moduleTypeName) ?? typeof(IPCProvider).Assembly.GetType(moduleTypeName);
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
            var preset = autorotation.Database.Presets.FindPresetByName(presetName);
            if (preset == null)
            {
                if (presetName is not ("AutoDuty" or "AutoDuty Passive") || mt != typeof(StayCloseToTarget)
                    || target != StrategyTarget.Automatic || tempValue is not StrategyValueTrack { Option: > 0 and < ProximityRange.OnHitbox })
                    return false;
                pendingRanges[presetName] = (autorotation.WorldState.Frame.Index, setting);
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

            if (ProximityRange.IsModule(mt))
                autorotation.InvalidateMovementGoals(preset);
            return true;
        }
        Register("Presets.AddTransientStrategy", (string presetName, string moduleTypeName, string trackName, string value) => addTransientStrategy(presetName, moduleTypeName, trackName, value));
        Register("Presets.AddTransientStrategyTargetEnemyOID", (string presetName, string moduleTypeName, string trackName, string value, int oid) => addTransientStrategy(presetName, moduleTypeName, trackName, value, StrategyTarget.EnemyByOID, oid));

        Register("Presets.ClearTransientStrategy", (string presetName, string moduleTypeName, string trackName) =>
        {
            var mt = Type.GetType(moduleTypeName) ?? typeof(IPCProvider).Assembly.GetType(moduleTypeName);
            if (mt == null || !RotationModuleRegistry.Modules.TryGetValue(mt, out var md))
            {
                return false;
            }

            var iTrack = md.Definition.Configs.FindIndex(td => td.InternalName == trackName);
            if (iTrack < 0)
            {
                return false;
            }

            var preset = autorotation.Database.Presets.FindPresetByName(presetName);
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
            if (ProximityRange.IsModule(mt))
                autorotation.InvalidateMovementGoals(preset);
            return true;
        });
        Register("Presets.ClearTransientModuleStrategies", (string presetName, string moduleTypeName) =>
        {
            var mt = Type.GetType(moduleTypeName) ?? typeof(IPCProvider).Assembly.GetType(moduleTypeName);
            if (mt == null || !RotationModuleRegistry.Modules.TryGetValue(mt, out var md))
            {
                return false;
            }

            var preset = autorotation.Database.Presets.FindPresetByName(presetName);
            if (preset == null)
                return mt == typeof(StayCloseToTarget) && pendingRanges.Remove(presetName);
            var ms = preset.Modules.Find(m => m.Type == mt);
            if (ms == null)
                return false;

            if (ProximityRange.IsModule(mt) && ms.TransientSettings.Count > 0)
                autorotation.InvalidateMovementGoals(preset);
            ms.TransientSettings.Clear();
            return true;
        });
        Register("Presets.ClearTransientPresetStrategies", (string presetName) =>
        {
            var preset = autorotation.Database.Presets.FindPresetByName(presetName);
            if (preset == null)
                return pendingRanges.Remove(presetName);

            if (preset.Modules.Any(m => ProximityRange.IsModule(m.Type) && m.TransientSettings.Count > 0))
                autorotation.InvalidateMovementGoals(preset);
            foreach (var ms in preset.Modules)
                ms.TransientSettings.Clear();

            return true;
        });

        Register("AI.SetPreset", (string name) =>
        {
            Preset? found = null;
            foreach (var p in autorotation.Database.Presets.AllPresets)
            {
                if (p.Name.Trim().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) { found = p; break; }
            }

            ai.SetAIPreset(found);
        });
        Register("AI.GetPreset", () => ai.GetAIPreset);

        Register("ObstacleMap.Generate", (Vector3 centerWorld, float radius, bool writeToFile) => obstacles.GenerateMap(centerWorld, radius, writeToFile));
        Register("ObstacleMap.GetGenerationStatus", () => obstacles.GenerationStatus);
        Register("ObstacleMap.HasTempMap", obstacles.HasTempMap);
        Register("ObstacleMap.ClearTempMap", obstacles.ClearTempMap);
        Register("ObstacleMap.EvaluateTempMapQuality", obstacles.EvaluateTempMapQuality);

        Register("Plan.GetUpcomingActions", (float lookAheadSeconds) =>
        {
            var planner = autorotation.Planner;
            if (planner == null)
                return "[]";

            var actions = planner.GetUpcomingPlannedActions(bossmod.WorldState, autorotation.PlayerSlot, lookAheadSeconds);
            return JsonSerializer.Serialize(actions);
        });

        var plannedActionsChangedProvider = Service.PluginInterface.GetIpcProvider<object>("BossMod.Plan.ActionsChanged");
        void OnPlannedActionsChanged() => plannedActionsChangedProvider.SendMessage();
        autorotation.PlannedActionsChanged += OnPlannedActionsChanged;
        _disposeActions += () => autorotation.PlannedActionsChanged -= OnPlannedActionsChanged;
    }

    public void Dispose()
    {
        lock (_configurationGate)
        {
            if (_disposed)
                return;
            _disposed = true;
            try { _disposeActions?.Invoke(); }
            finally
            {
                _disposeActions = null;
                Service.Config.ClearTransient();
            }
        }
    }

    private void Register<TRet>(string name, Func<TRet> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<TRet>("BossMod." + name);
        p.RegisterFunc(func);
        _disposeActions += p.UnregisterFunc;
    }

    private void Register<T1, TRet>(string name, Func<T1, TRet> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<T1, TRet>("BossMod." + name);
        p.RegisterFunc(func);
        _disposeActions += p.UnregisterFunc;
    }

    private void Register<T1, T2, TRet>(string name, Func<T1, T2, TRet> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<T1, T2, TRet>("BossMod." + name);
        p.RegisterFunc(func);
        _disposeActions += p.UnregisterFunc;
    }

    private void Register<T1, T2, T3, TRet>(string name, Func<T1, T2, T3, TRet> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<T1, T2, T3, TRet>("BossMod." + name);
        p.RegisterFunc(func);
        _disposeActions += p.UnregisterFunc;
    }

    private void Register<T1, T2, T3, T4, TRet>(string name, Func<T1, T2, T3, T4, TRet> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<T1, T2, T3, T4, TRet>("BossMod." + name);
        p.RegisterFunc(func);
        _disposeActions += p.UnregisterFunc;
    }

    private void Register<T1, T2, T3, T4, T5, TRet>(string name, Func<T1, T2, T3, T4, T5, TRet> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<T1, T2, T3, T4, T5, TRet>("BossMod." + name);
        p.RegisterFunc(func);
        _disposeActions += p.UnregisterFunc;
    }

    //private void Register(string name, Action func)
    //{
    //    var p = Service.PluginInterface.GetIpcProvider<object>("BossMod." + name);
    //    p.RegisterAction(func);
    //    _disposeActions += p.UnregisterAction;
    //}

    private void Register<T1>(string name, Action<T1> func)
    {
        var p = Service.PluginInterface.GetIpcProvider<T1, object>("BossMod." + name);
        p.RegisterAction(func);
        _disposeActions += p.UnregisterAction;
    }
}

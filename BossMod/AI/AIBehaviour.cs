using BossMod.Autorotation;
using BossMod.Pathfinding;
using System.Threading;

namespace BossMod.AI;

public struct Targeting(AIHints.Enemy target, float preferredRange = 2.6f, Positional preferredPosition = Positional.Any, bool preferTanking = false)
{
    public AIHints.Enemy Target = target;
    public readonly float PreferredRange = preferredRange;
    public Positional PreferredPosition = preferredPosition;
    public readonly bool PreferTanking = preferTanking;
}

// constantly follow master
sealed class AIBehaviour(AIController ctrl, RotationModuleManager autorot) : IDisposable
{
    public WorldState WorldState => autorot.Bossmods.WorldState;
    public float ForceMovementIn = float.MaxValue; // TODO: reconsider
    private static readonly AIConfig _config = Service.Config.Get<AIConfig>();
    private readonly NavigationDecision.Context _naviCtx = new();
    private NavigationDecision _naviDecision;
    private bool _followMaster; // if true, our navigation target is master rather than primary target - this happens e.g. in outdoor or in dungeons during gathering trash
    private WPos _masterPrevPos;
    private WPos _masterMovementStart;
    private DateTime _masterLastMoved;
    private DateTime _navStartTime; // if current time is < this, navigation won't start
    private static readonly SemaphoreSlim _semaphore = new(1, 1);
    private static readonly Random random = new();

    private readonly object _stateLock = new();
    private int _generation;
    private bool _disposed;

    public void Suspend()
    {
        lock (_stateLock)
        {
            ++_generation;
            _naviDecision = default;
            _navStartTime = default;
            ForceMovementIn = float.MaxValue;
            ctrl.Clear();
        }
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            _disposed = true;
            Suspend();
        }
    }

    public void AddFollowHints(Actor player, Actor master)
    {
        if (master == player || _disposed || _config.MovementMode != AIMovementMode.Full)
            return;
        if (_config.FocusTargetMaster)
            autorot.Hints.ForcedFocusTarget = master;
        if (autorot.Hints.InteractWithTarget == null
            && (_config.FollowDuringCombat || !master.InCombat || (_masterPrevPos - _masterMovementStart).LengthSq() > 100f)
            && (_config.FollowDuringActiveBossModule || autorot.Bossmods.ActiveModule?.StateMachine.ActiveState == null)
            && (_config.FollowOutOfCombat || master.InCombat))
        {
            autorot.Hints.GoalZones.Add(AIHints.GoalSingleTarget(master, Positional.Any, _config.MaxDistanceToSlot));
        }
        TrackMasterMovement(master);
    }

    public async Task Execute(Actor player, Actor master)
    {
        // Flight breaks the ground-navigation assumptions used by obstacle and AOE avoidance.
        if (WorldState.Client.Flying || player.IsDead)
        {
            Suspend();
            return;
        }

        int generation;
        lock (_stateLock)
        {
            if (_disposed)
                return;
            generation = _generation;
        }

        if (await _semaphore.WaitAsync(0).ConfigureAwait(false))
        {
            try
            {
                ForceMovementIn = float.MaxValue;
                if (player.IsDead)
                {
                    return;
                }

                // keep master in focus
                if (_config.FocusTargetMaster)
                {
                    FocusMaster(master);
                }

                var gazeImminent = autorot.Hints.ForbiddenDirections.Count != 0 && autorot.Hints.ForbiddenDirections.Ref(0).activation <= WorldState.FutureTime(0.5d);
                var pyreticImminent = autorot.Hints.ImminentSpecialMode.mode.HasFlag(AIHints.SpecialMode.NoMovement) && autorot.Hints.ImminentSpecialMode.activation <= WorldState.FutureTime(1d);
                var misdirectionMode = autorot.Hints.ImminentSpecialMode.mode == AIHints.SpecialMode.Misdirection && autorot.Hints.ImminentSpecialMode.activation <= WorldState.CurrentTime;
                var hadNavi = _naviDecision.Destination != null;
                Targeting target = default;

                _followMaster = master != player && _config.MovementMode == AIMovementMode.Full;

                var decision = _naviDecision;
                if (player.PendingKnockbacks.Count == 0)
                {
                    decision = await BuildNavigationDecision(player, master, target).ConfigureAwait(false);
                    decision.LeewaySeconds = Math.Max(0, decision.LeewaySeconds - 0.1f);
                }

                lock (_stateLock)
                {
                    // Switching movement owner or stopping AI invalidates all outstanding results.
                    if (_disposed || generation != _generation)
                        return;
                    _naviDecision = decision;
                    var masterIsMoving = TrackMasterMovement(master);
                    var moveWithMaster = masterIsMoving && _followMaster;
                    ForceMovementIn = moveWithMaster || gazeImminent || pyreticImminent ? default : _naviDecision.LeewaySeconds;

                    if (_config.MoveDelay != 0d && !hadNavi && _naviDecision.Destination != null)
                        _navStartTime = WorldState.FutureTime(_config.MoveDelay);

                    UpdateMovement(player, master, gazeImminent || pyreticImminent, misdirectionMode ? autorot.Hints.MisdirectionThreshold : default, null);
                }
            }
            catch (Exception ex)
            {
                lock (_stateLock)
                {
                    if (!_disposed && generation == _generation)
                        Suspend();
                }
                Service.Logger.Error(ex, "AI pathfinding failed");
            }
            finally
            {
                _semaphore.Release();
            }
        }
    }

    private async Task<NavigationDecision> BuildNavigationDecision(Actor player, Actor master, Targeting targeting)
    {
        if (_config.ForbidMovement || _config.ForbidAIMovementMounted && player.MountId != default
            || autorot.Hints.ImminentSpecialMode.mode.HasFlag(AIHints.SpecialMode.NoMovement) && autorot.Hints.ImminentSpecialMode.activation <= WorldState.FutureTime(1d))
        {
            return new() { LeewaySeconds = float.MaxValue };
        }

        if (_config.MovementMode == AIMovementMode.PositionalOnly)
        {
            return await BuildPositionalDecision(player).ConfigureAwait(false);
        }

        if (autorot.Hints.ImminentSpecialMode.mode == AIHints.SpecialMode.Freezing && autorot.Hints.ImminentSpecialMode.activation <= WorldState.FutureTime(2.1d))
        {
            var randomO1 = random.NextSingle() * 2f - 1f;
            var randomO2 = random.NextSingle() * 2f - 1f;
            var pos = player.Position;
            autorot.Hints.ForcedMovement = new WPos(pos.X * randomO1, pos.Z * randomO2).ToVec3();
            return new() { LeewaySeconds = float.MaxValue };
        }

        Actor? forceDestination = null;
        var interactTarget = autorot.Hints.InteractWithTarget;
        if (interactTarget != null)
        {
            forceDestination = interactTarget;
        }
        else if (_followMaster)
        {
            forceDestination = master;
        }

        _followMaster = interactTarget == null && (_config.FollowDuringCombat || !master.InCombat || (_masterPrevPos - _masterMovementStart).LengthSq() > 100f) && (_config.FollowDuringActiveBossModule || autorot.Bossmods.ActiveModule?.StateMachine.ActiveState == null) && (_config.FollowOutOfCombat || master.InCombat);
        if (forceDestination != null && forceDestination != master && autorot.Hints.PathfindMapBounds.Contains(forceDestination.Position - autorot.Hints.PathfindMapCenter))
        {
            autorot.Hints.GoalZones.Add(AIHints.GoalProximity(forceDestination, 3.5f, 100f));
        }
        if (_followMaster)
        {
            var target = WorldState.Actors.Find(player.TargetID);
            if (_config.FollowTarget && target is { IsAlly: false, IsDeadOrDestroyed: false })
            {
                var positional = target.Omnidirectional ? Positional.Any : AchievablePositional(player, target, WantedPositional(target));
                autorot.Hints.GoalZones.Add(AIHints.GoalSingleTarget(target, positional, positional != Positional.Any ? 2.6f : _config.MaxDistanceToTarget));
                if (_config.MinDistance > 0f)
                {
                    var min = target.HitboxRadius + _config.MinDistance;
                    var max = Math.Max(min + 1f, target.HitboxRadius + _config.MaxDistanceToTarget);
                    autorot.Hints.GoalZones.Add(AIHints.GoalDonut(target.Position, min, max, 2f));
                }
            }
            else if (master != player)
                autorot.Hints.GoalZones.Add(AIHints.GoalSingleTarget(master, Positional.Any, _config.MaxDistanceToSlot));
            return await Task.Run(() => NavigationDecision.Build(_naviCtx, WorldState.CurrentTime, autorot.Hints, player, autorot.Bossmods.WorldState.Client.MoveSpeed, forbiddenZoneCushion: _config.PreferredDistance)).ConfigureAwait(false);
        }

        // TODO: remove this once all rotation modules are fixed
        if (autorot.Hints.GoalZones.Count == 0 && targeting.Target != null)
        {
            autorot.Hints.GoalZones.Add(AIHints.GoalSingleTarget(targeting.Target.Actor, targeting.PreferredPosition, targeting.PreferredRange));
        }

        return await Task.Run(() => NavigationDecision.Build(_naviCtx, WorldState.CurrentTime, autorot.Hints, player, autorot.Bossmods.WorldState.Client.MoveSpeed, _config.PreferredDistance)).ConfigureAwait(false);
    }

    private async Task<NavigationDecision> BuildPositionalDecision(Actor player)
    {
        const float positionalRange = 2.6f;
        const float positionalCushion = 0.5f;
        var idle = new NavigationDecision() { LeewaySeconds = float.MaxValue };
        var hints = autorot.Hints;
        var target = WorldState.Actors.Find(player.TargetID);
        if (target == null || target.IsAlly || target.IsDead || target.Omnidirectional || !player.InCombat || player.FindStatus((uint)ClassShared.SID.TrueNorth) != null)
        {
            return idle;
        }

        var positional = AchievablePositional(player, target, WantedPositional(target));
        if (positional == Positional.Any)
        {
            return idle;
        }

        var pos = player.Position;
        var meleeRange = target.HitboxRadius + player.HitboxRadius + 3f;
        if ((pos - target.Position).LengthSq() > meleeRange * meleeRange || AIHints.GoalSingleTarget(target, positional, positionalRange)(pos) >= 2f)
        {
            return idle;
        }

        var forbidden = hints.ForbiddenZones;
        var count = forbidden.Count;
        for (var i = 0; i < count; ++i)
        {
            if (forbidden[i].shapeDistance.Contains(pos))
            {
                return idle;
            }
        }

        hints.GoalZones.Clear();
        hints.GoalZones.Add(AIHints.GoalSingleTarget(target, positional, positionalRange, positionalCushion));
        return await Task.Run(() => NavigationDecision.Build(_naviCtx, WorldState.CurrentTime, hints, player, WorldState.Client.MoveSpeed, _config.PreferredDistance)).ConfigureAwait(false);
    }

    private Positional WantedPositional(Actor target)
    {
        var hints = autorot.Hints;
        var recommended = hints.RecommendedPositional;
        return recommended.Target == target && recommended.Pos != Positional.Any ? recommended.Pos : _config.DesiredPositional;
    }

    private static Positional AchievablePositional(Actor player, Actor target, Positional positional)
    {
        var tanking = target.TargetID == player.InstanceID;
        return positional switch
        {
            Positional.Flank or Positional.Rear when tanking && target.CastInfo == null && target.NameID != 541u => Positional.Any,
            Positional.Front when !tanking => Positional.Any,
            _ => positional
        };
    }

    private void FocusMaster(Actor master)
    {
        var masterChanged = Service.TargetManager.FocusTarget?.EntityId != master.InstanceID;
        if (masterChanged)
        {
            ctrl.SetFocusTarget(master);
            _masterPrevPos = _masterMovementStart = master.Position;
            _masterLastMoved = WorldState.CurrentTime.AddSeconds(-1d);
        }
    }

    private bool TrackMasterMovement(Actor master)
    {
        // keep track of master movement
        // idea is that if master is moving forward (e.g. running in outdoor or pulling trashpacks in dungeon), we want to closely follow and not stop to cast
        var masterIsMoving = true;
        if (master.Position != _masterPrevPos)
        {
            _masterLastMoved = WorldState.CurrentTime;
            _masterPrevPos = master.Position;
        }
        else if ((WorldState.CurrentTime - _masterLastMoved).TotalSeconds > 0.5d)
        {
            // master has stopped, consider previous movement finished
            _masterMovementStart = _masterPrevPos;
            masterIsMoving = false;
        }
        // else: don't consider master to have stopped moving unless he's standing still for some small time

        return masterIsMoving;
    }

    private void UpdateMovement(Actor player, Actor master, bool gazeOrPyreticImminent, Angle misdirectionAngle, ActionQueue? queueForSprint)
    {
        if (gazeOrPyreticImminent)
        {
            // gaze or pyretic imminent, drop any movement - we should have moved to safe zone already...
            ctrl.NaviTargetPos = null;
            ctrl.NaviTargetVertical = null;
            ctrl.ForceCancelCast = true;
        }
        else if (misdirectionAngle != default && _naviDecision.Destination is WPos destination)
        {
            ctrl.AllowInterruptingCastByMovement = true;
            var dir = destination - player.Position;
            var distSq = dir.LengthSq();
            var threshold = 45f.Degrees();
            var forceddir = WorldState.Client.ForcedMovementDirection;
            var allowMovement = forceddir.AlmostEqual(Angle.FromDirection(dir), threshold.Rad);
            if (allowMovement)
            {
                allowMovement = CalculateUnobstructedPathLength(forceddir) >= Math.Min(3f, distSq);
            }

            ctrl.NaviTargetPos = allowMovement && distSq >= 0.01f ? destination : null;

            float CalculateUnobstructedPathLength(Angle dir)
            {
                var start = _naviCtx.Map.WorldToGrid(player.Position);
                var startx = start.x;
                var starty = start.y;
                if (!_naviCtx.Map.InBounds(startx, starty))
                {
                    return 0f;
                }

                var end = _naviCtx.Map.WorldToGrid(player.Position + 100f * dir.ToDirection());
                var startG = _naviCtx.Map.PixelMaxG[_naviCtx.Map.GridToIndex(startx, starty)];
                var pixels = _naviCtx.Map.EnumeratePixelsInLine(startx, starty, end.x, end.y);
                var len = pixels.Length;
                for (var i = 0; i < len; ++i)
                {
                    var p = pixels[i];
                    var px = p.x;
                    var py = p.y;
                    if (!_naviCtx.Map.InBounds(px, py) || _naviCtx.Map.PixelMaxG[_naviCtx.Map.GridToIndex(px, py)] < startG)
                    {
                        var dest = _naviCtx.Map.GridToWorld(px, py, 0.5f, 0.5f);
                        return (dest - player.Position).LengthSq();
                    }
                }
                return float.MaxValue;
            }

            // debug
            //void drawLine(WPos from, WPos to, uint color) => Camera.Instance!.DrawWorldLine(new(from.X, player.PosRot.Y, from.Z), new(to.X, player.PosRot.Y, to.Z), color);
            //var toDest = _naviDecision.Destination.Value - player.Position;
            //drawLine(player.Position, _naviDecision.Destination.Value, Colors.Safe);
            //drawLine(_naviDecision.Destination.Value, _naviDecision.Destination.Value + toDest.Normalized().OrthoL(), Colors.Safe);
            //drawLine(player.Position, ctrl.NaviTargetPos.Value, Colors.Danger);
        }
        else
        {
            var toDest = _naviDecision.Destination != null ? _naviDecision.Destination.Value - player.Position : default;
            var distSq = toDest.LengthSq();
            ctrl.NaviTargetPos = WorldState.CurrentTime >= _navStartTime ? _naviDecision.Destination : null;
            ctrl.NaviTargetVertical = master != player ? master.PosRot.Y : null;
            // The async decision must not decide from a stale world-state cast; the controller reads the live client each frame.
            ctrl.AllowInterruptingCastByMovement = false;
            ctrl.NaviLeewaySeconds = _naviDecision.LeewaySeconds;
            ctrl.ForceCancelCast = false;

            //var cameraFacing = _ctrl.CameraFacing;
            //var dot = cameraFacing.Dot(_ctrl.TargetRot.Value);
            //if (dot < -0.707107f)
            //    _ctrl.TargetRot = -_ctrl.TargetRot.Value;
            //else if (dot < 0.707107f)
            //    _ctrl.TargetRot = cameraFacing.OrthoL().Dot(_ctrl.TargetRot.Value) > 0 ? _ctrl.TargetRot.Value.OrthoR() : _ctrl.TargetRot.Value.OrthoL();

            // sprint, if not in combat and far enough away from destination
            if (player.InCombat ? _naviDecision.LeewaySeconds <= 0f && distSq > 25f : player != master && distSq > 400f)
            {
                queueForSprint?.Push(ActionDefinitions.IDSprint, player, ActionQueue.Priority.Minimal + 100f);
            }
        }
    }
}

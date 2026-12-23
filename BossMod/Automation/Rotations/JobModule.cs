namespace BossMod.Autorotation;

// awgil jobs can change their preferred target. Preserve the encounter's higher priority.
public abstract class JobModule(IRotationModuleHost manager, Actor player) : RotationModule(manager, player)
{
    public abstract void Execute(StrategyValues strategy, ref Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving);

    public sealed override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        var selected = primaryTarget;
        Execute(strategy, ref selected, estimatedAnimLockDelay, isMoving);
        if (selected != primaryTarget)
            Hints.SetForcedTarget(selected, HintSource.Preset);
    }

    protected Actor? ResolveTargetOverride(in StrategyValueTrack strategy) => ResolveTarget(strategy);
    protected AIHints.Enemy? ResolveTargetOverride<T>(in Track<T> track) where T : struct => ResolveEnemy(track);

    protected bool CanApplyDot(AIHints.Enemy? enemy, float range)
        => enemy is { ForbidDOTs: false, Actor: { IsAlly: false, IsDeadOrDestroyed: false, IsTargetable: true } }
            && Player.DistanceToHitbox(enemy.Actor) <= range
            && (ActionManagerEx.Instance == null || ActionManagerEx.CheckTargetLoS(enemy.Actor.InstanceID));
}

public abstract class TypedJobModule<TValues>(IRotationModuleHost manager, Actor player) : JobModule(manager, player) where TValues : struct
{
    public abstract void Execute(in TValues strategy, ref Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving);

    public sealed override void Execute(StrategyValues strategy, ref Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
        => Execute(ValueConverter.FromValues<TValues>(strategy), ref primaryTarget, estimatedAnimLockDelay, isMoving);
}

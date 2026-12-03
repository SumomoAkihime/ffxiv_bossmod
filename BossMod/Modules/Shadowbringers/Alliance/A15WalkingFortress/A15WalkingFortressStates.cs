namespace BossMod.Shadowbringers.Alliance.A15WalkingFortress;

sealed class A15WalkingFortressStates : StateMachineBuilder
{
    public A15WalkingFortressStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<LaserSaturation>()
            .ActivateOnEnter<LaserTurret>()
            .ActivateOnEnter<BallisticImpact>()
            .ActivateOnEnter<BallisticImpactSpread>()
            .ActivateOnEnter<LaserSuppression>()
            .ActivateOnEnter<MarxImpact>()
            .ActivateOnEnter<BallisticExaImpact>()
            .ActivateOnEnter<BallisticFloor>()
            .ActivateOnEnter<Neutralization>()
            .ActivateOnEnter<BossInvincible>()
            .ActivateOnEnter<GoliathTank>()
            .ActivateOnEnter<GoliathTankLaserTurret>()
            .ActivateOnEnter<ConvenientSelfDestruction>()
            .ActivateOnEnter<ConvenientSelfDestruction2>()
            .ActivateOnEnter<SerialJointedServiceModel>()
            .ActivateOnEnter<ClangingBlow>()
            .ActivateOnEnter<CentrifugalSpin>()
            .ActivateOnEnter<SidestrikingSpin>()
            .ActivateOnEnter<ShrapnelImpact>()
            .ActivateOnEnter<DeployDefenses>()
            .ActivateOnEnter<TotalAnnihilationManeuver>();
    }
}

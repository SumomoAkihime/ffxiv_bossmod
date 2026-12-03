namespace BossMod.Shadowbringers.Alliance.A11SerialJointedCommandModel;

sealed class A11SerialJointedCommandModelStates : StateMachineBuilder
{
    public A11SerialJointedCommandModelStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<ClangingBlow>()
            .ActivateOnEnter<ForcefulImpact>()
            .ActivateOnEnter<EnergyBombardment>()
            .ActivateOnEnter<CentrifugalSpin>()
            .ActivateOnEnter<SidestrikingSpin>()
            .ActivateOnEnter<HighCaliberLaser>()
            .ActivateOnEnter<Shockwave>()
            .ActivateOnEnter<ShockwaveRaidwide>()
            .ActivateOnEnter<EnergyRing>()
            .ActivateOnEnter<EnergyAssault>()
            .ActivateOnEnter<EnergyBomb>()
            .ActivateOnEnter<HighPoweredLaser>()
            .ActivateOnEnter<AirToSurfaceEnergy>();
    }
}

namespace BossMod.Shadowbringers.Alliance.A14Engels;

sealed class A14EngelsStates : StateMachineBuilder
{
    public A14EngelsStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<DemolishStructureArenaChange>()
            .ActivateOnEnter<IncendiarySaturationBombingArenaChange>()
            .ActivateOnEnter<MarxSmashLR>()
            .ActivateOnEnter<MarxSmashOutside>()
            .ActivateOnEnter<MarxSmashInside>()
            .ActivateOnEnter<MarxCrush>()
            .ActivateOnEnter<MarxThrust>()
            .ActivateOnEnter<IncendiarySaturationBombing>()
            .ActivateOnEnter<CrushingWheel>()
            .ActivateOnEnter<PrecisionGuidedMissile>()
            .ActivateOnEnter<IncendiaryBombing>()
            .ActivateOnEnter<IncendiaryBombingVoidzone>()
            .ActivateOnEnter<DiffuseLaser>()
            .ActivateOnEnter<SurfaceMissile>()
            .ActivateOnEnter<GuidedMissile>()
            .ActivateOnEnter<LaserSight>()
            .ActivateOnEnter<EnergyDispersal>()
            .ActivateOnEnter<Adds>()
            .ActivateOnEnter<ArmLaser>()
            .ActivateOnEnter<ReverseJointedGoliathCleave>()
            .ActivateOnEnter<AddsArms>()
            .ActivateOnEnter<WideAngleDiffuseLaser>()
            .ActivateOnEnter<RadiateHeat>();
    }
}

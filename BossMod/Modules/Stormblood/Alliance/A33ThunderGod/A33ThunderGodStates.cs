namespace BossMod.Stormblood.Alliance.A33ThunderGod;

class A33ThunderGodStates : StateMachineBuilder
{
    public A33ThunderGodStates(BossModule module) : base(module)
    {
        TrivialPhase()
            .ActivateOnEnter<EphemeralDivineRuination>()
            .ActivateOnEnter<CleansingStrike>()
            .ActivateOnEnter<Burst>()
            .ActivateOnEnter<Adds>()
            .ActivateOnEnter<CrushAccessory>()
            .ActivateOnEnter<CrushHelm>()
            .ActivateOnEnter<CrushHelmVuln>()
            .ActivateOnEnter<Colosseum>()
            .ActivateOnEnter<HallowedBolt>()
            .ActivateOnEnter<TGHolySword>()
            .ActivateOnEnter<Duskblade>()
            .ActivateOnEnter<Shadowblade>()
            .ActivateOnEnter<CrushWeaponTarget>()
            .ActivateOnEnter<CrushWeaponAOE>()
            .ActivateOnEnter<HallowedBoltStack>()
            .ActivateOnEnter<CrushArmor>();
    }
}

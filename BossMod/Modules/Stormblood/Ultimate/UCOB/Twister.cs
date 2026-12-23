namespace BossMod.Stormblood.Ultimate.UCOB;

abstract class TwisterBase(BossModule module, uint aid = (uint)AID.Twister, double spawnDelay = 0.3d) : Components.CastTwister(module, 1.25f, (uint)OID.VoidzoneTwister, aid, spawnDelay, 0.6d) // TODO: verify radius
{
    public int NumPredicted => PredictedPositions.Count;

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        foreach (var twister in ActiveTwisters)
            hints.AddForbiddenZone(new SDCircle(twister.Position, 1.25f));

        const float predictionRadius = 2.25f;
        foreach (var pos in PredictedPositions)
        {
            var obstacle = new SDCircle(pos, predictionRadius);
            hints.AddForbiddenZone(obstacle);
            hints.TemporaryObstacles.Add(obstacle);
            if (actor.Position.InCircle(pos, predictionRadius))
            {
                hints.GoalZonesEnabled = false;
                hints.ForbidDashes = true;
            }
        }

        // Keep still only until the snapshot. The escape must take priority after it.
        var beforeSnapshot = NumPredicted == 0 && (PredictionAt - WorldState.CurrentTime).TotalSeconds is > 0d and < 1.5d;
        if (beforeSnapshot)
        {
            hints.ForcedMovement = Vector3.Zero;
            hints.ForbidDashes = true;
        }
        if (beforeSnapshot || NumPredicted > 0)
        {
            hints.MaxCastTime = 0f;
            hints.ForceCancelCastMechanic |= Service.Config.Get<BossModuleConfig>().AllowAutomaticActions;
        }
        if (NumPredicted > 0 && (PredictedActivation - WorldState.CurrentTime).TotalSeconds is > 0d and < 0.5d && Service.Config.Get<UCOBConfig>().TwisterForceJump)
            hints.WantJump = true;
    }
}

sealed class Twister(BossModule module) : TwisterBase(module);

sealed class P1Twister(BossModule module) : TwisterBase(module)
{
    public override bool KeepOnPhaseChange => true;
}

// prevents dropping twisters in our prescribed fireball stack spot (in front of twintania, towards the center)
// once twisters have spawned, the spot is free again
sealed class P1TwisterFireball(BossModule module) : Components.CastCounter(module, (uint)AID.Twister)
{
    private bool _twistersSpawned;

    public override void OnActorCreated(Actor actor)
    {
        if (actor.OID == (uint)OID.VoidzoneTwister)
        {
            _twistersSpawned = true;
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (_twistersSpawned)
        {
            return;
        }
        var twin = Module.PrimaryActor;
        var dropPosition = twin.Position + twin.DirectionTo(Arena.Center) * (twin.HitboxRadius + 3f);
        hints.AddForbiddenZone(new SDCircle(dropPosition, 2.5f), DateTime.MaxValue);
    }
}

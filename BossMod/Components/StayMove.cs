namespace BossMod.Components;

// component for mechanics that either require players to move or stay still
// priorities can be used to simplify implementation when e.g. status changes at different stages of the mechanic (eg if prep status is replaced with pyretic, we want to allow them to happen in any sequence)
[SkipLocalsInit]
public class StayMove(BossModule module, double maxTimeToShowHint = 1e3d) : BossComponent(module)
{
    [Flags]
    public enum Requirement { None = 0, Stay2 = 1, NoActions = 2, Move = 4, Stay = Stay2 | NoActions }
    public readonly struct PlayerState(Requirement requirement, DateTime activation, int priority = 0, DateTime finish = default)
    {
        public readonly Requirement Requirement = requirement;
        public readonly DateTime Activation = activation;
        public readonly DateTime Finish = finish;
        public readonly int Priority = priority;
    }

    public readonly PlayerState[] PlayerStates = new PlayerState[PartyState.MaxAllies];
    public readonly double MaxTimeToShowHint = maxTimeToShowHint;

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        ref readonly var state = ref PlayerStates[slot];
        if (state.Activation <= WorldState.FutureTime(MaxTimeToShowHint))
        {
            if (state.Requirement.HasFlag(Requirement.Stay2))
                hints.Add("Don't move!", actor.PosRot.AsVector3() != actor.PrevPosRot.AsVector3());
            if (state.Requirement.HasFlag(Requirement.NoActions))
                hints.Add("Stop attacking!", actor.CastInfo != null || actor.TargetID != default);
            if (state.Requirement.HasFlag(Requirement.Move))
                hints.Add("Move!", actor.PosRot.AsVector3() == actor.PrevPosRot.AsVector3());
        }
        if (actor.IsDead && state.Requirement != Requirement.None)
        {
            PlayerStates[slot] = default;
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        ref readonly var state = ref PlayerStates[slot];
        if (state.Activation == default)
        {
            return;
        }
        var mode = (AIHints.SpecialMode)(int)state.Requirement;
        hints.AddSpecialMode(mode, state.Activation, state.Finish);
    }

    // update player state, if current priority is same or lower
    protected void SetState(int slot, ref readonly PlayerState state)
    {
        if (slot >= 0 && PlayerStates[slot].Priority <= state.Priority)
        {
            PlayerStates[slot] = state;
        }
    }

    protected void ClearState(int slot, int priority = int.MaxValue)
    {
        if (slot >= 0 && PlayerStates[slot].Priority <= priority)
        {
            PlayerStates[slot] = default;
        }
    }
}

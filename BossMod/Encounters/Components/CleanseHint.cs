namespace BossMod.Components;

public class CleanseHint(BossModule module, uint statusId, uint action = default, string hint = "Cleanse!", int minStacks = 0, bool includeAlliance = false) : CastHint(module, action, "Prepare to cleanse!")
{
    readonly List<(int Slot, Actor Actor, DateTime Deadline)> Targets = [];

    private IEnumerable<(int Slot, Actor Actor, DateTime Deadline)> ActiveTargets(int slot) => Targets.Where(a => (includeAlliance || SameParty(slot, a.Slot)) && Raid[a.Slot] == a.Actor && !a.Actor.IsDead && a.Actor.IsTargetable && a.Actor.PendingDispels.Count == 0);

    // The local party occupies 0..7, normal alliance parties occupy the following two blocks, NPCs are separate.
    private static bool SameParty(int viewer, int target) => target >= PartyState.MaxAllianceSize
        || (uint)viewer < PartyState.MaxAllianceSize && viewer / PartyState.MaxPartySize == target / PartyState.MaxPartySize;

    public override void AddGlobalHints(Actor actor, GlobalHints hints) { }

    public override void OnStatusGain(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusId && Raid.TryFindSlot(actor.InstanceID, out var slot))
        {
            Targets.RemoveAll(t => t.Slot == slot);
            if (status.Extra >= minStacks)
                Targets.Add((slot, actor, status.ExpireAt));
        }
    }

    public override void OnStatusLose(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusId && Raid.TryFindSlot(actor.InstanceID, out var slot))
            Targets.RemoveAll(t => t.Slot == slot);
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        foreach (var t in ActiveTargets(slot))
            hints.ShouldCleanse.Set(t.Slot);
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (!actor.Class.CanEsuna())
            return;
        if (Active)
            hints.Add(Hint, false);
        if (ActiveTargets(slot).Any())
            hints.Add(hint);
    }

    public override PlayerPriority CalcPriority(int pcSlot, Actor pc, int playerSlot, Actor player, ref uint customColor) => pc.Class.CanEsuna() && ActiveTargets(pcSlot).Any(t => t.Slot == playerSlot) ? PlayerPriority.Danger : PlayerPriority.Irrelevant;
}

namespace BossMod.Components;

[SkipLocalsInit]
public class Dispel(BossModule module, uint statusID, uint action = default) : CastHint(module, action, "Prepare to dispel!")
{
    private readonly List<Actor> Targets = [];

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        var count = Targets.Count;
        if (count == 0)
        {
            return;
        }

        for (var i = 0; i < count; ++i)
        {
            var enemy = hints.FindEnemy(Targets[i]);
            enemy?.ShouldBeDispelled = true;
        }
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (Targets.Count != 0)
        {
            hints.Add($"Dispel {Targets[0].Name}!");
        }
    }

    public override void OnStatusGain(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusID)
        {
            Targets.Add(actor);
        }
    }

    public override void OnStatusLose(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusID)
        {
            Targets.Remove(actor);
        }
    }

    public override void DrawArenaForeground(int pcSlot, Actor pc) => Arena.Actors(Targets, Colors.Other1);
}

public class CleanseHint(BossModule module, uint statusId, uint action = default, string hint = "Cleanse!", int minStacks = 0, bool includeAlliance = false) : CastHint(module, action, "Prepare to cleanse!")
{
    readonly List<(int Slot, Actor Actor, DateTime Deadline)> Targets = [];

    private IEnumerable<(int Slot, Actor Actor, DateTime Deadline)> ActiveTargets => Targets.Where(a => (includeAlliance || a.Slot < PartyState.MaxPartySize || a.Slot >= PartyState.MaxAllianceSize) && Raid[a.Slot] == a.Actor && !a.Actor.IsDead && a.Actor.IsTargetable && a.Actor.PendingDispels.Count == 0);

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
        foreach (var t in ActiveTargets)
            hints.SetCleanseDeadline(t.Slot, t.Deadline);
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (ActiveTargets.Any() && actor.Class.CanEsuna())
            hints.Add(hint);
    }

    public override PlayerPriority CalcPriority(int pcSlot, Actor pc, int playerSlot, Actor player, ref uint customColor) => pc.Class.CanEsuna() && ActiveTargets.Any(t => t.Slot == playerSlot) ? PlayerPriority.Danger : PlayerPriority.Irrelevant;
}

public class DoomHint(BossModule module, uint statusId, uint aid = default, string hint = "Heal!", bool includeAlliance = false) : CastHint(module, aid, "Prepare to heal!")
{
    readonly List<(int Slot, Actor Actor, DateTime Deadline)> Targets = [];

    private IEnumerable<(int Slot, Actor Actor, DateTime Deadline)> ActiveTargets => Targets.Where(a => (includeAlliance || a.Slot < PartyState.MaxPartySize || a.Slot >= PartyState.MaxAllianceSize) && Raid[a.Slot] == a.Actor && !a.Actor.IsDead && a.Actor.IsTargetable && a.Actor.PendingHPRaw < a.Actor.HPMP.MaxHP);

    public override void OnStatusGain(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusId && Raid.TryFindSlot(actor.InstanceID, out var slot))
        {
            Targets.RemoveAll(t => t.Slot == slot);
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
        foreach (var t in ActiveTargets)
            hints.SetDoomDeadline(t.Slot, t.Deadline);
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (ActiveTargets.Any() && actor.Role == Role.Healer)
            hints.Add(hint);
    }

    public override PlayerPriority CalcPriority(int pcSlot, Actor pc, int playerSlot, Actor player, ref uint customColor) => pc.Role == Role.Healer && ActiveTargets.Any(t => t.Slot == playerSlot) ? PlayerPriority.Danger : PlayerPriority.Irrelevant;
}

public class DispelHint(BossModule module, uint statusID, uint action = default, bool includeTargetName = false) : CastHint(module, action, "Prepare to dispel!")
{
    private readonly List<Actor> Targets = [];

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        foreach (var t in Targets)
            if (t.PendingDispels.Count == 0 && hints.FindEnemy(t) is { } target)
                target.ShouldBeDispelled = true;
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (Targets.FirstOrDefault() is { } target)
        {
            if (includeTargetName)
                hints.Add($"Dispel {target.Name}!");
            else
                hints.Add("Dispel!");
        }
    }

    public override void OnStatusGain(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusID)
            Targets.Add(actor);
    }

    public override void OnStatusLose(Actor actor, ref ActorStatus status)
    {
        if (status.ID == statusID)
            Targets.Remove(actor);
    }
}

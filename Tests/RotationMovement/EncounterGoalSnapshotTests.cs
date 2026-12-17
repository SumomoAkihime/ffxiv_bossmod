using BossMod;
using BossMod.Pathfinding;
using BossMod.Dawntrail.Ultimate.DMU;
using BossMod.Endwalker.Raid.P3NPhoinix;
using BossMod.Global.CrucibleOfTheUnbroken.SecondBoard.VoidmancerPiece;
using BossMod.Global.CrucibleOfTheUnbroken.SecondMasterBoard.MedusaPiece;
using BossMod.Heavensward.Quest.Job.DragoonsFate;
using BossMod.Shadowbringers.Quest.MSQ.DeathUntoDawn.P3;
using BossMod.Shadowbringers.Quest.Role.TheLostAndTheFound.Yxtlilton;
using BossMod.Stormblood.Raid.O5NPhantomTrain;

partial class Program
{
    private sealed class EncounterFixture
    {
        public readonly WorldState World = new(10000000, "encounter-goals") { Frame = new(DateTime.UnixEpoch.AddHours(1), 0, 0, 0, 0, 1) };
        public readonly Actor Player;
        private ulong _nextID = 1;

        public EncounterFixture()
        {
            Player = Create(0, default, ActorType.Player);
            World.Execute(new PartyState.OpModify(0, new(1, Player.InstanceID, false, "player")));
        }

        public Actor Create(uint oid, WPos pos = default, ActorType type = ActorType.Enemy)
        {
            var id = _nextID++;
            World.Execute(new ActorState.OpCreate(id, oid, (int)id * 2, 0, "fixture", 0, type, type == ActorType.Player ? Class.PLD : Class.None,
                100, new(pos.X, 0, pos.Z, 0), .5f, new(1000, 1000, 0, 10000, 10000), true, type == ActorType.Player, 0, 0, 0));
            return World.Actors.Find(id)!;
        }

        public BossComponent Start(BossModule module, string component)
        {
            module.StateMachine.Start(World.CurrentTime);
            return module.Components.Single(c => c.GetType().Name == component);
        }

        public AIHints Hints(BossComponent component, Actor? target = null)
        {
            var hints = new AIHints();
            if (target != null)
                hints.PotentialTargets.Add(new(target, 1, true));
            component.AddAIHints(0, Player, default, hints);
            return hints;
        }
    }

    private static async Task CheckEncounterGoalSnapshots()
    {
        await CheckFireSnapshots();
        CheckBaitSnapshots();
        CheckPositionSnapshots();
        var config = Service.Config.Get<ZoneModuleConfig>();
        var enabled = config.EnableQuestBattles;
        try
        {
            config.EnableQuestBattles = true;
            CheckQuestSnapshots();
        }
        finally
        {
            config.EnableQuestBattles = enabled;
        }
    }

    private static async Task CheckFireSnapshots()
    {
        var f = new EncounterFixture();
        using var module = new P3NPhoinix(f.World, f.Create(0x353B));
        var fire = f.Start(module, "BrightenedFire");
        fire.OnEventIcon(f.Player, 268, f.Player.InstanceID);
        var first = f.Create(0x3858, new(10, 0));
        var second = f.Create(0x3858, new(10, 1));
        var dead = f.Create(0x3858, new(10, 0));
        dead.IsDead = true;
        var hints = f.Hints(fire);
        var score = hints.GoalZones.Single();
        Check(score(new(10, 0)) == 2 && score(new(2.5f, 0)) == 1 && score(default) == 0, "P3N 按存活火球和各自判定圈计分");

        using var block = new BlockingShape();
        hints.PathfindMapCenter = default;
        hints.PathfindMapBounds = new ArenaBoundsSquare(12);
        hints.ForbiddenZones.Add((block, f.World.CurrentTime, 0));
        var task = NavigationDecision.BuildAsync(new(), f.World.CurrentTime, hints, f.Player);
        var timeout = TimeSpan.FromSeconds(10);
        try
        {
            Check(block.Entered.Wait(5000), "P3N 在栅格化时暂停后台任务");
            first.PosRot = new(-10, 0, 0, 0);
            first.HitboxRadius = 2;
            f.World.Execute(new ActorState.OpDestroy(second.InstanceID));
            dead.IsDead = false;
            dead.PosRot = new(-10, 0, 0, 0);
            hints.Clear();
            var next = f.Hints(fire).GoalZones.Single();
            Check(score(new(10, 0)) == 2 && score(new(-10, 0)) == 0, "P3N 旧评分不受移动、退场和复活影响");
            Check(next(new(10, 0)) == 0 && next(new(-10, 0)) == 2 && next(new(-1, 0)) == 1, "P3N 新帧使用更新后的列表和半径");
            block.Release.Set();
            var decision = await task.WaitAsync(timeout);
            Check(decision.Destination is { X: > 0 }, "P3N 延后执行的异步寻路仍朝原帧火球移动");
        }
        finally
        {
            block.Release.Set();
            await task.WaitAsync(timeout);
        }
    }

    private static void CheckBaitSnapshots()
    {
        var f = new EncounterFixture();
        using (var module = new VoidmancerPiece(f.World, f.Create(0x4C5C)))
        {
            var bait = f.Start(module, "DeathDriveBait");
            bait.OnEventIcon(f.Player, 707, f.Player.InstanceID);
            var zombie = f.Create(0x4C5D, new(10, 0));
            f.Create(0x4C5D, new(-20, 0));
            var old = f.Hints(bait).GoalZones;
            zombie.PosRot = new(-20, 0, 0, 0);
            Check(old.Count == 2 && old.Sum(g => g(default)) == 5 && f.Hints(bait).GoalZones.Sum(g => g(default)) == 10,
                "死亡冲撞按每只僵尸各自的原帧位置和半径评分");
        }
        using (var module = new MedusaPiece(f.World, f.Create(0x4CF9)))
        {
            var bait = f.Start(module, "PetrifyingRegardBait");
            bait.OnEventIcon(f.Player, 23, f.Player.InstanceID);
            var cyclops = f.Create(0x4CFB, new(10, 0));
            var old = f.Hints(bait).GoalZones[^1];
            cyclops.PosRot = new(-10, 0, 0, 0);
            Check(old(new(5, 0)) == 5 && old(new(-5, 0)) == 0 && f.Hints(bait).GoalZones[^1](new(-5, 0)) == 5,
                "石化扇形仅在新帧改变引导方向");
        }
    }

    private static void CheckPositionSnapshots()
    {
        var f = new EncounterFixture();
        using (var module = new DMU(f.World, f.Create(0x4C30)))
        {
            var helper = Internal("BossMod.Dawntrail.Ultimate.DMU.NorthAIHints");
            var hints = new AIHints();
            module.PrimaryActor.HitboxRadius = 6;
            helper.GetMethod("AddGoalZone", All)!.Invoke(null, [module, hints, 3f]);
            helper.GetMethod("AddGoalZoneSouth", All)!.Invoke(null, [module, hints, 45f.Degrees()]);
            module.PrimaryActor.PosRot = new(40, 0, 0, 0);
            Check(hints.GoalZones[0](new(0, -7)) == 5 && hints.GoalZones[0](new(40, -7)) == 0
                && hints.GoalZones[1](new(0, 10)) == 5, "DMU 南北预站位都以原帧首领为圆心");
        }
        using (var module = new O5NPhantomTrain(f.World, f.Create(0x213E)))
        {
            var pads = f.Start(module, "JumpPads");
            f.Create(0x2174);
            var cart = f.Create(0x1EA940, new(8, 0));
            pads.OnActorEAnim(cart, 0x00010002);
            var old = f.Hints(pads).GoalZones.Single();
            cart.PosRot = new(-8, 0, 0, 0);
            Check(old(new(9.5f, 0)) == 10 && old(new(9.6f, 0)) == 0 && f.Hints(pads).GoalZones.Single()(new(-8, 0)) == 10,
                "O5 跳板位置按帧更新，保留 1.5 米边界和权重");
        }
        using (var module = new Graoully(f.World, f.Create(0x10B9)))
        {
            var prey = f.Start(module, "Prey");
            var expire = f.World.FutureTime(30);
            f.World.Execute(new ActorState.OpStatus(f.Player.InstanceID, 0, new(904, 0, expire, module.PrimaryActor.InstanceID)));
            f.World.Execute(new ActorState.OpStatus(f.Player.InstanceID, 1, new(905, 3, expire, module.PrimaryActor.InstanceID)));
            Check(f.Hints(prey).GoalZones.Count == 0, "龙骑任务伙伴缺席时跳过换人评分");
            var partner = f.Create(0x10BB, new(8, 0));
            f.World.Execute(new PartyState.OpModify(PartyState.MaxAllianceSize, new(0, partner.InstanceID, false, "partner")));
            var old = f.Hints(prey).GoalZones.Single();
            partner.PosRot = new(-8, 0, 0, 0);
            Check(old(new(10, 0)) == 1 && old(new(-8, 0)) == 0, "龙骑任务换人使用原帧伙伴位置和两米半径");
        }
    }

    private static void CheckQuestSnapshots()
    {
        var f = new EncounterFixture();
        using (var module = new Yxtlilton(f.World, f.Create(0x29B0)))
        {
            var rotation = f.Start(module, "AutoLamitt");
            var ally = f.Create(0, new(16, 0), ActorType.Player);
            f.World.Execute(new PartyState.OpModify(1, new(2, ally.InstanceID, false, "ally")));
            var old = f.Hints(rotation, module.PrimaryActor).GoalZones[^1];
            ally.PosRot = new(40, 0, 0, 0);
            ally.HitboxRadius = 4;
            var next = f.Hints(rotation, module.PrimaryActor).GoalZones[^1];
            Check(old(default) == 2 && old(new(33, 0)) == 0 && next(default) == 1 && next(new(21, 0)) == 1,
                "拉蜜图治疗覆盖人数使用各帧独立的队友位置和判定圈");
        }
        using (var module = new LunarRavana(f.World, f.Create(0x3201)))
        {
            var rotation = f.Start(module, "AutoGraha");
            int Breaks(AIHints hints) => hints.ActionsToExecute.Entries.Count(e => e.Action == ActionID.MakeSpell(BossMod.Roleplay.AID.Break));
            Check(f.Hints(rotation).GoalZones.Count == 0, "月之罗波那无小怪时不添加范围目标");
            var butterfly = f.Create(0x3219, new(2, 0));
            var first = f.Create(0x321B, new(20, 0));
            var second = f.Create(0x321B, new(8, 0));
            first.IsDead = true;
            second.IsTargetable = false;
            var idle = f.Hints(rotation);
            Check(idle.GoalZones.Count == 0 && Breaks(idle) == 0, "死亡、不可选中和未读条的蝴蝶均不触发石化");
            first.IsDead = false;
            second.IsTargetable = true;
            var active = f.Hints(rotation);
            var old = active.GoalZones.Single();
            Check(old(default) == 3 && old(new(-1, 0)) == 2 && Breaks(active) == 1, "月之罗波那按 20 米计数，多只小怪只提交一次石化");
            first.PosRot = new(41, 0, 0, 0);
            f.World.Execute(new ActorState.OpDestroy(second.InstanceID));
            var far = f.Hints(rotation);
            Check(old(default) == 3 && far.GoalZones.Single()(default) == 1 && Breaks(far) == 0, "远处目标只引导移动，旧评分不随小怪退场变化");
            first.IsTargetable = false;
            butterfly.CastInfo = new() { TotalTime = 3 };
            var casting = f.Hints(rotation);
            Check(casting.GoalZones.Single()(default) == 1 && Breaks(casting) == 1, "蝴蝶开始读条后触发石化，忽略不可选目标");
            f.World.Execute(new ActorState.OpStatus(butterfly.InstanceID, 0, new((uint)BossMod.Roleplay.SID.Break, 0, f.World.FutureTime(10), f.Player.InstanceID)));
            var covered = f.Hints(rotation);
            Check(covered.GoalZones.Count == 0 && Breaks(covered) == 0, "已被自身石化的蝴蝶不重复触发移动或施法");
        }
    }
}

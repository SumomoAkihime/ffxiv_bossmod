using System.Reflection;
using BossMod;
using BossMod.Autorotation;

static class TankFacingTests
{
    public static void Run(PlanManager manager, Actor player, Actor boss, Action<bool, string> check)
    {
        var hints = manager.Hints;
        var saved = (player.PosRot, boss.PosRot, boss.TargetID);
        var type = typeof(AIHints).Assembly.GetType("BossMod.AI.AIBehaviour", true)!;
        using var driver = (IDisposable)Activator.CreateInstance(type, [null, manager.WorldState, hints, manager.Bossmods])!;
        var control = type.GetMethod("AddTargetControlGoals", BindingFlags.NonPublic | BindingFlags.Instance)!;
        try
        {
            player.PosRot = new(5, 0, 0, 0);
            boss.PosRot = default;
            hints.Clear();
            var enemy = hints.RentEnemy(0, boss, 1, true);
            hints.Enemies[boss.CharacterSpawnIndex] = enemy;
            hints.PotentialTargets.Add(enemy);
            void Fill(Actor? primary)
            {
                hints.GoalZones.Clear();
                control.Invoke(driver, [player, primary]);
            }
            boss.TargetID = 0;
            enemy.DesiredRotation = 0f.Degrees();
            Fill(boss);
            check(hints.GoalZones.Count == 0, "非承伤者不收到坦克朝向");
            boss.TargetID = player.InstanceID;
            Fill(boss);
            var facing = hints.GoalZones.Single();
            var desired = boss.Position + new WDir(0, boss.HitboxRadius);
            check(facing(desired) == 0.5f && facing(player.Position) == 0, "朝向目标在指定方向的判定圈边缘");
            enemy.DesiredPosition = new WPos(0, 10);
            Fill(boss);
            check(hints.GoalZones.Count == 2, "可移动目标同时处理位置和朝向");
            enemy.CanMove = false;
            Fill(boss);
            check(hints.GoalZones.Count == 1, "不可移动时保留朝向");
            enemy.DesiredRotation = null;
            Fill(boss);
            check(hints.GoalZones.Count == 0 && hints.ForcedMovement == null, "无显式朝向时不奖励贴圈");
            enemy.CanMove = true;
            enemy.DesiredPosition = default(WPos);
            Fill(boss);
            check(hints.GoalZones.Single()(default) > 0, "明确设置原点仍是有效位置指令");
            Fill(null);
            check(hints.GoalZones.Count == 0, "无主目标不对其他敌人叠加拉怪奖励");
            var reused = hints.RentEnemy(0, boss, 1, true);
            check(ReferenceEquals(reused, enemy) && reused.DesiredPosition == null && reused.DesiredRotation == null, "敌人复用不保留站位指令");
        }
        finally
        {
            (player.PosRot, boss.PosRot, boss.TargetID) = saved;
            hints.Clear();
        }
    }
}

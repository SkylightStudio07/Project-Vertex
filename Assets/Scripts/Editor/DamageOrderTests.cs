using NUnit.Framework;
using UnityEditor;

// 피해 계산 순서: 상태를 얻은 순서와 상관없이 덧셈 → 곱셈 → 무효 · 상한 (DamageCalculator 머리말).
// 같은 상태 조합을 두 가지 순서로 걸어 결과가 같은지 본다.
public class DamageOrderTests
{
    private static StatusDefinition Def(string name)
    {
        var def = AssetDatabase.LoadAssetAtPath<StatusDefinition>("Assets/Data/Status/" + name + ".asset");
        Assert.That(def, Is.Not.Null, name);
        return def;
    }

    private static int Outgoing(int amount, bool ammoAttack, params (string status, int stacks)[] order)
    {
        var attacker = new PlayerCombatant();
        var state = new BattleState { Player = attacker };
        foreach (var (status, stacks) in order) attacker.AddPassive(Def(status).CreateInstance(stacks));
        var info = new DamageInfo(amount, attacker) { IsAmmoAttack = ammoAttack };
        int preview = DamageCalculator.ApplyOutgoing(info, attacker.Passives, state, preview: true).Amount;
        int actual = DamageCalculator.ApplyOutgoing(info, attacker.Passives, state).Amount;
        Assert.That(preview, Is.EqualTo(actual), "미리보기와 실제 피해가 다릅니다");
        return actual;
    }

    private static int Incoming(int amount, params (string status, int stacks)[] order)
    {
        var attacker = new PlayerCombatant();
        var defender = new PlayerCombatant();
        var state = new BattleState { Player = attacker };
        foreach (var (status, stacks) in order) defender.AddPassive(Def(status).CreateInstance(stacks));
        var info = new DamageInfo(amount, attacker);
        int preview = DamageCalculator.ApplyIncoming(info, defender.Passives, state, preview: true).Amount;
        int actual = DamageCalculator.ApplyIncoming(info, defender.Passives, state).Amount;
        Assert.That(preview, Is.EqualTo(actual), "미리보기와 실제 피해가 다릅니다");
        return actual;
    }

    // (4 + 힘 4) × 약화 0.75 = 6 — 약화가 먼저 걸려도 4 × 0.75 + 4 = 7이 되지 않는다
    [Test]
    public void StrengthIsAddedBeforeWeak()
    {
        Assert.That(Outgoing(4, false, ("Strength", 4), ("Weak", 1)), Is.EqualTo(6));
        Assert.That(Outgoing(4, false, ("Weak", 1), ("Strength", 4)), Is.EqualTo(6));
    }

    // 사격 피해 증가(죄와 벌)도 같은 규칙
    [Test]
    public void ShotBonusIsAddedBeforeWeak()
    {
        Assert.That(Outgoing(4, true, ("AmmoAttackBonus", 4), ("Weak", 1)), Is.EqualTo(6));
        Assert.That(Outgoing(4, true, ("Weak", 1), ("AmmoAttackBonus", 4)), Is.EqualTo(6));
        Assert.That(Outgoing(4, false, ("Weak", 1), ("AmmoAttackBonus", 4)), Is.EqualTo(3), "탄약을 쓰지 않은 공격에는 붙지 않는다");
    }

    // (6 + 제압 2) × 취약 1.5 = 12 — 취약이 먼저 걸려도 6 × 1.5 + 2 = 11이 되지 않는다
    [Test]
    public void SuppressedIsAddedBeforeVulnerable()
    {
        Assert.That(Incoming(6, ("Suppressed", 2), ("Vulnerable", 1)), Is.EqualTo(12));
        Assert.That(Incoming(6, ("Vulnerable", 1), ("Suppressed", 2)), Is.EqualTo(12));
    }

    // 무효(버퍼)는 마지막 — 뒤에 걸린 덧셈이 피해를 되살리지 않는다
    [Test]
    public void NullifyWinsOverLaterBonuses()
    {
        Assert.That(Incoming(6, ("DamageNullified", 1), ("Suppressed", 2), ("Vulnerable", 1)), Is.Zero);
        Assert.That(Incoming(6, ("Suppressed", 2), ("Vulnerable", 1), ("DamageNullified", 1)), Is.Zero);
    }

    // 곱하거나 0 · 상한으로 만드는 규칙이 덧셈 단계에 남아 있으면 얻은 순서에 따라 값이 달라진다
    [Test]
    public void EveryDamageModifierDeclaresItsPhase()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:StatusDefinition", new[] { "Assets/Data" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var def = AssetDatabase.LoadAssetAtPath<StatusDefinition>(path);
            if (def == null) continue;
            foreach (var behavior in def.Behaviors)
            {
                if (behavior is not DamageModifierStatusBehavior modifier) continue;
                var expected = modifier.operation switch
                {
                    DamageModifierOperation.Add => DamageModifierPhase.Add,
                    DamageModifierOperation.Multiply => DamageModifierPhase.Multiply,
                    _ => DamageModifierPhase.Final,
                };
                Assert.That(modifier.DamagePhase, Is.EqualTo(expected), path);
            }
        }
    }
}

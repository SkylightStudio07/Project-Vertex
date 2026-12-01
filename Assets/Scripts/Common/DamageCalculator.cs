using System.Collections.Generic;

// 피해 파이프라인 유틸.
// DamageInfo.Source(공격자) 패시브 → target 패시브 → TakeDamage 순으로 실행.
//
// 계산 순서 (상태를 얻은 순서와 무관하다):
//   카드 수치(기본 + 스케일 + 카드 보너스)
//   → 공격자: 덧셈(힘 · 활력 · 죄와 벌) → 곱셈(약화 · 응축) → 무효 · 상한
//   → 플레이어 카드 피해 배율(다음 공격 카드 강화 등)
//   → 방어자: 덧셈(제압 · 압박감) → 곱셈(취약) → 무효 · 상한(버퍼 · 무형)
//   → 방어도 → HP
// 곱셈은 단계마다 반올림한다.
public static class DamageCalculator
{
    private static readonly DamageModifierPhase[] Phases =
        { DamageModifierPhase.Add, DamageModifierPhase.Multiply, DamageModifierPhase.Final };

    // 공격자 쪽 보정. 미리보기(preview)는 상태를 소모하지 않는다
    public static DamageInfo ApplyOutgoing(DamageInfo info, IReadOnlyList<IPassiveLogic> passives, BattleState state, bool preview = false)
    {
        if (passives == null) return info;
        foreach (var phase in Phases)
            for (int i = 0; i < passives.Count; i++)
                info = preview ? passives[i].PreviewOutgoingDamage(info, state, phase)
                               : passives[i].ModifyOutgoingDamage(info, state, phase);
        return info;
    }

    // 방어자 쪽 보정
    public static DamageInfo ApplyIncoming(DamageInfo info, IReadOnlyList<IPassiveLogic> passives, BattleState state, bool preview = false)
    {
        if (passives == null) return info;
        foreach (var phase in Phases)
            for (int i = 0; i < passives.Count; i++)
                info = preview ? passives[i].PreviewIncomingDamage(info, state, phase)
                               : passives[i].ModifyIncomingDamage(info, state, phase);
        return info;
    }

    public static bool Resolve(DamageInfo info, ICombatant target, BattleState state, CardContext originContext = null)
    {
        // 1. 공격자 패시브 (Weak, Strength 등) — Source가 null이면 환경 피해
        if (info.Source != null)
        {
            info = ApplyOutgoing(info, info.Source.Passives, state);
            info.Source.RemoveExpiredPassives();
            // 1-1. 플레이어 카드 피해 배율 — 공격자 보정이 모두 끝난 뒤 곱한다 (다음 공격 카드 강화 등)
            info = AmmoStatusEvents.ApplyDamageMultiplier(info, originContext);
        }

        // 2. 방어자 패시브 (Vulnerable 등)
        info = ApplyIncoming(info, target.Passives, state);
        target.RemoveExpiredPassives();

        // 3. 블록 흡수 + HP 감소 (TakeDamage 내부에서 처리)
        int hpBefore = target.HP;
        target.TakeDamage(info);
        bool killed = hpBefore > 0 && target.IsDead;
        int actualDamage = System.Math.Max(0, hpBefore - target.HP);
        if (actualDamage <= 0) return killed;

        target.Statuses.NotifyAfterDamageTaken(state, target, info.Source, actualDamage, originContext);

        if (info.Source == null) return killed;

        info.Source.Statuses.NotifyAfterDamageDealt(state, info.Source, target, actualDamage, originContext);
        return killed;
    }
}

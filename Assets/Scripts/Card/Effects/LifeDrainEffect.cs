// ============================================================
// filename   : LifeDrainEffect.cs
// 작성자    : ParkYeongseo
// 작성일    : 2026-10-15
// description   : 대상에게 피해를 주고 실제 감소한 HP만큼 시전자를 회복시키는 효과.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | GetDisplayValue의 입력을 CardContext 하나로 통일.
// 표시 계산에 필요한 전투 상태와 대상을 context에서 읽도록 변경하여 공통 설명 평가의 호출 형식과 일치시킴.
// ============================================================

using UnityEngine;

// 흡혈: 대상에게 피해를 주고, 실제로 깎인 체력만큼 시전자가 회복한다.
// 방어도에 막힌 만큼은 회복하지 않는다. 기획: Docs/기획/동료_스킬.md
[System.Serializable]
public class LifeDrainEffect : CardEffect
{
    public int amount;
    public EffectValue scaling;
    public EffectTargetSelector targets = EffectTargetSelector.PrimaryTarget;
    [Tooltip("방어도를 무시하고 체력에 바로 피해")]
    public bool piercing;

    public override void Execute(CardContext context)
    {
        if (context?.State == null || context.Source == null) return;

        int drained = 0;
        foreach (var target in targets.Resolve(context))
        {
            int resolved = amount + scaling.Evaluate(context, target);
            if (resolved <= 0) continue;
            int hpBefore = target.HP;
            DamageCalculator.Resolve(new DamageInfo(resolved, context.Source, piercing), target, context.State, context);
            drained += Mathf.Max(0, hpBefore - target.HP);
        }

        if (drained > 0 && !context.Source.IsDead) context.Source.Heal(drained);
    }

    public override int GetDisplayValue(string fieldName, int rawValue, CardContext context)
    {
        var state = context?.State;
        if (fieldName != nameof(amount) || state?.Player == null) return rawValue;
        var target = context.Target;

        var info = new DamageInfo(rawValue, state.Player, piercing);
        foreach (var passive in state.Player.Passives)
            info = passive.PreviewOutgoingDamage(info, state);
        if (target != null)
            foreach (var passive in target.Passives)
                info = passive.PreviewIncomingDamage(info, state);
        return info.Amount;
    }
}

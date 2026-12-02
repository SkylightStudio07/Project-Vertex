// ============================================================
// filename   : DamageEffect.cs
// 작성자    : ParkYeongseo
// 작성일    : 2026-05-04
// description   : 대상별 피해·타수·조건부 보너스를 계산하고 타격을 실행하는 카드 효과.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 표시 피해와 실제 피해 요청을 공통 평가 경로에 연결.
// GetDisplayValue는 CardContext를 받아 강화 평가 기준과 상태 변경 결과를 유지한 채 탄약 사용 후 피해를 예측.
// 공격자·대상 상태 보정은 CardEvaluation.PreviewDamage로 위임하여 설명문과 HP 미리보기가 같은 계산을 사용.
// 실제 타격은 CardEvaluation.DealDamage를 통해 기존 DamageCalculator로 전달하며, 환경 피해의 공격자 없음 규칙도 표시 계산에 반영.
// ============================================================

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class DamageEffect : CardEffect
{
    public int amount;
    public EffectValue scaling;
    [Tooltip("조건을 만족하는 증가량을 기본 피해에 더한 뒤 한 타격으로 처리합니다.")]
    public List<ConditionalDamageBonus> conditionalBonuses = new();
    public int hitCount = 1;
    [Tooltip("타수에 더할 값 (예: 대상의 취약 수치만큼 — 혈흔 폭발). 대상마다 공격 시작 때 한 번 계산")]
    public EffectValue hitCountScaling;
    public EffectTargetSelector targets = EffectTargetSelector.PrimaryTarget;
    public bool piercing;
    public bool environmentalDamage;
    public float hitInterval = 0.08f;
    [SerializeReference, SubclassPicker] public List<CardEffect> onKillEffects = new();
    [Tooltip("특효 속성. 대상이 이 중 하나라도 가지면 피해에 특효 배율을 한 번 곱한다 (카드 키워드 \"○○ 특효\"로 표시)")]
    public EnemyTrait effectiveAgainst;
    public const float EffectiveMultiplier = 1.2f; // 특효 배율 (기획: 2할)

    public override void Execute(CardContext context)
    {
        if (context?.State == null) return;
        foreach (var target in targets.Resolve(context))
        {
            int hits = HitsFor(context, target);
            for (int i = 0; i < hits && !target.IsDead; i++)
                DealDamage(context, target);
        }
    }

    // 타격 중에 상태가 바뀌어도(점혈로 취약이 붙는 등) 타수는 시작 때 값으로 고정
    public int HitsFor(CardContext context, ICombatant target)
        => Mathf.Max(0, hitCount + hitCountScaling.Evaluate(context, target));

    public override IEnumerator ExecuteCoroutine(CardContext context)
    {
        if ((hitCount <= 1 && hitCountScaling.source == EffectValueSource.None) || hitInterval <= 0f)
        {
            Execute(context);
            yield break;
        }
        if (context?.State == null) yield break;

        var delay = new WaitForSeconds(hitInterval);
        foreach (var target in targets.Resolve(context))
        {
            int hits = HitsFor(context, target);
            for (int i = 0; i < hits && !target.IsDead; i++)
            {
                DealDamage(context, target);
                if (i < hits - 1 && !target.IsDead) yield return delay;
            }
        }
    }

    public override int GetDisplayValue(string fieldName, int rawValue, CardContext context)
    {
        if (fieldName != nameof(amount) || context?.State?.Player == null) return rawValue;
        var previewContext = context.CreateAmmoPreview();
        var target = context.Target;
        int baseValue = GetRawAmount(previewContext, target);
        var info = new DamageInfo(baseValue, environmentalDamage ? null : previewContext.Source,
            piercing, previewContext.CardAmmoCost > 0);
        return CardEvaluation.PreviewDamage(info, target, previewContext).Amount;
    }

    public int GetRawAmount(CardContext context, ICombatant target)
    {
        int result = amount + scaling.Evaluate(context, target) + AmmoStatusEvents.DamageBonus(context);
        if (conditionalBonuses != null)
            foreach (var bonus in conditionalBonuses)
                if (bonus?.condition != null && bonus.condition.IsMet(context)) result += bonus.amount;
        if (result > 0 && EnemyTraits.HasAny(target, effectiveAgainst))
            result = Mathf.FloorToInt(result * EffectiveMultiplier);
        return result;
    }

    private void DealDamage(CardContext context, ICombatant target)
    {
        int resolvedAmount = GetRawAmount(context, target);
        if (resolvedAmount <= 0) return;
        bool isAmmoAttack = context.Card != null && context.Card.AmmoCost > 0;
        bool killed = CardEvaluation.DealDamage(
            new DamageInfo(resolvedAmount, environmentalDamage ? null : context.Source, piercing, isAmmoAttack),
            target,
            context);
        if (killed) EffectRunner.ExecuteImmediate(onKillEffects, context);
    }
}

[System.Serializable]
public class ConditionalDamageBonus
{
    [SerializeReference, SubclassPicker] public CardCondition condition;
    public int amount;
}

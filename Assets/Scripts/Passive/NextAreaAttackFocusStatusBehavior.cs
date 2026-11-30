using System;
using System.Collections.Generic;

[Serializable]
public sealed class NextAreaAttackFocusStatusBehavior : StatusBehavior
{
    public float multiplier = 2f;

    // 특정 상태를 공통 코드가 검사하는 대신, 상태가 자신의 변경 규칙을 제공한다.
    public override CardModifier CreateCardModifier(StatusInstance status, CardContext context)
    {
        if (status == null || status.IsExpired || context?.Card == null || context.Card.IsUnplayable
            || context.Card.Type != CardData.CardType.Attack || !HasAreaDamage(context.EffectsForModifiers, 0))
            return null;
        return new FocusedAttackModifier(UnityEngine.Mathf.Max(0f, multiplier));
    }

    public override void OnCardModifierCommitted(StatusInstance status, CardContext context)
        => status.RemoveAll();

    // 조건부·반복 효과 내부도 검사한다. 무작위 공격은 광역 공격으로 취급하지 않는다.
    private static bool HasAreaDamage(IReadOnlyList<CardEffect> effects, int depth)
    {
        if (effects == null || depth > 32) return false;
        foreach (var effect in effects)
        {
            if (effect is DamageEffect damage && damage.targets.mode == EffectTargetMode.AllOpponents)
                return true;
            if (effect is AmmoConsumeAllDamageEffect ammo && ammo.targets.mode == EffectTargetMode.AllOpponents)
                return true;
            if (effect is ConditionalEffect conditional && HasAreaDamage(conditional.effectsWhenMet, depth + 1))
                return true;
            if (effect is RepeatEffect repeat && repeat.count > 0 && HasAreaDamage(repeat.effects, depth + 1))
                return true;
        }
        return false;
    }

    private sealed class FocusedAttackModifier : CardModifier
    {
        private readonly float _multiplier;
        public FocusedAttackModifier(float multiplier) => _multiplier = multiplier;

        public override CardData.CardUseMode ModifyUseMode(CardData.CardUseMode current)
            => CardData.CardUseMode.SelectEnemy;
        public override EffectTargetMode ModifyTargetMode(EffectTargetMode current)
            => current == EffectTargetMode.AllOpponents ? EffectTargetMode.PrimaryTarget : current;
        public override float DamageMultiplier => _multiplier;
    }
}

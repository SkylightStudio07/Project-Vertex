// ============================================================
// filename   : CardEvaluation.cs
// 작성자    : Bai Kyungmin
// 작성일    : 2026-11-30
// description   : 카드 데이터와 상태 규칙으로 설명·사용 방식·대상·피해를 평가하는 공통 통로.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 카드 설명과 상태별 효과 평가를 담당하는 공통 통로 추가.
// 기존 CardData의 설명 토큰 치환·보정 수치 색상·특효 문구 구성을 이동하여 데이터와 표시 계산 책임을 분리.
// GetDescription·GetUseMode·GetTargetMode에서 상태가 제공한 변경 규칙을 사용해 표시와 실제 사용의 판정을 일치시킴.
// PreviewDamage로 피해 미리보기를 통일하고, DealDamage는 기존 DamageCalculator에 위임해 HP 차감·피해 이벤트를 유지.
// CreateContext에서 기본/강화 평가 기준을 지정하여 비교 설명이 현재 카드의 강화 여부에 영향을 받지 않도록 함.
// ============================================================

using System.Text.RegularExpressions;

// CardData + 현재 상태 → 표시/대상 선택/실행 결과를 만드는 공통 통로.
public static class CardEvaluation
{
    private const string BuffedValueColor = "#6FE38A";
    private const string DebuffedValueColor = "#FF6B5E";
    private const string EffectiveKeywordColor = "#0DB8F2";
    private static readonly Regex DescriptionToken = new(@"\{(\d+)\.([\w.]+)\}", RegexOptions.Compiled);

    public static CardContext CreateContext(CardData card, BattleState state,
        EnemyInstance target = null, bool? upgraded = null)
        => new()
        {
            Card = card, State = state, Target = target, AllEnemies = state?.Enemies,
            ModifierEffectsOverride = card?.EffectsOf(upgraded ?? card.isUpgraded),
            CardUpgradedOverride = upgraded,
        };

    public static string GetDescription(CardData card, BattleState state = null, EnemyInstance target = null)
        => card == null ? string.Empty : CardUpgradeHighlight.Describe(card, state, target);

    // 기본/강화 비교에서도 해당 단계의 효과와 비용으로 상태를 평가한다.
    public static string GetDescription(CardData card, bool upgraded, BattleState state, EnemyInstance target)
    {
        if (card == null) return string.Empty;
        var context = CreateContext(card, state, target, upgraded);
        string text = ResolveDescription(card, context);
        var traits = card.EffectiveTraitsOf(upgraded);
        if (traits == EnemyTrait.None) return text;
        string keyword = EnemyTraits.Label(traits) + " 특효";
        if (text.Contains(keyword)) return text;
        if (target != null && EnemyTraits.HasAny(target, traits) && MaterialArchive.TraitsRevealed(target.Data))
            keyword = $"<color={EffectiveKeywordColor}>{keyword}</color>";
        return string.IsNullOrEmpty(text) ? keyword + "." : keyword + ". " + text;
    }

    public static CardData.CardUseMode GetUseMode(CardData card, BattleState state)
        => GetUseMode(CreateContext(card, state));

    public static CardData.CardUseMode GetUseMode(CardContext context)
        => context?.Card == null ? CardData.CardUseMode.Unplayable
            : context.Modifiers.ResolveUseMode(context.Card.UseMode);

    public static EffectTargetMode GetTargetMode(EffectTargetMode mode, CardContext context)
        => context == null ? mode : context.Modifiers.ResolveTargetMode(mode);

    // 일반적인 적 선택 규칙을 사용한다. 특정 상태의 이름을 알 필요가 없다.
    public static bool IsValidEnemyTarget(EnemyInstance target, BattleState state)
        => target != null && state != null && !target.IsDead && state.Enemies.Contains(target)
            && !EnemyTargeting.IsProtected(target, state);

    // 설명문과 HP 감소 미리보기가 같은 보정 순서를 사용한다. 실제 상태를 소모하지 않는다.
    public static DamageInfo PreviewDamage(DamageInfo info, ICombatant target, CardContext context)
    {
        if (info.Source != null)
        {
            foreach (var passive in info.Source.Passives)
                info = passive.PreviewOutgoingDamage(info, context.State);
            info = AmmoStatusEvents.ApplyDamageMultiplier(info, context);
        }
        if (target != null)
            foreach (var passive in target.Passives)
                info = passive.PreviewIncomingDamage(info, context.State);
        return info;
    }

    // HP 차감·상태 이벤트는 기존 피해 계산기를 유지한다.
    public static bool DealDamage(DamageInfo info, ICombatant target, CardContext context)
        => DamageCalculator.Resolve(info, target, context.State, context);

    private static string ResolveDescription(CardData card, CardContext context)
    {
        if (string.IsNullOrEmpty(card.cardDescription)) return string.Empty;
        var effects = context.EffectsForModifiers;
        return DescriptionToken.Replace(card.cardDescription, match =>
        {
            if (!int.TryParse(match.Groups[1].Value, out int index) || index >= effects.Count) return match.Value;
            var effect = effects[index];
            if (effect == null) return match.Value;

            object value = effect;
            string finalFieldName = null;
            foreach (string memberName in match.Groups[2].Value.Split('.'))
            {
                if (value == null) return match.Value;
                var type = value.GetType();
                var field = type.GetField(memberName);
                if (field != null)
                {
                    value = field.GetValue(value);
                    finalFieldName = field.Name;
                    continue;
                }
                var property = type.GetProperty(memberName);
                if (property == null) return match.Value;
                value = property.GetValue(value);
                finalFieldName = property.Name;
            }
            if (value == null) return match.Value;
            if (value is EffectTargetSelector selector) return selector.GetDisplayText(context);
            if (context.State != null && value is int rawValue)
            {
                int shown = effect.GetDisplayValue(finalFieldName, rawValue, context);
                if (shown > rawValue) return $"<color={BuffedValueColor}>{shown}</color>";
                if (shown < rawValue) return $"<color={DebuffedValueColor}>{shown}</color>";
                return shown.ToString();
            }
            return value.ToString();
        });
    }
}

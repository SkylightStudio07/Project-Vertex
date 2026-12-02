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
    // 조립 순서: [선천성, 휘발성.] [○○ 특효.] 본문 [소멸, 보존.]
    // 특수 키워드(선천성·휘발성·소멸·보존)는 카드 자체의 상태 플래그로 자동 표기한다 — 설명문에 직접 적지 않는다.
    // (효과 문장 속의 "카드 1장을 소멸" 같은 표현은 키워드가 아니므로 설명문에 그대로 쓴다)
    public static string GetDescription(CardData card, bool upgraded, BattleState state, EnemyInstance target)
    {
        if (card == null) return string.Empty;
        var context = CreateContext(card, state, target, upgraded);
        string text = ResolveDescription(card, upgraded, context);
        text = PrependTraitKeyword(card, text, upgraded, target);

        var st = card.StateOf(upgraded);
        string front = JoinKeywords(st.isInnate ? "선천성" : null, st.isEthereal ? "휘발성" : null);
        // 파워는 플래그와 무관하게 항상 소멸하므로 소멸을 표시하지 않는다
        string back = JoinKeywords(st.isExhaust && card.Type != CardData.CardType.Power ? "소멸" : null, st.isRetain ? "보존" : null);

        var sb = new System.Text.StringBuilder();
        if (front != null) sb.Append(front);
        if (!string.IsNullOrEmpty(text)) { if (sb.Length > 0) sb.Append(' '); sb.Append(text); }
        if (back != null) { if (sb.Length > 0) sb.Append(' '); sb.Append(back); }
        return sb.ToString();
    }

    // 특효 키워드("생체·신비 특효")는 설명문 템플릿에 적혀 있지 않으면 앞에 자동으로 붙인다.
    // 겨냥 중인 적에게 특효가 걸리면 강조색(청록)으로 칠한다.
    private static string PrependTraitKeyword(CardData card, string text, bool upgraded, EnemyInstance target)
    {
        var traits = card.EffectiveTraitsOf(upgraded);
        if (traits == EnemyTrait.None) return text;
        string keyword = EnemyTraits.Label(traits) + " 특효";
        if (text.Contains(keyword)) return text;
        // 속성이 아직 공개되지 않은 적(기록 2편 전)에게는 강조하지 않는다 — 강조로 속성이 드러나므로
        if (target != null && EnemyTraits.HasAny(target, traits) && MaterialArchive.TraitsRevealed(target.Data))
            keyword = $"<color={EffectiveKeywordColor}>{keyword}</color>";
        return string.IsNullOrEmpty(text) ? keyword + "." : keyword + ". " + text;
    }

    // "소멸." / "소멸, 보존." — 키워드가 없으면 null
    private static string JoinKeywords(string first, string second)
    {
        if (first == null && second == null) return null;
        if (first == null || second == null) return (first ?? second) + ".";
        return first + ", " + second + ".";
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
            info = DamageCalculator.ApplyOutgoing(info, info.Source.Passives, context.State, preview: true);
            info = AmmoStatusEvents.ApplyDamageMultiplier(info, context);
        }
        if (target != null)
            info = DamageCalculator.ApplyIncoming(info, target.Passives, context.State, preview: true);
        return info;
    }

    // HP 차감·상태 이벤트는 기존 피해 계산기를 유지한다.
    public static bool DealDamage(DamageInfo info, ICombatant target, CardContext context)
        => DamageCalculator.Resolve(info, target, context.State, context);

    // 설명문 템플릿의 {인덱스.경로} 토큰을 해당 단계 이펙트의 수치로 바꾼다.
    // 강화로 문구가 바뀌는 카드는 upgradedDescription을 쓴다 (비어 있으면 기본 설명).
    private static string ResolveDescription(CardData card, bool upgraded, CardContext context)
    {
        string template = upgraded && card.HasUpgradedDescription ? card.upgradedDescription : card.cardDescription;
        if (string.IsNullOrEmpty(template)) return string.Empty;
        var effects = context.EffectsForModifiers;
        return DescriptionToken.Replace(template, match =>
        {
            if (!int.TryParse(match.Groups[1].Value, out int index) || index >= effects.Count) return match.Value;
            var effect = effects[index];
            if (effect == null) return match.Value; // 슬롯은 늘렸지만 아직 타입을 안 고른 빈 이펙트

            // 경로 조각이 숫자면 리스트 인덱스로 본다 — 조건부·처치 시 효과처럼 안쪽 리스트에 든 수치용.
            // 예) {1.OnMet.0.amount} (= effectsWhenMet), {0.conditionalBonuses.0.amount}
            // 보정 표시는 그 수치를 직접 가진 이펙트에 맡긴다 (조건부 안의 방어도면 그 BlockEffect의 민첩 보정).
            // 이펙트가 아닌 하위 객체의 수치(scaling.multiplier, conditionalBonuses.0.amount 등)는 원시값 그대로.
            object value = effect;
            CardEffect fieldOwner = null; // 마지막 필드를 직접 가진 이펙트
            string finalFieldName = null;
            foreach (string memberName in match.Groups[2].Value.Split('.'))
            {
                if (value == null) return match.Value;
                if (int.TryParse(memberName, out int listIndex))
                {
                    if (value is not System.Collections.IList list || listIndex < 0 || listIndex >= list.Count)
                        return match.Value;
                    value = list[listIndex];
                    fieldOwner = null;
                    finalFieldName = null;
                    continue;
                }

                var type = value.GetType();
                var field = type.GetField(CardData.TokenAliasToField(memberName));
                var property = field == null ? type.GetProperty(memberName) : null;
                if (field == null && property == null) return match.Value;
                fieldOwner = value as CardEffect;
                finalFieldName = field != null ? field.Name : property.Name;
                value = field != null ? field.GetValue(value) : property.GetValue(value);
            }
            if (value == null) return match.Value;
            if (value is EffectTargetSelector selector) return selector.GetDisplayText(context);
            if (context.State != null && value is int rawValue && fieldOwner != null)
            {
                // 힘·죄와 벌·민첩·약화 등 보정이 반영된 최종 수치. 보정으로 바뀐 값은 색으로 알려 준다(슬더스 방식)
                int shown = fieldOwner.GetDisplayValue(finalFieldName, rawValue, context);
                if (shown > rawValue) return $"<color={BuffedValueColor}>{shown}</color>";
                if (shown < rawValue) return $"<color={DebuffedValueColor}>{shown}</color>";
                return shown.ToString();
            }
            return value.ToString();
        });
    }
}

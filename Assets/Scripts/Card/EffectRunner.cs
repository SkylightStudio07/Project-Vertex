// ============================================================
// filename   : EffectRunner.cs
// 작성자    : xidsf
// 작성일    : 2026-09-07
// description   : 카드·적·아이템 효과를 순서대로 실행하고 피해 미리보기 정보를 수집하는 공통 실행기.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 공통 피해 평가 및 방어도 제거 효과의 미리보기 지원.
// CollectDamagePreview의 보정 계산을 CardEvaluation.PreviewDamage로 위임해 설명·HP 미리보기의 계산 순서를 통일.
// 피해 미리보기 타수를 hitCount 대신 HitsFor로 계산하여 상태에 따른 추가 타수를 반영.
// ClearBlockEffect 처리와 EffectPreview의 방어도 제거 시점 기록을 추가하여 제거 전후 피해 순서에 맞는 HP 감소량을 표시.
// 미리보기에서 실제 대상의 방어도를 변경하지 않도록 결과 정보에만 제거 시점을 기록.
// ============================================================

using System.Collections;
using System.Collections.Generic;

// 카드/적/아이템/이벤트가 공유하는 유일한 효과 실행 진입점.
public static class EffectRunner
{
    private const int MaxNestedDepth = 32;

    public static void ExecuteImmediate(IReadOnlyList<CardEffect> effects, CardContext context)
    {
        if (effects == null || context == null || context.ExecutionDepth >= MaxNestedDepth) return;
        context.ExecutionDepth++;
        try
        {
            foreach (var effect in effects) effect?.Execute(context);
        }
        finally
        {
            context.ExecutionDepth--;
        }
    }

    public static IEnumerator ExecuteSequence(IReadOnlyList<CardEffect> effects, CardContext context)
    {
        if (effects == null || context == null || context.ExecutionDepth >= MaxNestedDepth) yield break;
        context.ExecutionDepth++;
        try
        {
            foreach (var effect in effects)
                if (effect != null) yield return effect.ExecuteCoroutine(context);
        }
        finally
        {
            context.ExecutionDepth--;
        }
    }

    public static EffectPreview Preview(IReadOnlyList<CardEffect> effects, CardContext context)
    {
        var preview = new EffectPreview();
        CollectPreview(effects, context?.CreateAmmoPreview(), preview, 0);
        return preview;
    }

    private static void CollectPreview(
        IReadOnlyList<CardEffect> effects,
        CardContext context,
        EffectPreview preview,
        int depth)
    {
        if (effects == null || context == null || depth >= MaxNestedDepth) return;
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case ClearBlockEffect clear:
                    // Record the order without changing live combatants during preview.
                    foreach (var target in clear.targets.Resolve(context))
                        preview.MarkBlockCleared(target);
                    break;
                case ReloadAmmoEffect:
                    context.State?.ReloadAmmo(byCard: true);
                    break;
                case ChangeWeaponEffect change:
                    context.State?.ChangePlayerWeapon(change.weapon); // 미리보기 사본: 실제 장착과 같은 함수, 탄약 값만 바뀐다
                    break;
                case TemporaryMagazineEffect extend when context.State != null:
                    context.State.AddTemporaryMagazine(extend.amount);
                    break;
                case AddAmmoEffect gain when context.State != null:
                    context.State.GainAmmo(gain.amount + gain.scaling.Evaluate(context));
                    break;
                case AmmoConsumeAllDamageEffect consume when context.State != null:
                    int spent = context.State.ConsumeAmmo(context.State.Ammo, context);
                    if (spent > 0)
                    {
                        int amount = (consume.separateHits ? consume.damagePerAmmo : consume.damagePerAmmo * spent)
                                     + AmmoStatusEvents.DamageBonus(context);
                        int hits = consume.separateHits ? spent : 1;
                        foreach (var target in consume.targets.Resolve(context))
                            CollectDamagePreview(new DamageInfo(amount, context.Source, false, true),
                                target, hits, context, preview);
                    }
                    break;
                case DamageEffect damage:
                    foreach (var target in damage.targets.Resolve(context))
                    {
                        var info = new DamageInfo(
                            damage.GetRawAmount(context, target),
                            damage.environmentalDamage ? null : context.Source,
                            damage.piercing,
                            context.Card != null && context.Card.AmmoCost > 0);
                        CollectDamagePreview(info, target, damage.HitsFor(context, target), context, preview);
                    }
                    break;
                case ApplyStatusEffect status when status.status != null:
                    preview.Statuses.Add(status.status);
                    break;
                case ConditionalEffect conditional when conditional.condition != null &&
                                                       conditional.condition.IsMet(context):
                    CollectPreview(conditional.effectsWhenMet, context, preview, depth + 1);
                    break;
                case RepeatEffect repeat:
                    for (int i = 0; i < repeat.count; i++)
                        CollectPreview(repeat.effects, context, preview, depth + 1);
                    break;
            }
        }
    }

    private static void CollectDamagePreview(DamageInfo info, ICombatant target, int hits,
        CardContext context, EffectPreview preview)
    {
        info = CardEvaluation.PreviewDamage(info, target, context);
        int damagePerHit = System.Math.Max(0, info.Amount);
        // 서로 다른 피해량을 합친 경우에는 평균값을 타격당 피해로 표시하지 않는다.
        if (!preview.HasDamage) preview.DamagePerHit = damagePerHit;
        else if (preview.DamagePerHit != damagePerHit) preview.DamagePerHit = null;
        int dealt = damagePerHit * hits;
        preview.TotalDamage += dealt;
        preview.AddTargetDamage(target, dealt, info.IsPiercing);
        preview.HitCount += hits;
        preview.HasDamage = true;
    }
}

public sealed class EffectPreview
{
    public bool HasDamage;
    public int TotalDamage;
    public int? DamagePerHit;
    public int HitCount;
    public readonly List<StatusDefinition> Statuses = new();
    // Damage before the first clear still has to pass through the original block.
    private readonly Dictionary<ICombatant, (int normal, int piercing)> _damageBeforeBlockClear = new();

    public void MarkBlockCleared(ICombatant target)
    {
        if (target == null || _damageBeforeBlockClear.ContainsKey(target)) return;
        DamageByTarget.TryGetValue(target, out var before);
        _damageBeforeBlockClear[target] = before;
    }

    // 대상별 피해 (HP바 예상 피해 표시용). 관통 피해는 방어도를 무시하므로 따로 모은다.
    public readonly Dictionary<ICombatant, (int normal, int piercing)> DamageByTarget = new();

    public void AddTargetDamage(ICombatant target, int amount, bool piercing)
    {
        if (target == null || amount <= 0) return;
        DamageByTarget.TryGetValue(target, out var d);
        DamageByTarget[target] = piercing ? (d.normal, d.piercing + amount) : (d.normal + amount, d.piercing);
    }

    // 방어도를 먼저 깎고 남은 만큼 + 관통 피해 = 실제로 줄어들 HP
    public int GetHpLoss(ICombatant target, int block)
    {
        if (target == null || !DamageByTarget.TryGetValue(target, out var d)) return 0;
        if (_damageBeforeBlockClear.TryGetValue(target, out var before))
            return System.Math.Max(0, before.normal - System.Math.Max(0, block))
                + (d.normal - before.normal) + d.piercing;
        return System.Math.Max(0, d.normal - System.Math.Max(0, block)) + d.piercing;
    }
}

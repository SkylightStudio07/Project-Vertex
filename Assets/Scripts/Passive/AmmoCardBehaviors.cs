// ============================================================
// filename   : AmmoCardBehaviors.cs
// 작성자    : xidsf
// 작성일    : 2026-10-02
// description   : 탄약 관련 상태 이벤트와 플레이어 카드의 피해 보너스·배율을 처리하는 규칙 모음.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 카드 피해 배율 계산에 공통 변경 결과의 배율을 포함.
// DamageMultiplier의 시작값을 context.Modifiers.DamageMultiplier로 변경한 뒤 기존 상태 배율을 곱하도록 구성.
// 사용 확정 시 소모된 영거리 사격 등의 배율이 실제 공격과 미리보기에서 유지되도록 함.
// ============================================================

using System;
using System.Collections.Generic;

// 새 탄약 이벤트도 상태 정의의 Behavior를 통해 처리한다. 원본 SO에는 실행 상태를 저장하지 않는다.
public static class AmmoStatusEvents
{
    public static void Visit(BattleState state, Action<StatusInstance, StatusBehavior> action)
    {
        if (state?.Player == null) return;
        foreach (var passive in state.Player.Passives.ToArray())
            if (passive is StatusInstance status && !status.IsExpired && status.Definition != null)
                foreach (var behavior in status.Definition.Behaviors)
                    if (behavior != null) action(status, behavior);
    }

    public static int DamageBonus(CardContext context)
    {
        if (context?.State == null || context.TriggeringPassive != null || context.Source != context.State.Player) return 0;
        int bonus = context.NextAmmoDamageBonus;
        if (context.HasAmmoUsage) bonus += context.State.ShotDamageBonus; // 무기고 강화(한방형): 탄약을 쓴 공격만
        Visit(context.State, (status, behavior) => bonus += behavior.CardDamageBonus(status, context));
        return bonus;
    }

    // 플레이어 카드 피해 배율. DamageCalculator가 공격자 패시브(덧셈 보정) 다음에 곱한다.
    public static float DamageMultiplier(CardContext context)
    {
        if (context?.State == null || context.Card == null || context.TriggeringPassive != null || context.Source != context.State.Player) return 1f;
        float multiplier = context.Modifiers.DamageMultiplier;
        Visit(context.State, (status, behavior) => multiplier *= behavior.CardDamageMultiplier(status, context));
        return multiplier;
    }

    public static DamageInfo ApplyDamageMultiplier(DamageInfo info, CardContext context)
    {
        if (info.Amount <= 0 || info.Source == null) return info;
        float multiplier = DamageMultiplier(context);
        if (!UnityEngine.Mathf.Approximately(multiplier, 1f))
            info.Amount = UnityEngine.Mathf.RoundToInt(info.Amount * multiplier);
        return info;
    }

    // 카드 효과가 전부 끝난 뒤 BattleManager가 부른다. 소모된 상태는 바로 정리한다.
    public static void NotifyCardResolved(BattleState state, CardContext context)
    {
        if (state?.Player == null || context?.Card == null) return;
        Visit(state, (status, behavior) => behavior.OnCardResolved(status, context));
        state.Player.RemoveExpiredPassives();
    }
}

// 다음 공격 카드 피해 배율: 다음으로 사용하는 공격 카드의 모든 타격 피해에 multiplier를 곱한다.
// 덧셈 보정(활력·힘 등)을 모두 더한 뒤에 곱한다 (합 → 곱). 그 공격 카드의 효과가 모두 끝나면 소모된다.
// 무기 조건 등은 이 상태를 거는 카드 쪽(ConditionalEffect + PlayerWeaponCondition)에서 판정한다.
[Serializable]
public sealed class NextAttackCardMultiplierStatusBehavior : StatusBehavior
{
    public float multiplier = 2f;

    private static bool IsAttackCard(CardContext context) => context?.Card != null && context.Card.Type == CardData.CardType.Attack;

    public override float CardDamageMultiplier(StatusInstance status, CardContext context)
        => IsAttackCard(context) ? multiplier : 1f;

    public override void OnCardResolved(StatusInstance status, CardContext context)
    {
        if (IsAttackCard(context)) status.RemoveAll();
    }
}

// 영구 상태(파워류)는 스택 = 효과 수치다 (슬더스 방식). 같은 카드를 다시 쓰면 AddStack으로 수치가 합산된다.
// Potency는 스택이 남은 턴·남은 횟수를 뜻해서 두 번째 숫자가 필요한 상태(발포 준비 등)만 쓴다.

// 발포 준비 — 스택 = 남은 카드 수, Potency = 카드 한 장당 추가 피해.
// 탄약을 쓰는 카드 한 장마다 Potency만큼 더하고 스택을 1 소모한다 (강화로 amount 2면 "다음 두 카드").
// 상태 정의는 AddStack으로 둘 것 — 다시 얻으면 카드 수만 늘고 장당 피해는 그대로.
[Serializable]
public sealed class NextAmmoDamageStatusBehavior : StatusBehavior
{
    public override void OnAmmoSpent(StatusInstance status, CardContext context, int spent, bool first, bool firstConsumption, bool preview)
    {
        if (!firstConsumption) return;
        context.NextAmmoDamageBonus += status.Potency;
        if (!preview) status.ReduceMagnitude(1);
    }
}

// 사선 이탈 — 스택 = 탄약 사용 시 얻는 방어도
[Serializable]
public sealed class AmmoSpentBlockStatusBehavior : StatusBehavior
{
    public bool perAmmo;
    public bool expiresAtTurnEnd;
    public override void OnAmmoSpent(StatusInstance status, CardContext context, int spent, bool first, bool firstConsumption, bool preview)
    {
        int amount = status.Stacks * (perAmmo ? spent : 1);
        if (preview) context.PreviewPlayerBlockGain(amount);
        else context.State.Player.AddBlock(amount);
    }
    public override void OnTurnEnd(StatusInstance status, CardContext context, ICombatant owner)
    {
        if (expiresAtTurnEnd) status.RemoveAll();
    }
}

[Serializable]
public sealed class OnReloadEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnReload(StatusInstance status, CardContext context)
        => Execute(CardContext.CreatePassiveContext(context.State, context.State.Player, null, status, parent: context));
}

// 권총 속사 준비 — 스택 = 다음 탄약 사용 카드의 에너지 감소량.
// 이번 턴 한정 1회성: 탄약을 쓰는 카드를 내거나 턴이 끝나면 통째로 사라진다 (그래서 정의상 지속은 Permanent로 두고 여기서 지운다).
// 사라지기 전에 다시 얻으면 AddStack으로 감소량이 합산된다 (두 번 쓰면 -2).
[Serializable]
public sealed class NextAmmoDiscountStatusBehavior : StatusBehavior
{
    public override CardPlayCost ModifyCardPlayCost(StatusInstance status, CardPlayCost cost, CardContext context)
    {
        if (cost.Ammo > 0 || cost.Ammo == 0 && context?.State?.Ammo > 0 && UsesAllAmmo(context.Card?.ActiveEffects))
            cost.Energy = Math.Max(0, cost.Energy - status.Stacks);
        return cost;
    }
    private static bool UsesAllAmmo(IReadOnlyList<CardEffect> effects)
    {
        if (effects == null) return false;
        foreach (var effect in effects) if (effect is AmmoConsumeAllDamageEffect) return true;
        return false;
    }
    public override void OnAmmoSpent(StatusInstance status, CardContext context, int spent, bool first, bool firstConsumption, bool preview)
    {
        if (!preview && firstConsumption) status.RemoveAll();
    }
    public override void OnTurnEnd(StatusInstance status, CardContext context, ICombatant owner) => status.RemoveAll();
}

// 화력전개 — 한 턴에 카드로 쓴 탄약이 threshold개에 닿으면 효과 발동 (턴마다 한 번).
// 스택 = 효과 배수: 효과 쪽에서 TriggerStatusStacks로 읽는다 (같은 파워를 두 번 쓰면 두 배).
// 탄약 비용을 내는 순간 발동하므로, 그 카드의 피해에도 바로 반영된다 (연사 한 번에 힘이 먼저 오른다).
[Serializable]
public sealed class AmmoSpentThresholdEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    [UnityEngine.Min(1)] public int threshold = 3;

    public override void OnAmmoSpent(StatusInstance status, CardContext context, int spent, bool first, bool firstConsumption, bool preview)
    {
        if (preview || context?.State == null || status.WasUsedThisTurn(this)) return;
        if (context.State.AmmoSpentThisTurn < threshold) return;
        status.MarkUsedThisTurn(this);
        Execute(CardContext.CreatePassiveContext(context.State, context.State.Player, null, status, parent: context));
    }
}

// 전술방패 — 턴 종료 시 남은 탄약 1개당 스택만큼 방어도를 얻는다
[Serializable]
public sealed class AmmoLeftBlockStatusBehavior : StatusBehavior
{
    public override void OnTurnEnd(StatusInstance status, CardContext context, ICombatant owner)
    {
        var state = context?.State;
        if (state?.Player == null || owner != state.Player) return;
        int amount = state.Ammo * status.Stacks;
        if (amount > 0) state.Player.AddBlock(amount);
    }
}

// 제압 — 이 상태가 걸린 대상은 공격에 맞을 때마다 스택만큼 피해를 더 받는다 (타격마다. 연사는 세 번 받는다).
// 공격자가 없는 피해(화상 등 지속 피해)에는 붙지 않는다. 주인의 턴이 끝나면 사라진다 —
// 플레이어 턴에 건 상태가 이어지는 적 턴 끝에 지워지므로 "이번 턴 동안"이 된다. 정의의 지속은 Permanent로 둘 것 (스택 = 수치).
[Serializable]
public sealed class IncomingHitBonusStatusBehavior : StatusBehavior
{
    public override DamageInfo ModifyIncomingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview)
    {
        if (info.Amount > 0 && info.Source != null) info.Amount += status.Stacks;
        return info;
    }

    public override void OnTurnEnd(StatusInstance status, CardContext context, ICombatant owner) => status.RemoveAll();
}

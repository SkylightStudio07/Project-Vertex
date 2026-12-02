// ============================================================
// filename   : StatusBehavior.cs
// 작성자    : xidsf
// 작성일    : 2026-09-07
// description   : StatusDefinition에 조합되는 상태별 보정·이벤트 동작의 기반 클래스.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 상태가 카드 변경 규칙을 제공할 수 있는 공통 확장 메소드 추가.
// CreateCardModifier는 미리보기와 실제 사용에 적용할 변경 결과를 반환하며, 기본 구현은 적용 없음.
// OnCardModifierCommitted는 해당 규칙이 적용된 카드의 사용 성공을 알리는 메소드로 일회성 상태 소모에 사용.
// 새 카드 변경 상태를 추가할 때 CardData·CardView 등의 공통 코드에 상태별 조건문이 늘어나지 않도록 함.
// ============================================================

using System;
using System.Collections.Generic;
using UnityEngine;

// StatusDefinition에 조합되는 규칙. 런타임 값은 반드시 StatusInstance에 저장한다.
[Serializable]
public abstract class StatusBehavior
{
    // 미리보기와 실제 사용이 공유하는 카드 변경 규칙. 생성 중에는 상태를 변경하지 않는다.
    public virtual CardModifier CreateCardModifier(StatusInstance status, CardContext context) => null;
    public virtual void OnCardModifierCommitted(StatusInstance status, CardContext context) { }
    public virtual void OnReload(StatusInstance status, CardContext context) { }
    public virtual void OnAmmoSpent(StatusInstance status, CardContext context, int spent, bool first, bool firstConsumption, bool preview) { }
    public virtual int CardDamageBonus(StatusInstance status, CardContext context) => 0;
    // 플레이어 카드 피해에 곱하는 배율. 공격자 패시브의 덧셈 보정(힘 등)까지 모두 끝난 뒤 적용된다 (합 → 곱)
    public virtual float CardDamageMultiplier(StatusInstance status, CardContext context) => 1f;
    // 플레이어 카드의 효과가 전부 실행된 뒤 (OnCardPlayed는 효과 실행 전에 불린다)
    public virtual void OnCardResolved(StatusInstance status, CardContext context) { }
    public virtual void OnBattleStart(StatusInstance status, CardContext context, ICombatant owner) { }
    public virtual void OnTurnStart(StatusInstance status, CardContext context, ICombatant owner) { }
    public virtual void OnTurnEnd(StatusInstance status, CardContext context, ICombatant owner) { }
    public virtual void OnEnemyActionEnd(StatusInstance status, CardContext context, EnemyAction action) { }
    public virtual void OnIncomingEnemyActionEnd(StatusInstance status, CardContext context, EnemyAction action) { }
    public virtual void OnDeath(StatusInstance status, CardContext context, ICombatant owner) { }
    public virtual void OnCardPlayed(StatusInstance status, CardContext context, ICombatant owner) { }
    // 이 규칙의 피해 보정이 계산되는 단계. 더하는 규칙은 그대로 두고, 곱하거나 0 · 상한으로 만드는 규칙만 바꾼다
    public virtual DamageModifierPhase DamagePhase => DamageModifierPhase.Add;
    public virtual DamageInfo ModifyOutgoingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview) => info;
    public virtual DamageInfo ModifyIncomingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview) => info;
    public virtual int ModifyBlockGain(StatusInstance status, int amount, ICombatant owner) => amount;
    public virtual CardPlayCost ModifyCardPlayCost(StatusInstance status, CardPlayCost cost, CardContext context) => cost;
    public virtual bool AllowsCardPlay(StatusInstance status, CardContext context) => true;
    public virtual void OnAfterDamageTaken(StatusInstance status, CardContext context, ICombatant owner) { }
    // 실제 피해로 방어도가 파괴되었을 때 호출한다. 턴 시작의 초기화에는 호출하지 않는다.
    public virtual void OnBlockBroken(StatusInstance status, ICombatant owner) { }
    public virtual void OnAfterDamageDealt(StatusInstance status, CardContext context, ICombatant owner) { }
    // 이 상태의 주인이 다른 상태를 새로 얻었을 때 (ApplyStatusEffect로 부여된 경우)
    public virtual void OnStatusGained(StatusInstance status, CardContext context, ICombatant owner, StatusDefinition gained, int amount) { }
}

[Serializable]
public sealed class BlockBreakInterruptStatusBehavior : StatusBehavior
{
    [Tooltip("방어도가 파괴되었을 때 교체할 예정 행동")]
    public EnemyAction expectedAction;
    [Tooltip("기존 행동 대신 이번 행동 기회에 실행할 행동")]
    public EnemyAction replacementAction;

    public override void OnBlockBroken(StatusInstance status, ICombatant owner)
    {
        if (status.IsExpired || owner is not EnemyInstance enemy) return;

        if (enemy.TryReplaceCurrentAction(expectedAction, replacementAction))
            status.RemoveAll(); // 한 번 발동하면 소모한다.
    }
}

public enum DamageModifierSide { Outgoing, Incoming }
// Cap: 피해를 constantAmount 이하로 제한 (알케미스트 '시야 차단' — 받는 피해 1). 에셋에 정수로 저장되므로 새 항목은 끝에
public enum DamageModifierOperation { Add, Multiply, Nullify, Cap }
// 피해 보정 단계. 상태를 얻은 순서와 상관없이 덧셈(힘 · 제압) → 곱셈(약화 · 취약) → 무효 · 상한(버퍼 · 무형) 순으로 계산한다
public enum DamageModifierPhase { Add, Multiply, Final }
public enum StatusMagnitudeSource { Constant, Stacks, Potency, SecondaryPotency }

[Serializable]
public sealed class CardBloodCostStatusBehavior : StatusBehavior
{
    public bool convertEnergyCost = true;
    public bool convertAmmoCost = true;
    public int hpPerEnergy = 1;
    public int hpPerAmmo = 1;
    public StatusMagnitudeSource flatHpCostSource = StatusMagnitudeSource.Constant;
    public int constantFlatHpCost;
    public bool attackCardsOnly;

    public override CardPlayCost ModifyCardPlayCost(StatusInstance status, CardPlayCost cost, CardContext context)
    {
        if (context?.Card == null) return cost;
        if (attackCardsOnly && context.Card.Type != CardData.CardType.Attack) return cost;

        int hpCost = ResolveFlatHpCost(status);
        if (convertEnergyCost)
        {
            hpCost += cost.Energy * Math.Max(0, hpPerEnergy);
            cost.Energy = 0;
        }

        if (convertAmmoCost)
        {
            hpCost += cost.Ammo * Math.Max(0, hpPerAmmo);
            cost.Ammo = 0;
        }

        if (hpCost > 0) cost.Hp += hpCost;
        return cost;
    }

    private int ResolveFlatHpCost(StatusInstance status) => flatHpCostSource switch
    {
        StatusMagnitudeSource.Stacks => Math.Abs(status.Stacks),
        StatusMagnitudeSource.Potency => Math.Abs(status.Potency),
        StatusMagnitudeSource.SecondaryPotency => Math.Abs(status.SecondaryPotency),
        _ => Math.Max(0, constantFlatHpCost),
    };
}

[Serializable]
public sealed class DamageModifierStatusBehavior : StatusBehavior
{
    public DamageModifierSide side;
    public DamageModifierOperation operation;
    public StatusMagnitudeSource magnitudeSource = StatusMagnitudeSource.Constant;
    public int constantAmount;
    public float multiplier = 1f;
    public bool ammoAttacksOnly;
    public bool oncePerTurn;
    [Min(0)] public int consumeStacksOnApply;

    public override DamageModifierPhase DamagePhase => operation switch
    {
        DamageModifierOperation.Add => DamageModifierPhase.Add,
        DamageModifierOperation.Multiply => DamageModifierPhase.Multiply,
        _ => DamageModifierPhase.Final,
    };

    public override DamageInfo ModifyOutgoingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview)
        => side == DamageModifierSide.Outgoing ? Apply(status, info, preview) : info;

    public override DamageInfo ModifyIncomingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview)
        => side == DamageModifierSide.Incoming ? Apply(status, info, preview) : info;

    private DamageInfo Apply(StatusInstance status, DamageInfo info, bool preview)
    {
        if (info.Amount <= 0 || ammoAttacksOnly && !info.IsAmmoAttack) return info;
        if (oncePerTurn && status.WasUsedThisTurn(this)) return info;

        switch (operation)
        {
            case DamageModifierOperation.Add:
                info.Amount += ResolveMagnitude(status);
                break;
            case DamageModifierOperation.Multiply:
                info.Amount = Mathf.RoundToInt(info.Amount * multiplier);
                break;
            case DamageModifierOperation.Nullify:
                info.Amount = 0;
                break;
            case DamageModifierOperation.Cap:
                info.Amount = Mathf.Min(info.Amount, Mathf.Max(0, ResolveMagnitude(status)));
                break;
        }

        if (!preview)
        {
            if (oncePerTurn) status.MarkUsedThisTurn(this);
            if (consumeStacksOnApply > 0) status.ReduceMagnitude(consumeStacksOnApply);
        }
        return info;
    }

    private int ResolveMagnitude(StatusInstance status) => magnitudeSource switch
    {
        StatusMagnitudeSource.Stacks => status.Stacks,
        StatusMagnitudeSource.Potency => status.Potency,
        StatusMagnitudeSource.SecondaryPotency => status.SecondaryPotency,
        _ => constantAmount,
    };
}

// 이 상태를 가진 쪽의 공격이 방어도를 일부 관통한다 (예: 카리나 '천부적 살인술' 25%)
[Serializable]
public sealed class BlockPierceStatusBehavior : StatusBehavior
{
    [Range(0f, 1f)] public float percent = 0.25f;

    public override DamageInfo ModifyOutgoingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview)
    {
        if (info.Source != null) info.PiercePercent = Mathf.Max(info.PiercePercent, percent);
        return info;
    }
}

[Serializable]
public sealed class BlockModifierStatusBehavior : StatusBehavior
{
    public StatusMagnitudeSource magnitudeSource = StatusMagnitudeSource.Stacks;
    public int constantAmount;

    public override int ModifyBlockGain(StatusInstance status, int amount, ICombatant owner)
        => amount + (magnitudeSource switch
        {
            StatusMagnitudeSource.Stacks => status.Stacks,
            StatusMagnitudeSource.Potency => status.Potency,
            StatusMagnitudeSource.SecondaryPotency => status.SecondaryPotency,
            _ => constantAmount,
        });
}

[Serializable]
public abstract class TriggeredEffectsStatusBehavior : StatusBehavior
{
    [SerializeReference, SubclassPicker] public List<CardEffect> effects = new();

    protected void Execute(CardContext context)
    {
        EffectRunner.ExecuteImmediate(effects, context);
    }
}

[Serializable]
public sealed class OnBattleStartEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnBattleStart(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

// 주인이 지정한 상태를 얻을 때마다 효과 발동 (알케미스트 '동귀어진' — 자신이 중독될 때마다 적에게 중독 1)
[Serializable]
public sealed class OnStatusGainedEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public StatusDefinition watchedStatus;

    public override void OnStatusGained(StatusInstance status, CardContext context, ICombatant owner, StatusDefinition gained, int amount)
    {
        if (gained != null && gained == watchedStatus && amount > 0) Execute(context);
    }
}

// 다음에 쓰는 '지정 상태를 부여하는 카드' 1장의 에너지 코스트를 0으로 (알케미스트 '촉매 반응' — 다음 중독 카드)
[Serializable]
public sealed class NextStatusCardFreeStatusBehavior : StatusBehavior
{
    public StatusDefinition cardAppliesStatus;

    public override CardPlayCost ModifyCardPlayCost(StatusInstance status, CardPlayCost cost, CardContext context)
    {
        if (Matches(context?.Card)) cost.Energy = 0;
        return cost;
    }

    public override void OnCardPlayed(StatusInstance status, CardContext context, ICombatant owner)
    {
        if (Matches(context?.Card)) status.RemoveAll();
    }

    private bool Matches(CardData card)
    {
        if (card == null || cardAppliesStatus == null || card.ActiveEffects == null) return false;
        foreach (var effect in card.ActiveEffects)
            if (effect is ApplyStatusEffect apply && apply.status == cardAppliesStatus && apply.operation == StatusStackOperation.Add) return true;
        return false;
    }
}

[Serializable]
public sealed class OnTurnStartEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnTurnStart(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

// N턴마다 효과 발동. 스택이 "발동까지 남은 턴"이다 (턴 시작마다 1씩 줄고, 1에서 발동 후 interval로 되돌아감).
// 상태 정의의 durationPolicy는 Permanent로 둘 것 (스택이 0이 되어 사라지지 않게).
[Serializable]
public sealed class CountdownEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    [Min(1)] public int interval = 3;

    public override void OnTurnStart(StatusInstance status, CardContext context, ICombatant owner)
    {
        if (status.Stacks <= 1)
        {
            Execute(context);
            status.SetMagnitude(interval);
        }
        else status.ReduceMagnitude(1);
    }
}

[Serializable]
public sealed class OnTurnEndEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnTurnEnd(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

// 실제 적 행동을 완료했을 때만 발동한다. 기절로 건너뛴 턴에는 발동하지 않는다.
[Serializable]
public sealed class OnEnemyActionEndEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnEnemyActionEnd(StatusInstance status, CardContext context, EnemyAction action)
    {
        if (action != null) Execute(context);
    }
}

[Serializable]
public sealed class OnDeathEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnDeath(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

[Serializable]
public sealed class OnCardPlayedEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnCardPlayed(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

[Serializable]
public sealed class AfterDamageTakenEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnAfterDamageTaken(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

[Serializable]
public sealed class AfterDamageDealtEffectsStatusBehavior : TriggeredEffectsStatusBehavior
{
    public override void OnAfterDamageDealt(StatusInstance status, CardContext context, ICombatant owner)
        => Execute(context);
}

// 같은 전투에 다른 적이 살아 있는 동안 지정 · 광역 · 무작위 대상에서 빠지고 피해도 받지 않는다 (포이어발체 '포격 엄호').
// 지정 제외는 EnemyTargeting / EffectTargetSelector가 맡고, 여기서는 그 밖의 경로로 들어오는 피해를 막는다.
// EnemyData.startingStatuses로 붙일 것 (Source가 주인이어야 한다). 혼자 남으면 BattleManager가 상태를 지운다.
[Serializable]
public sealed class ProtectedByAlliesStatusBehavior : StatusBehavior
{
    // 피해를 0으로 만드는 규칙이라 마지막 단계에서 계산한다 (뒤에 붙는 덧셈이 되살리지 못하게)
    public override DamageModifierPhase DamagePhase => DamageModifierPhase.Final;

    public override void OnBattleStart(StatusInstance status, CardContext context, ICombatant owner)
    {
        if (owner is EnemyInstance enemy && !EnemyTargeting.HasLivingAlly(enemy, context?.State)) status.RemoveAll();
    }

    public override DamageInfo ModifyIncomingDamage(StatusInstance status, DamageInfo info, BattleState state, bool preview)
    {
        if (status.Source is EnemyInstance owner && EnemyTargeting.HasLivingAlly(owner, state)) info.Amount = 0;
        return info;
    }
}

// 한 턴에 손으로 낼 수 있는 카드 수 제한. 스택이 최대 장수다 (예: 전술 대형 전환 — 3장, 강화 4장).
// 상태 정의의 durationPolicy는 Permanent로 둘 것.
[Serializable]
public sealed class CardPlayLimitStatusBehavior : StatusBehavior
{
    public override bool AllowsCardPlay(StatusInstance status, CardContext context)
        => context?.State == null || context.State.CardsPlayedThisTurn < status.Stacks;
}

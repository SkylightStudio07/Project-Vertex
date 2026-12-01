using System;

[System.Serializable]
public abstract class CardCondition
{
    public abstract bool IsMet(CardContext context);

    public virtual bool IsMet(BattleState state, CardData card, EnemyInstance target = null)
    {
        var context = new CardContext
        {
            State = state,
            Card = card,
            Target = target,
            AllEnemies = state?.Enemies,
        }.CreateAmmoPreview();
        // 기존 자원 조건의 사용 전 조회 의미는 유지하고 초탄/막탄 예측만 공유한다.
        context.State = state;
        return IsMet(context);
    }

    protected static bool Compare(int left, IntComparison comparison, int right)
    {
        return comparison switch
        {
            IntComparison.LessThan => left < right,
            IntComparison.LessOrEqual => left <= right,
            IntComparison.Equal => left == right,
            IntComparison.GreaterOrEqual => left >= right,
            IntComparison.GreaterThan => left > right,
            _ => false,
        };
    }
}

public enum IntComparison
{
    LessThan,
    LessOrEqual,
    Equal,
    GreaterOrEqual,
    GreaterThan,
}

// 대상(선택한 적)이 나열한 속성 중 하나라도 가지면. 피해 외 특효(관통·상태 부여 등)를 ConditionalEffect로 걸 때 쓴다
[Serializable]
public class TargetTraitCondition : CardCondition
{
    public EnemyTrait traits;
    public override bool IsMet(CardContext context) => EnemyTraits.HasAny(context?.PrimaryTarget, traits);
}

// 지정한 카드가 소멸 더미에 있으면 (같은 기본 이름 기준 — 전투 중 복사본도 잡는다). 예: 회수
[Serializable]
public class ExhaustPileHasCardCondition : CardCondition
{
    public CardData card;
    public override bool IsMet(CardContext context)
    {
        var pile = context?.State?.ExhaustPile;
        if (card == null || pile == null) return false;
        foreach (var c in pile)
            if (c != null && c.BaseCardName == card.BaseCardName) return true;
        return false;
    }
}

// 지금 낸 카드가 지정한 카드인지 (같은 기본 이름 기준). 상태의 '카드를 낼 때' 효과를 특정 카드로 좁힐 때. 예: 로테이션
[Serializable]
public class PlayedCardCondition : CardCondition
{
    public CardData card;
    public override bool IsMet(CardContext context)
        => card != null && context?.Card != null && context.Card.BaseCardName == card.BaseCardName;
}

[Serializable]
[Obsolete("초탄·막탄은 카드 조건으로 쓰지 않는다. 기존 데이터 호환용 (legacy).")]
public class FirstAmmoUseCondition : CardCondition
{
    public override bool IsMet(CardContext context) => context?.IsFirstAmmoUse == true;
}

[Serializable]
[Obsolete("초탄·막탄은 카드 조건으로 쓰지 않는다. 기존 데이터 호환용 (legacy).")]
public class LastAmmoUseCondition : CardCondition
{
    public override bool IsMet(CardContext context) => context?.IsLastAmmoUse == true;
}

[Serializable]
public class PlayerGainedBlockCondition : CardCondition
{
    public override bool IsMet(CardContext context) => context?.PlayerGainedBlockThisTurn == true;
}

[System.Serializable]
public class AlwaysCondition : CardCondition
{
    public override bool IsMet(CardContext context) => true;
}

[System.Serializable]
public class PlayerAmmoCondition : CardCondition
{
    public IntComparison comparison = IntComparison.LessOrEqual;
    public int amount;

    public override bool IsMet(CardContext context)
    {
        if (context.State == null) return false;
        return Compare(context.State.Ammo, comparison, amount);
    }
}

[System.Serializable]
public class PlayerEnergyCondition : CardCondition
{
    public IntComparison comparison = IntComparison.LessOrEqual;
    public int amount;

    public override bool IsMet(CardContext context)
    {
        if (context.State == null) return false;
        return Compare(context.State.Energy, comparison, amount);
    }
}

[System.Serializable]
public class PlayerWeaponCondition : CardCondition
{
    public WeaponData weapon;

    public override bool IsMet(CardContext context)
    {
        return weapon != null && context?.State?.CurrentWeapon == weapon;
    }
}

[System.Serializable]
public class PlayerLostHpThisTurnCondition : CardCondition
{
    public bool expected = true;

    public override bool IsMet(CardContext context)
    {
        if (context.State == null) return false;
        return context.State.PlayerLostHpThisTurn == expected;
    }
}

[System.Serializable]
public class HasStatusCondition : CardCondition
{
    public EffectTargetSelector targets = EffectTargetSelector.PrimaryTarget;
    public StatusDefinition status;
    public int minimumMagnitude = 1;

    public override bool IsMet(CardContext context)
    {
        foreach (var target in targets.Resolve(context))
            if (target.Statuses.Has(status, minimumMagnitude)) return true;
        return false;
    }
}

[System.Serializable]
public class HasStatusDispositionCondition : CardCondition
{
    public EffectTargetSelector targets = EffectTargetSelector.PrimaryTarget;
    public StatusDisposition disposition = StatusDisposition.Debuff;
    public int minimumMagnitude = 1;

    public override bool IsMet(CardContext context)
    {
        foreach (var target in targets.Resolve(context))
            if (target.Statuses.HasDisposition(disposition, minimumMagnitude)) return true;
        return false;
    }
}

public enum CombatantValue
{
    Hp,
    MissingHp,
    Block,
    StatusStacks,
    DebuffStacks,
    BuffStacks,
}

[System.Serializable]
public class CombatantValueCondition : CardCondition
{
    public EffectTargetSelector targets = EffectTargetSelector.PrimaryTarget;
    public CombatantValue value;
    public StatusDefinition status;
    public IntComparison comparison;
    public int amount;

    public override bool IsMet(CardContext context)
    {
        foreach (var target in targets.Resolve(context))
        {
            int current = value switch
            {
                CombatantValue.Hp => target.HP,
                CombatantValue.MissingHp => Math.Max(0, target.MaxHP - target.HP),
                CombatantValue.Block => target.Block,
                CombatantValue.StatusStacks => target.Statuses.GetMagnitude(status),
                CombatantValue.DebuffStacks => target.Statuses.GetTotalMagnitude(StatusDisposition.Debuff),
                CombatantValue.BuffStacks => target.Statuses.GetTotalMagnitude(StatusDisposition.Buff),
                _ => 0,
            };
            if (Compare(current, comparison, amount)) return true;
        }
        return false;
    }
}

[System.Serializable]
public class AllConditions : CardCondition
{
    [UnityEngine.SerializeReference, SubclassPicker] public System.Collections.Generic.List<CardCondition> conditions = new();

    public override bool IsMet(CardContext context)
    {
        if (conditions.Count == 0) return false;
        foreach (var condition in conditions)
            if (condition == null || !condition.IsMet(context)) return false;
        return true;
    }
}

[System.Serializable]
public class AnyCondition : CardCondition
{
    [UnityEngine.SerializeReference, SubclassPicker] public System.Collections.Generic.List<CardCondition> conditions = new();

    public override bool IsMet(CardContext context)
    {
        foreach (var condition in conditions)
            if (condition != null && condition.IsMet(context)) return true;
        return false;
    }
}

[System.Serializable]
public class NotCondition : CardCondition
{
    [UnityEngine.SerializeReference, SubclassPicker] public CardCondition condition;
    public override bool IsMet(CardContext context) => condition != null && !condition.IsMet(context);
}

// 기존 직렬화 타입을 보존하기 위한 호환 셸. 신규 데이터에서는 HasStatusCondition을 사용한다.
[Obsolete("Use HasStatusCondition with an explicit target selector.")]
[System.Serializable]
public class PlayerHasStatusCondition : HasStatusCondition
{
    public PlayerHasStatusCondition() => targets = EffectTargetSelector.Source;
}

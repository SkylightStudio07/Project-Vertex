// ============================================================
// filename   : CardContext.cs
// 작성자    : SkylightStudio07 - 박영서
// 작성일    : 2026-04-12
// description   : 카드 실행 시 필요한 맥락 정보를 담는 데이터 클래스.
//             BattleManager에서 생성 후 CardEffect.Execute()에 전달.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-06-05 | 박근혁 | 
// 아이템 사용 구현 위해 ItemData 필드 추가. 
// 2026-12-01 | 배경민 | 카드 평가 기준과 사용 시점의 상태 변경 결과 보관.
// Modifiers를 추가하여 대상·사용 방식·피해 배율을 평가 또는 사용 시점에 확정하고 상태 소모 이후에도 실행에 유지.
// ModifierEffectsOverride·CardUpgradedOverride로 기본/강화 설명의 평가 기준을 지정하고 해당 단계의 효과·비용을 조회.
// CreateAmmoPreview는 변경 결과를 복사본에 연결하고 평가 기준의 비용으로 탄약 소비를 예측하여 원본 상태 변경 없이 표시 피해를 계산.
// ============================================================

using System.Collections.Generic;

public class CardContext
{
    public BattleState State;              // 순수 데이터 접근 (패시브·이펙트용)
    public BattleManager Battle;           // 이벤트 발화가 필요한 연산용 (AddCardToHand 등)
    public CardData Card;                  // 실행 중인 카드 (플레이어 행동 시), 적 행동이면 null
    public ItemData Item;                  // 실행 중인 아이템 (플레이어 행동 시), 카드 행동이면 null
    public EnemyInstance ActingEnemy;      // 적이 시전자일 때 세팅; 플레이어 행동이면 null
    public EnemyInstance Target;           // 단일 대상용 (플레이어가 적을 타겟팅할 때)
    public List<EnemyInstance> AllEnemies; // 광역기용

    // 신규 효과 시스템의 진영 중립 필드. 레거시 필드는 마이그레이션 호환을 위해 유지한다.
    public ICombatant SourceOverride;
    public ICombatant PrimaryTargetOverride;
    public int ExecutionDepth;
    public int AmmoSpent { get; private set; }
    public int NextAmmoDamageBonus;
    // 사용 시점의 공통 변경 결과. 상태가 소모돼도 실행 중에는 유지한다.
    private CardModifierSet _modifiers;
    public CardModifierSet Modifiers => _modifiers ??= CardModifierSet.Capture(this);
    public IReadOnlyList<CardEffect> ModifierEffectsOverride;
    public bool? CardUpgradedOverride;
    public IReadOnlyList<CardEffect> EffectsForModifiers => ModifierEffectsOverride ?? Card?.ActiveEffects;
    public int CardAmmoCost => Card == null ? 0 : CardUpgradedOverride.HasValue
        ? Card.GetAmmoCost(CardUpgradedOverride.Value) : Card.AmmoCost;
    public int CardEnergyCost => Card == null ? 0 : CardUpgradedOverride.HasValue
        ? Card.GetEnergyCost(CardUpgradedOverride.Value) : Card.EnergyCost;
    public bool IsFirstAmmoUse { get; private set; }
    public bool IsLastAmmoUse { get; private set; }
    public bool HasAmmoUsage { get; private set; }
    // Preview-only history; never writes to the shared PlayerCombatant or emits events.
    private bool _previewGainedBlock;
    public bool PlayerGainedBlockThisTurn => _previewGainedBlock || State?.Player?.GainedBlockThisTurn == true;

    internal void PreviewPlayerBlockGain(int amount)
    {
        if (State?.Player != null && State.Player.PreviewBlockGain(amount) > 0)
            _previewGainedBlock = true;
    }

    internal void RecordAmmoUse(int spent, bool first, bool last)
    {
        HasAmmoUsage = true;
        AmmoSpent += spent;
        IsFirstAmmoUse |= first;
        IsLastAmmoUse |= last;
    }

    // 원본 Context와 전투 탄약 이력을 변경하지 않고 사용 직후 상태를 예측한다.
    public CardContext CreateAmmoPreview()
    {
        var copy = (CardContext)MemberwiseClone();
        copy.State = State?.CopyForAmmoPreview();
        copy._modifiers = _modifiers ?? CardModifierSet.Capture(this);
        if (copy.State?.Player == null || Card == null || HasAmmoUsage ||
            TriggeringPassive != null || Source != State.Player) return copy;
        var cost = State.Player.Statuses.ModifyCardPlayCost(
            new CardPlayCost(CardEnergyCost, CardAmmoCost), this);
        if (cost.Ammo <= State.Ammo) copy.State.ConsumeAmmo(cost.Ammo, copy);
        return copy;
    }

    // 패시브가 CardEffect를 발사할 때 채워지는 이벤트 정보.
    // 일반 카드/아이템/적 행동에서는 null/0이다.
    public IPassiveLogic TriggeringPassive;
    public int ActualDamage;
    public StatusInstance TriggeringStatus => TriggeringPassive as StatusInstance;

    // 공격자를 ICombatant로 반환 — 플레이어 행동이면 Player, 적 행동이면 ActingEnemy
    public ICombatant Source => SourceOverride ?? ActingEnemy ?? (ICombatant)State?.Player;
    public ICombatant PrimaryTarget
    {
        get
        {
            // 패시브 사건에는 상대가 없을 수 있음.
            if (TriggeringPassive != null) return PrimaryTargetOverride;
            if (PrimaryTargetOverride != null) return PrimaryTargetOverride;
            if (Target != null) return Target;
            return ActingEnemy != null ? State?.Player : null;
        }
    }
    public ICombatant Attacker => Source;

    public static CardContext CreatePassiveContext(
        BattleState state,
        ICombatant owner,
        ICombatant primaryTarget,
        IPassiveLogic passive,
        int actualDamage = 0,
        CardContext parent = null)
    {
        state ??= parent?.State;
        return new CardContext
        {
            State = state,
            Battle = parent?.Battle ?? BattleManager.Instance,
            Card = parent?.Card,
            Item = parent?.Item,
            ActingEnemy = owner as EnemyInstance,
            Target = primaryTarget as EnemyInstance,
            AllEnemies = state?.Enemies ?? parent?.AllEnemies,
            SourceOverride = owner,
            PrimaryTargetOverride = primaryTarget,
            TriggeringPassive = passive,
            ActualDamage = actualDamage,
            ExecutionDepth = parent?.ExecutionDepth ?? 0,
            AmmoSpent = parent?.AmmoSpent ?? 0,
            IsFirstAmmoUse = parent?.IsFirstAmmoUse ?? false,
            IsLastAmmoUse = parent?.IsLastAmmoUse ?? false,
            HasAmmoUsage = parent?.HasAmmoUsage ?? false,
            _previewGainedBlock = parent?._previewGainedBlock ?? false,
        };
    }
}

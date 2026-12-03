// ============================================================
// filename   : BattleState.cs
// 작성자    : ParkYeongseo
// 작성일    : 2026-05-28
// description   : 전투 데이터와 무기·탄약 상태를 관리하는 클래스.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 재장전 완료 알림 추가.
// ReloadAmmo에서 탄약·초탄·막탄 및 재장전 상태 효과 처리를 마친 뒤 OnAmmoReloaded를 발행.
// 손패가 별도로 바뀌지 않는 재장전에서도 설명문이 갱신되도록 하며, 미리보기 복사본에서는 알림을 발행하지 않음.
// ============================================================

using System.Collections.Generic;

public enum BattlePhase { PlayerTurn, EnemyTurn }

// 매니저와 독립된 전투 순수 데이터 컨테이너 (MonoBehaviour 아님)
// BattleManager가 소유·초기화하고, IPassiveLogic / CardEffect 에 파라미터로 전달한다.
public class BattleState
{
    public PlayerCombatant Player;
    public List<EnemyInstance> Enemies = new();

    // 상태 효과가 아닌 내부 장비 참조. 새 전투에서는 초기화된다.
    public WeaponData CurrentWeapon { get; private set; }
    private Dictionary<WeaponData, int> _magazineBonuses = new();
    private bool _ammoPreview;

    // 무기고 영구 강화 단계. 전투 시작 때 BattleManager가 PlayerRecord로 연결한다. 비어 있으면 강화 없음(테스트 등).
    public System.Func<WeaponData, int> WeaponUpgradeLevel;
    private int UpgradeLevelOf(WeaponData weapon) => weapon != null && WeaponUpgradeLevel != null ? WeaponUpgradeLevel(weapon) : 0;

    // 최대 탄약 = 무기 기본 + 무기고 강화 + 이번 전투 탄창 확장
    public int MaxAmmo => CurrentWeapon != null
        ? CurrentWeapon.MaxAmmo + CurrentWeapon.MaxAmmoBonusAt(UpgradeLevelOf(CurrentWeapon)) + (_magazineBonuses.TryGetValue(CurrentWeapon, out int bonus) ? bonus : 0) + _temporaryMagazine
        : 0;

    // 다음 재장전까지만 유지되는 탄창 확장 (확장 탄창). 재장전 · 총기 전환 때 사라진다
    private int _temporaryMagazine;
    public void AddTemporaryMagazine(int amount)
    {
        if (CurrentWeapon == null || amount <= 0) return;
        _temporaryMagazine += amount;
        Ammo += amount;
    }

    // 탄약을 쓰는 공격의 타격마다 더하는 피해 (한방형 무기의 무기고 강화)
    public int ShotDamageBonus => CurrentWeapon != null ? CurrentWeapon.ShotDamageBonusAt(UpgradeLevelOf(CurrentWeapon)) : 0;

    public void IncreaseMagazine(WeaponData weapon, int amount)
    {
        if (weapon == null || amount <= 0) return;
        _magazineBonuses.TryGetValue(weapon, out int bonus);
        _magazineBonuses[weapon] = bonus + amount;
        if (CurrentWeapon == weapon) ReloadAmmo();
    }
    // ── 조정간 (WeaponData.BurstShootingCard가 있는 무기) ──
    // 연사면 무기 사격 카드가 연사 카드로 바뀐다. 전환은 매 턴 손패에 들어오는 조정간 카드로 한다.
    public bool BurstFire { get; private set; }
    public bool HasFireSelector => CurrentWeapon != null && CurrentWeapon.HasFireSelector;
    private CardData ShootingTemplate => CurrentWeapon == null ? null
        : BurstFire && CurrentWeapon.BurstShootingCard != null ? CurrentWeapon.BurstShootingCard : CurrentWeapon.ShootingCard;

    // 무기 · 조정간이 바뀌었을 때 (미리보기 사본은 알리지 않는다). BattleManager가 받아 화면 갱신으로 잇는다
    public event System.Action<WeaponData> WeaponChanged;
    public event System.Action FireModeChanged;

    public bool ToggleFireMode()
    {
        if (!HasFireSelector) return false;
        BurstFire = !BurstFire;
        if (_ammoPreview) return true; // 미리보기 사본은 더미를 원본과 함께 쓴다
        ReplaceWeaponCards();
        FireModeChanged?.Invoke();
        return true;
    }

    public static bool IsFireSelectorCard(CardData card)
    {
        if (card == null || card.ActiveEffects == null) return false;
        foreach (var e in card.ActiveEffects)
            if (e is ToggleFireModeEffect) return true;
        return false;
    }

    // 쓰고 남은 조정간 카드를 모든 더미에서 치운다 (매 턴 새로 받는 카드라 쌓이지 않게)
    public void RemoveFireSelectorCards()
    {
        foreach (var pile in Piles) pile.RemoveAll(IsFireSelectorCard);
    }

    // 턴 시작 뽑기가 조정간 카드를 위해 비워 둘 손패 칸 수
    public int FireSelectorSlots => HasFireSelector && CurrentWeapon.FireSelectorCard != null ? 1 : 0;

    private bool _fireSelectorStarted; // 첫 플레이어 턴이 시작됐는지. 그 뒤로는 플레이어 턴 중에 조정간 총을 들면 바로 카드를 받는다

    // 플레이어 턴 시작: 조정간이 있는 총을 들었으면 전환 카드 한 장을 손패에 넣는다 (지난 카드는 치운다)
    public void BeginFireSelectorTurn()
    {
        _fireSelectorStarted = true;
        DealFireSelectorCard();
    }

    private void DealFireSelectorCard()
    {
        RemoveFireSelectorCards();
        var template = HasFireSelector ? CurrentWeapon.FireSelectorCard : null;
        // 손패 한도를 넘기지 않는다. 턴 시작에는 BattleManager가 이 카드 자리를 비워 두고 뽑으므로 항상 들어온다 (FireSelectorSlots).
        // 손패가 가득 찬 채로 조정간 총을 들게 되는 드문 경우에만 그 턴의 조정간 카드가 빠진다
        if (template != null && !HandIsFull) Hand.Add(CreateCard(template));
    }

    public bool FirstAmmoUseAvailable { get; private set; }
    public bool LastAmmoUseAvailable { get; private set; }
    public event System.Action OnAmmoReloaded;

    // 미리보기는 탄약 관련 값만 변경한다. 전투원·더미에는 쓰지 않는다.
    internal BattleState CopyForAmmoPreview()
    {
        var copy = (BattleState)MemberwiseClone();
        copy._magazineBonuses = new Dictionary<WeaponData, int>(_magazineBonuses);
        copy._ammoPreview = true;
        return copy;
    }

    public int ConsumeAmmo(int amount, CardContext context)
    {
        int spent = System.Math.Min(System.Math.Max(0, amount), System.Math.Max(0, Ammo));
        Ammo -= spent;
        bool cardUse = context?.Card != null && context.State == this &&
                       context.TriggeringPassive == null && Player != null && context.Source == Player;
        if (cardUse)
        {
            AmmoSpentThisTurn += spent; // 미리보기 사본에서는 사본의 값만 오른다
            // 초탄·막탄은 그 판정을 쓰는 무기(WeaponData.UsesAmmoBoundary)에서만 성립한다
            bool boundary = CurrentWeapon != null && CurrentWeapon.UsesAmmoBoundary;
            bool first = boundary && spent > 0 && FirstAmmoUseAvailable;
            bool last = boundary && spent > 0 && Ammo == 0 && LastAmmoUseAvailable;
            bool firstConsumption = context.AmmoSpent == 0;
            context.RecordAmmoUse(spent, first, last);
            if (first) FirstAmmoUseAvailable = false;
            if (last) LastAmmoUseAvailable = false;
            if (!_ammoPreview && (first || last)) context.Battle?.NotifyAmmoBoundaryUsed(context, first, last);
            if (spent > 0)
                AmmoStatusEvents.Visit(this, (status, behavior) => behavior.OnAmmoSpent(status, context, spent, first, firstConsumption, _ammoPreview));
            if (!_ammoPreview) Player.RemoveExpiredPassives();
        }
        return spent;
    }

    // 카드 하나를 지금 쓰면 초탄·막탄이 되는지 (손패 표시용). ammoCost는 보정 후 탄약 비용,
    // consumesAll은 남은 탄약을 전부 쓰는 효과(AmmoConsumeAllDamageEffect)가 있는지.
    public (bool first, bool last) PredictAmmoBoundary(int ammoCost, bool consumesAll)
    {
        if (CurrentWeapon == null || !CurrentWeapon.UsesAmmoBoundary || ammoCost > Ammo) return (false, false);
        int spend = consumesAll ? Ammo : ammoCost;
        if (spend <= 0) return (false, false);
        return (FirstAmmoUseAvailable, LastAmmoUseAvailable && Ammo - spend == 0);
    }

    // 일반 탄약 획득. 총기를 들고 있으면 최대 탄약을 넘지 않는다(하드캡, 넘친 만큼은 버린다).
    // 총기가 없으면 상한이 없으므로 그대로 더한다. 이미 상한을 넘어 있으면 줄이지 않고 더하지도 않는다.
    public int GainAmmo(int amount)
    {
        if (amount <= 0) return 0;
        int before = Ammo;
        Ammo = CurrentWeapon == null ? Ammo + amount : System.Math.Max(Ammo, System.Math.Min(Ammo + amount, MaxAmmo));
        return Ammo - before;
    }

    // 일반 탄약 획득과 구분되는 재장전 진입점. 총기가 없으면 탄약을 변경하지 않는다.
    // byCard: 재장전 카드로 하는 재장전. 무기에 장전량(WeaponData.ReloadAmount)이 있으면 그만큼만 채운다.
    // 무기 전환 · 탄창 확장 · 전투 시작은 항상 가득 채운다.
    public bool ReloadAmmo(bool byCard = false)
    {
        if (Player == null || CurrentWeapon == null) return false;
        _temporaryMagazine = 0; // 다음 재장전까지인 탄창 확장은 여기서 끝난다
        int partial = byCard ? CurrentWeapon.ReloadAmount : 0;
        Ammo = partial > 0 ? System.Math.Max(Ammo, System.Math.Min(Ammo + partial, MaxAmmo)) : MaxAmmo;
        FirstAmmoUseAvailable = true;
        LastAmmoUseAvailable = true;
        if (!_ammoPreview)
        {
            AmmoStatusEvents.Visit(this, (status, behavior) => behavior.OnReload(status, new CardContext { State = this }));
            OnAmmoReloaded?.Invoke();
        }
        return true;
    }
    // 교체 전 카드도 실행 중인 Context에서 참조할 수 있어 전투 수명 동안 보존한다.
    private readonly List<CardData> _runtimeCards = new();

    public CardData CreateCard(CardData template)
    {
        if (template == null) return null;
        var reload = template.IsWeaponReloadCard ? ReloadTemplate() : null;
        var card = template.IsWeaponShootingCard && ShootingTemplate != null
            ? template.CreateWeaponVariant(ShootingTemplate)
            : reload != null ? template.CreateReloadVariant(reload)
            : UnityEngine.Object.Instantiate(template);
        _runtimeCards.Add(card);
        return card;
    }

    // ── 무기 장착: 무기를 바꾸는 유일한 길 ──
    // 전투 시작 · 전환 카드 · 충전식 무기 소진 · 카드 미리보기가 모두 이 함수를 지난다.
    // 순서: 무기 설정 → 조정간 단발 → 사격 · 재장전 카드 교체 → 가득 재장전 → (플레이어 턴이면) 조정간 카드 → 알림
    // 이번 턴 동안 총기 변경 금지 (LockWeaponChangeEffect — 퀵 스왑). 플레이어 턴 시작에 BattleManager가 푼다
    public bool WeaponChangeLocked;

    public bool ChangePlayerWeapon(WeaponData weapon, bool forced = false)
    {
        if (Player == null || weapon == null || weapon.ShootingCard == null)
            return false;

        // 변경 금지 중에는 카드로 총기를 바꿀 수 없다. 충전식 무기 소진 같은 강제 전환(forced)은 통과한다
        if (WeaponChangeLocked && !forced) return false;

        // 이미 든 총기로의 전환은 아무 일도 하지 않는다(재장전 없음). 재장전은 재장전 효과로만 한다.
        if (CurrentWeapon == weapon) return false;
        if (WeaponCharges.IsSpent(weapon)) return false; // 이번 런에서 사용 횟수를 다 쓴 충전식 무기

        CurrentWeapon = weapon;
        BurstFire = false; // 총을 바꾸면 조정간은 단발로 돌아간다
        if (_ammoPreview) return ReloadAmmo(); // 미리보기 사본은 더미를 원본과 함께 쓰므로 탄약 값만 바꾼다

        ReplaceWeaponCards();
        bool reloaded = ReloadAmmo();
        if (_fireSelectorStarted && Phase == BattlePhase.PlayerTurn) DealFireSelectorCard();
        else RemoveFireSelectorCards();
        WeaponChanged?.Invoke(weapon);
        return reloaded;
    }

    // 손패 · 뽑을 더미 · 버린 더미 · 소멸 더미. 더미 전체를 도는 코드는 이것을 쓴다
    private IEnumerable<List<CardData>> Piles
    {
        get { yield return Hand; yield return DrawPile; yield return DiscardPile; yield return ExhaustPile; }
    }

    private void ReplaceWeaponCards()
    {
        foreach (var pile in Piles) ReplaceShootingCards(pile);
    }

    // 무기별 재장전 카드. 무기에 지정이 없으면 기본 재장전 카드(BaseReloadCard)로 돌아간다
    public CardData BaseReloadCard;
    private CardData ReloadTemplate() => CurrentWeapon?.ReloadCard != null ? CurrentWeapon.ReloadCard : BaseReloadCard;

    private void ReplaceShootingCards(List<CardData> pile)
    {
        for (int i = 0; i < pile.Count; i++)
            if (pile[i] != null && (pile[i].IsWeaponShootingCard || pile[i].IsWeaponReloadCard))
                pile[i] = CreateCard(pile[i]);
    }

    // 이 무기로 바꾸는 카드를 전투 더미에서 모두 뺀다 (사용 횟수를 다 쓴 충전식 무기)
    public int RemoveWeaponChangeCards(WeaponData weapon)
    {
        int n = 0;
        foreach (var pile in Piles) n += pile.RemoveAll(c => ChangesWeaponTo(c, weapon));
        return n;
    }

    public static bool ChangesWeaponTo(CardData card, WeaponData weapon)
    {
        if (card == null || weapon == null || card.ActiveEffects == null) return false;
        foreach (var e in card.ActiveEffects)
            if (e is ChangeWeaponEffect change && change.weapon == weapon) return true;
        return false;
    }

    public void ReleaseRuntimeCards()
    {
        foreach (var card in _runtimeCards)
        {
            if (card == null) continue;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(card);
            else UnityEngine.Object.DestroyImmediate(card);
        }
        _runtimeCards.Clear();
    }

    public int Energy;
    public int MaxEnergy;
    public int Ammo;
    public int DrawCount;
    // 0이면 현재 의도만, 양수면 각 적의 향후 행동을 해당 개수만큼 추가 표시한다.
    public int EnemyIntentLookahead;
    public int TurnNumber;
    public List<CompanionSkillSlot> CompanionSkills = new(); // 동행 동료 스킬 (지시 버튼)
    public bool PlayerLostHpThisTurn;
    public int CardsPlayedThisTurn; // 손으로 낸 카드 수 (한 턴 사용 제한: CardPlayLimitStatusBehavior)
    public int AmmoSpentThisTurn;   // 이번 턴에 카드로 쓴 탄약 (화력전개: AmmoSpentThresholdEffectsStatusBehavior). 플레이어 턴 시작에 0
    public BattlePhase Phase;

    public const int MaxHandSize = 10;
    public bool HandIsFull => Hand.Count >= MaxHandSize; // 손패에 넣는 코드는 전부 이것을 본다 (조정간 카드 포함)
    public List<CardData> Hand        = new();
    public List<CardData> DrawPile    = new();
    public List<CardData> DiscardPile = new();
    public List<CardData> ExhaustPile = new();
}

// ============================================================
// filename   : BattleManager.cs
// 작성자    : SkylightStudio07
// 작성일    : 2026-05-03
// description   : 전투 진행·카드 사용 확정·효과 실행 대기열·대상 재선택을 관리하는 클래스.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 상태가 변경한 카드 사용 방식을 공통 평가 결과로 판정하도록 변경.
// 사용 가능 여부·대상 검사·무료 자동 사용에서 CardEvaluation을 사용하고 적의 전투 소속·생존·보호 조건을 공통 검사.
// 수동 사용과 자동 사용의 성공 시점에 Modifiers.Commit을 호출하여 적용된 일회성 상태를 소모하고 남은 카드의 표시를 복구.
// 실행 대기 중 대상이 사망한 경우에도 저장한 변경 결과를 기준으로 재선택하여 소모된 상태의 효과가 사용한 카드에서 유지되도록 함.
// ============================================================

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public enum BattleType { Normal, Elite, Boss }

public class BattleManager : MonoBehaviour
{
    public static BattleManager Instance { get; private set; }

    // 싱글톤 인스턴스와 반복 사용할 대기 객체를 초기화한다.
    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        RefreshWaitCache();
    }

    // Inspector 기본값 — StartBattle 시 BattleState 초기화에 사용
    [Header("전투 기본 설정")]
    [FormerlySerializedAs("defaultMaxEnergy")]
    [SerializeField] private int _defaultMaxEnergy = 3; // 전투 시작 시 적용할 기본 최대 에너지.
    [FormerlySerializedAs("defaultAmmo")]
    [SerializeField] private int _defaultAmmo = 3; // 전투 시작 시 적용할 기본 탄약 수.
    [FormerlySerializedAs("defaultDrawCount")]
    [SerializeField] private int _defaultDrawCount = 5; // 플레이어 턴 시작 시 기본으로 뽑을 카드 수.
    [Tooltip("무기에 재장전 카드가 따로 없을 때 쓰는 기본 재장전 카드 (무기를 바꿨다 돌아올 때도 이 카드로)")]
    [SerializeField] private CardData _baseReloadCard;

    // 런타임 전투 상태 — 모든 읽기/쓰기는 여기를 통함
    private BattleState _state;
    public BattleState State => _state;

    private bool _isInBattle;
    public bool IsInBattle => _isInBattle;
    // StartBattle 끝: _isInBattle = true;
    // Victory()/Defeat() 시작: _isInBattle = false;

    // 하위 호환 래퍼 (UI/외부 코드용)
    public int Energy      => _state?.Energy      ?? 0;
    public int MaxEnergy   => _state?.MaxEnergy   ?? _defaultMaxEnergy;
    public int Ammo        => _state?.Ammo        ?? 0;
    public int PlayerBlock => _state?.Player?.Block ?? 0;
    public WeaponData CurrentWeapon => _state?.CurrentWeapon;

#if UNITY_EDITOR
    [Header("디버그")]
    [SerializeField] private List<string> _passiveDebugView = new();
#endif

    // 손패 변경 배치 처리
    private int  _handChangeBatchDepth;
    private bool _hasPendingHandChange;
    private bool _isEndingPlayerTurn; // 플레이어 턴 종료 처리가 진행 중인지 나타낸다.

    // 낸 카드의 처리 줄. 비용 · 패 제거는 낼 때 바로 끝나고, 효과만 순서대로 실행한다.
    // 공격 모션은 그 카드 차례에 시작하고, 총구 프레임에 맞춰 피해가 들어간다 (Docs/타격연출.md 8절)
    private sealed class PendingCard { public CardData Card; public CardContext Context; }
    private readonly Queue<PendingCard> _cardQueue = new();
    private bool _cardQueueRunning;
    [Tooltip("공격 모션의 맞는 순간을 기다리는 최대 시간. 모션이 끊겨도 카드가 멈추지 않게 하는 안전장치 (게임 시간, 모션과 같은 시계)")]
    [SerializeField] private float _attackImpactTimeout = 2.5f;

    public IReadOnlyList<CardData>      Hand    => _state != null ? _state.Hand : Array.Empty<CardData>();
    public IReadOnlyList<EnemyInstance> Enemies => _state != null ? _state.Enemies : Array.Empty<EnemyInstance>();
    public bool IsPlayerTurnEnding => _isEndingPlayerTurn; // 턴 종료 연출/정리 중 카드 입력을 막기 위한 읽기 전용 상태.

    public event Action         OnBattleStarted; // StartBattle() 끝에서 1회 발화 — 씬을 갈아끼우지 않고 화면을 SetActive로만 전환하는 구조라, 전투 UI는 Start/OnEnable 대신 이 이벤트로 매 전투 진입을 감지해야 한다 (PartyView 참고)
    public event Action         OnHandChanged;
    public event Func<float> OnHandExitAnimationRequested; // 손패 카드가 사라지기 전 퇴장 애니메이션을 요청하고 예상 시간을 돌려받는다.
    public event Action         OnEnemiesChanged;
    public event Action<WeaponData> OnWeaponChanged;
    // 플레이어가 카드를 실제로 사용한 시점(비용 차감 직후, 이펙트 실행 직전)에 발화.
    // 데미지 적용을 기다리지 않는 "구경용" 연출(PoseSequencePlayer 등)을 병행 재생하는 용도 —
    // 구독 쪽에서 결과를 기다리지 않고 그냥 재생만 하면 된다.
    public event Action<CardData> OnCardPlayed;
    // 카드가 처리될 차례가 됐을 때. 모션을 시작하는 쪽이 받아서, 맞는 순간을 알려 줄 수 있으면 request에 표시한다
    public event Action<CardMotionRequest> OnCardMotionRequested;
    public event Action<BattleReward> OnBattleVictory;
    public event Action OnCompanionSkillsChanged;              // 동료 스킬 충전·사용 (지시 버튼 갱신)
    public event Action<CompanionSkillSlot> OnCompanionSkillUsed; // 동료 스킬 사용 직후, 효과보다 먼저 (컷인)
    public event Action<CardContext, bool, bool> OnAmmoBoundaryUsed; // 초탄(first)·막탄(last)이 실제로 발동 (탄약을 쓴 직후, 피해보다 먼저)
    internal void NotifyAmmoBoundaryUsed(CardContext context, bool first, bool last) => OnAmmoBoundaryUsed?.Invoke(context, first, last);

    // 손패의 이 카드를 지금 내면 초탄·막탄이 되는지. 낼 수 없는 카드는 (false, false)
    public (bool first, bool last) PredictAmmoBoundary(CardData card)
    {
        if (_state == null || !IsCardPlayable(card)) return (false, false);
        bool consumesAll = card.ActiveEffects != null && card.ActiveEffects.Any(e => e is AmmoConsumeAllDamageEffect);
        return _state.PredictAmmoBoundary(GetCardPlayCost(card).Ammo, consumesAll);
    }
    public event Action         OnBattleDefeat;
    public event Action         OnBattleEscaped;
    public static event Action<EnemyInstance> EnemyDefeated; // 적 하나가 쓰러질 때마다

    private BattleType   _currentBattleType;
    public BattleType CurrentBattleType => _currentBattleType;
    private System.Random _rnd = new();
    private WaitForSeconds _lungeOutWait; // 적 전진 타이밍 대기에 재사용할 객체.
    [SerializeField] private float _lethalWindupDuration = 0.55f; // 치명 공격(HeavyAttack.Lethal) 직전 예비 동작 시간
    public event Action<EnemyInstance> OnEnemyLethalWindup; // 치명 공격 예비 동작 시작 (BattleImpactFx: 떨림·화면 어둡게)
    public event Action<EnemyInstance> OnEnemyAttackLanding; // 공격 모션의 피해가 들어가기 직전 (BattleImpactFx: 착탄 폭발)
    public event Action<EnemyInstance, EnemyAction, float> OnEnemyActionStarting; // 적 행동 시작 (행동, 피해가 들어가기까지 남은 초). BattleImpactFx: 포탄 낙하 · 버프 기운 · 저주 구체
    private WaitForSeconds _lungeBackAndPostActionWait; // 적 후퇴와 후처리 대기에 재사용할 객체.
    // 카드 이펙트(DamageEffect 등)가 RandomEnemy 타겟을 결정할 때 이 인스턴스를 사용해야
    // 전투 시드 기반의 결정론적 동작이 보장된다. UnityEngine.Random.Range는 시드와 무관하다.
    public System.Random Rnd => _rnd;

    [Header("적 턴 연출")]
    [FormerlySerializedAs("turnBanner")]
    [SerializeField] private EnemyTurnBannerView _turnBanner; // 적 턴 시작 배너를 표시하는 뷰.
    // 전진(lunge out)이 끝나는 시점 = 공격이 닿는 타이밍이라 여기서 데미지를 적용한다.
    // EnemyView.lungeOutDuration과 값을 맞춰야 모션과 타격감이 어긋나지 않는다.
    [FormerlySerializedAs("lungeOutWaitDuration")]
    [SerializeField] private float _lungeOutWaitDuration = 0.2f; // 적 전진 모션이 공격 지점에 도달할 때까지 기다릴 시간.
    [FormerlySerializedAs("lungeBackWaitDuration")]
    [SerializeField] private float _lungeBackWaitDuration = 0.2f; // 후퇴 모션과 피격 리액션을 기다릴 시간.

    [Header("플레이어 턴 연출")]
    [FormerlySerializedAs("playerTurnBanner")]
    [SerializeField] private EnemyTurnBannerView _playerTurnBanner; // 플레이어 턴 시작 배너를 표시하는 뷰.
    [FormerlySerializedAs("postActionDelay")]
    [Tooltip("공격 애니메이션(시트)이 있는 적은 피해를 이만큼 늦게 적용한다 — 총을 쏘는 순간 · 휘두르는 순간에 맞추려고")]
    [SerializeField] private float _animatedAttackHitDelay = 0.45f;
    [Tooltip("공격 애니메이션이 있는 적은 모션이 끝난 뒤에야 다음 적이 행동한다")]
    [SerializeField] private bool _waitForAttackMotion = true;
    [SerializeField] private float _postActionDelay = 0.3f; // 적 행동 후 추가 후처리를 기다릴 시간.

    // ─────────────────────────────────────────────
    // 초기화
    // ─────────────────────────────────────────────

    public void StartBattle(List<EnemyData> enemyDataList, List<CardData> masterDeck, int seed, BattleType battleType = BattleType.Normal)
    {
        StopAllCoroutines();
        _cardQueue.Clear();
        _cardQueueRunning = false;
        _state?.ReleaseRuntimeCards();
        _currentBattleType = battleType;
        _rnd = new System.Random(seed);
        _isEndingPlayerTurn = false;

        _state = new BattleState
        {
            Player    = new PlayerCombatant(),
            Energy    = _defaultMaxEnergy,
            MaxEnergy = _defaultMaxEnergy,
            Ammo      = _defaultAmmo,
            DrawCount = _defaultDrawCount,
            Phase     = BattlePhase.PlayerTurn,
        };

        SetupEnemies(enemyDataList);
        _state.WeaponUpgradeLevel = PlayerRecord.GetWeaponUpgrade; // 무기고 강화는 장착(재장전) 전에 연결해야 시작 탄약에 반영된다
        _state.BaseReloadCard = _baseReloadCard;
        // 전투는 런 무기(RunLoadout)를 들고 시작한다. 훈련장은 고른 총기가 런 무기다
        if (TrainingSession.IsActive) WeaponCharges.Reset(); // 훈련은 매번 가득 찬 상태로
        _state.ChangePlayerWeapon(RunLoadout.Usable);
        // 시작 장착은 알리지 않는다 (전투 UI는 OnBattleStarted로 받는다). 이후의 무기 · 조정간 변경만 화면에 잇는다
        _state.WeaponChanged += HandleWeaponChanged;
        _state.FireModeChanged += HandleFireModeChanged;
        SetupBattleDeck(masterDeck);
        SetupCompanionSkills();
        _state.Player.Statuses.NotifyBattleStart(_state, _state.Player);
        foreach (var enemy in _state.Enemies)
            enemy.Statuses.NotifyBattleStart(_state, enemy);
        _state.Player.OnDied += Defeat;
        _state.Player.Statuses.OnChanged += RefreshAllEnemyIntents;
        OnBattleStarted?.Invoke();
        _state.Player.OnDamaged += HandlePlayerDamaged;
        OnEnemiesChanged?.Invoke();

        string enemyRoster = enemyDataList != null && enemyDataList.Count > 0
            ? string.Join(", ", enemyDataList.Where(e => e != null).Select(e => $"'{e.enemyName}'(HP:{e.health})"))
            : "없음";
        Debug.Log($"<color=#4ADE80>==================================================\n[BattleManager] 전투 개시! (타입: {battleType}, 시드: {seed})\n▶ 현재 대전 중인 적 목록 [{enemyDataList?.Count ?? 0}명]: {enemyRoster}\n==================================================</color>");

        _isInBattle = true;
    }

    private void SetupEnemies(List<EnemyData> enemyDataList)
    {
        _state.Enemies.Clear();
        _processedEnemyDeaths.Clear();
        if (enemyDataList == null) return;

        foreach (var data in enemyDataList)
        {
            if (data == null)
            {
                Debug.LogWarning("[BattleManager] enemyDataList에 null 항목이 있어 건너뜀. Inspector 확인 필요.");
                continue;
            }
            RegisterEnemy(data);
        }
    }

    private EnemyInstance RegisterEnemy(EnemyData data)
    {
        var enemy = new EnemyInstance(data, _rnd);
        enemy.OnDied += CheckVictory;
        enemy.OnDied += () => EnemyDefeated?.Invoke(enemy);
        enemy.OnDied += RunStats.AddDefeat;
        if (!TrainingSession.IsActive) enemy.OnDied += () => PlayerRecord.AddDefeat(enemy.Data);
        _state.Enemies.Add(enemy);
        return enemy;
    }

    private void SetupBattleDeck(List<CardData> masterDeck)
    {
        _state.Hand.Clear();
        _state.DrawPile.Clear();
        _state.DiscardPile.Clear();
        _state.ExhaustPile.Clear();

        if (masterDeck == null) return;
        foreach (var card in masterDeck)
        {
            if (card == null) continue;
            // 기본 재장전 카드를 씬에 지정하지 않았으면 런 덱의 재장전 카드를 기준으로 삼는다
            if (_state.BaseReloadCard == null && card.IsWeaponReloadCard) _state.BaseReloadCard = card;
            _state.DrawPile.Add(_state.CreateCard(card));
        }
        Shuffle(_state.DrawPile);
    }

    // ─────────────────────────────────────────────
    // 턴 흐름
    // ─────────────────────────────────────────────

    // 적 턴에서 넘어올 때(기본값)는 배너를 보여주고, 전투 최초 진입 시에는 PlayerTurnStart(false)로
    // 호출해 배너를 건너뛴다 (GameManager.InitializeBattle / DebugBattleStarter에서 사용).
    public void PlayerTurnStart() => PlayerTurnStart(true);

    public void PlayerTurnStart(bool showBanner)
    {
        StartCoroutine(PlayerTurnStartSequence(showBanner));
    }

    private IEnumerator PlayerTurnStartSequence(bool showBanner)
    {
        _state.TurnNumber++; // 플레이어 턴이 올 때마다 1부터 센다 (상단 작전 바 TURN 표시)
        RunStats.AddTurn();   // 결과 화면 '진행 턴' (런 전체 합)
        if (_state.TurnNumber > 1)
        {
            foreach (var slot in _state.CompanionSkills) slot.OnPlayerTurnStart();
            if (_state.CompanionSkills.Count > 0) OnCompanionSkillsChanged?.Invoke();
        }

        if (showBanner && _playerTurnBanner != null)
            yield return _playerTurnBanner.ShowAndWait();

        // 블록은 적 턴의 공격을 막아주는 용도라 적 턴이 끝난 뒤(=내 턴 시작 시점)에 초기화해야 한다.
        // PlayerTurnEnd에서 초기화하면 적이 공격하기 전에 블록이 사라져 무의미해진다.
        _state.PlayerLostHpThisTurn = false;
        _state.CardsPlayedThisTurn = 0;
        _state.AmmoSpentThisTurn = 0;
        _state.WeaponChangeLocked = false;
        _state.Player.ResetBlockGainHistory();
        _state.Player.ResetBlock();

        BeginHandChangeBatch();
        try
        {
            _state.Energy = _state.MaxEnergy;
            _state.Player.StartTurnPassives(_state);
            if (!_isInBattle || _state.Player.IsDead) yield break;
            _state.RemoveFireSelectorCards();
            TakeOutCardtoHand(_state.FireSelectorSlots);
            _state.BeginFireSelectorTurn(); // 조정간이 있는 총이면 매 턴 휘발성 전환 카드 한 장
            NotifyHandChanged();
        }
        finally
        {
            EndHandChangeBatch();
        }
    }

    public void PlayerTurnEnd()
    {
        if (_state.Phase != BattlePhase.PlayerTurn || _isEndingPlayerTurn) return;
        // 카드 선택 중 턴이 끝나면 손패가 사라져 진행 중인 효과가 깨진다
        if (HandCardSelector.IsSelecting) return;

        StartCoroutine(PlayerTurnEndSequence());
    }

    // 플레이어 턴 종료 연출을 기다린 뒤 손패를 정리하고 적 턴을 시작한다.
    private IEnumerator PlayerTurnEndSequence()
    {
        _isEndingPlayerTurn = true;

        // 줄에 남은 카드를 끝까지 처리한 뒤 턴을 넘긴다
        while (_cardQueueRunning && _isInBattle) yield return null;
        if (!_isInBattle)
        {
            _isEndingPlayerTurn = false;
            yield break;
        }

        bool shouldStartEnemyTurn = false; // 턴 종료 정리가 정상 완료되면 적 턴을 시작하기 위한 플래그.

        try
        {
            EndPlayerTurnCards();

            float handExitDuration = OnHandExitAnimationRequested?.Invoke() ?? 0f; // 손패 퇴장 애니메이션의 총 대기 시간.
            if (handExitDuration > 0f)
                yield return WaitSecondsByFrame(handExitDuration);

            NotifyHandChanged();

            _state.Player.EndTurnPassives(_state);
            if (!_isInBattle || _state.Player.IsDead) yield break;

            shouldStartEnemyTurn = true;
        }
        finally
        {
            _isEndingPlayerTurn = false;
        }

        if (shouldStartEnemyTurn)
            EnemyTurnStart();
    }

    // 손패 카드를 기존 더미로 이동시키고 Retain 카드는 Hand에 남긴다.
    private void EndPlayerTurnCards()
    {
        bool shouldShuffleDrawPile = false; // 드로우 더미로 돌아가는 카드가 있을 때 true가 된다.
        for (int i = 0; i < _state.Hand.Count;)
        {
            CardData card = _state.Hand[i]; // 현재 턴 종료 처리를 검사할 손패 카드.
            bool returnToDrawPile = ShouldReturnToDrawPileAtTurnEnd(card); // 카드 효과가 드로우 더미 복귀를 요구하는지 저장한다.

            if (returnToDrawPile)
            {
                _state.Hand.RemoveAt(i);
                _state.DrawPile.Add(card);
                shouldShuffleDrawPile = true;
            }
            else if (card.IsRetain)
            {
                i++;
            }
            else if (card.IsEthereal)
            {
                _state.Hand.RemoveAt(i);
                if (!BattleState.IsFireSelectorCard(card)) _state.ExhaustPile.Add(card);
            }
            else
            {
                _state.Hand.RemoveAt(i);
                _state.DiscardPile.Add(card);
            }
        }

        if (shouldShuffleDrawPile)
            Shuffle(_state.DrawPile);
    }

    // 카드의 턴 종료 손패 효과를 실행하고 DrawPile 복귀 여부를 반환한다.
    private bool ShouldReturnToDrawPileAtTurnEnd(CardData card)
    {
        var ctx = new CardContext // 턴 종료 손패 효과 계산에 사용할 카드 실행 맥락.
        {
            State      = _state,
            Battle     = this,
            Card       = card,
            AllEnemies = _state.Enemies,
        };

        bool returnToDrawPile = false; // 효과가 DrawPile 복귀를 요구하는지 저장한다.
        foreach (var effect in card.ActiveEffects)
        {
            if (effect is ICardEndTurnInHandEffect endTurnEffect)
                returnToDrawPile |= endTurnEffect.OnTurnEndInHand(ctx);
        }

        return returnToDrawPile;
    }

    // WaitForSeconds 할당 없이 지정 시간만큼 프레임 단위로 대기한다.
    private IEnumerator WaitSecondsByFrame(float duration)
    {
        float elapsed = 0f; // 지금까지 대기한 누적 시간.
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    public void EnemyTurnStart()
    {
        StartCoroutine(EnemyTurnSequence());
    }

    // 배너 표시 → 적마다 (전진 대기 → 데미지 적용(전진 피크 시점) → 후퇴+후처리 대기) → 다음 플레이어 턴.
    // 데미지를 전진이 끝나는 시점에 적용해서, 적이 아직 앞에 있는 동안 타격감이 나도록 한다
    // (후퇴까지 다 끝난 뒤 적용하면 적이 이미 물러난 다음에 맞는 것처럼 보여 타이밍이 늦게 느껴짐).
    private IEnumerator EnemyTurnSequence()
    {
        _state.Phase = BattlePhase.EnemyTurn;

        if (_turnBanner != null)
            yield return _turnBanner.ShowAndWait();

        // _state.Enemies를 직접 foreach하면 yield return 대기 중 OnDied 등이 리스트를 수정했을 때
        // InvalidOperationException(Collection was modified)이 발생할 수 있다.
        // 지금은 OnDied → CheckVictory()만 연결돼 있어 당장 터지진 않지만,
        // 나중에 OnDied에 리스트 제거 로직이 붙는 순간 조용히 터지는 문제라 복사본으로 순회한다.
        var enemiesCopy = new List<EnemyInstance>(_state.Enemies);
        foreach (var enemy in enemiesCopy)
        {
            if (enemy == null || enemy.IsDead) continue;

            // 적 방어도도 플레이어와 같은 규칙 — 쌓은 방어도는 플레이어 턴 동안 남아 있다가 자기 행동이 시작될 때 초기화된다.
            enemy.ResetBlock();
            enemy.StartTurnPassives(_state);
            if (!_isInBattle || _state.Player.IsDead) yield break;
            if (enemy.IsDead) continue; // 패시브(독 등)로 죽었으면 행동하지 않음

            if (enemy.TrySkipStunnedAction())
            {
                enemy.EndTurnPassives(_state);
                if (!_isInBattle || _state.Player.IsDead) yield break;
                continue;
            }

            var action = enemy.GetCurrentAction();
            string actionName = action != null ? action.name : "없음";
            string intentDesc = action != null ? action.intentType.ToString() : "없음";
            Debug.Log($"[BattleManager] 적 턴 진행: '{enemy.Data?.enemyName}' -> 행동: '{actionName}' (인텐트: {intentDesc}, 현재 HP: {enemy.HP}/{enemy.MaxHP})");

            if (HeavyAttack.Of(enemy.GetIntentDamageAmount()) == HeavyAttack.Tier.Lethal && _lethalWindupDuration > 0f)
            {
                OnEnemyLethalWindup?.Invoke(enemy);
                yield return new WaitForSeconds(_lethalWindupDuration);
                if (!_isInBattle || _state.Player.IsDead || enemy.IsDead) continue;
            }

            bool keyframed = enemy.Data != null && enemy.Data.HasAttackKeyframes;
            bool animated = enemy.PlaysAttackMotionNow && (keyframed || enemy.AttackFrames != null && enemy.AttackFrames.Length > 0);
            float hitDelay = enemy.AttackHitDelay(_animatedAttackHitDelay);
            // 행동을 실행하면 다음 인텐트로 넘어가므로 모션 길이는 지금 재 둔다 (행동별 모션은 길이가 다르다)
            bool ownMotion = enemy.CurrentMotion != null;
            float motionLength = !animated ? 0f
                               : ownMotion ? enemy.CurrentMotion.Duration
                               : keyframed ? enemy.Data.AttackKeyframeDuration
                               : enemy.AttackFrames.Length / Mathf.Max(1f, enemy.AttackFrameRate);
            OnEnemyActionStarting?.Invoke(enemy, action, _lungeOutWaitDuration + (animated ? Mathf.Max(0f, hitDelay) : 0f));
            enemy.NotifyActionStarted();
            float motionStart = Time.time;
            yield return _lungeOutWait;
            if (animated && hitDelay > 0f)
            {
                yield return new WaitForSeconds(hitDelay);
                if (!_isInBattle || _state.Player.IsDead || enemy.IsDead) continue;
            }

            if (animated) OnEnemyAttackLanding?.Invoke(enemy);
            yield return enemy.ExecuteCurrentActionCoroutine(_state, this); // 전진 피크 시점에 효과 적용

            if (!_isInBattle || _state.Player.IsDead) yield break;
            if (!enemy.IsDead) enemy.EndTurnPassives(_state);
            if (!_isInBattle || _state.Player.IsDead) yield break;

            yield return _lungeBackAndPostActionWait;

            // 공격 모션(시트) 재생이 끝날 때까지 다음 적은 기다린다
            if (animated && _waitForAttackMotion)
            {
                float remain = motionLength - (Time.time - motionStart);
                if (remain > 0f) yield return new WaitForSeconds(remain);
            }

            if (_state.Player.IsDead) yield break; // OnDied → Defeat()는 이미 구독되어 있음
        }

        if (IsAllEnemiesDead()) yield break;

        _state.Phase = BattlePhase.PlayerTurn;
        PlayerTurnStart();
    }

    private bool IsAllEnemiesDead()
    {
        foreach (var e in _state.Enemies)
            if (!e.IsDead) return false;
        return true;
    }

    // ─────────────────────────────────────────────
    // 카드 플레이
    // ─────────────────────────────────────────────

    public bool IsCardPlayable(CardData card) => EvaluateCardPlayability(card);

    public CardPlayCost GetCardPlayCost(CardData card, EnemyInstance target = null)
    {
        if (card == null) return new CardPlayCost();

        var cost = new CardPlayCost(card.EnergyCost, card.AmmoCost);
        if (_state?.Player == null)
        {
            cost.ClampToNonNegative();
            return cost;
        }

        return _state.Player.Statuses.ModifyCardPlayCost(cost, CreateCardPlayContext(card, target));
    }

    private bool EvaluateCardPlayability(CardData card)
    {
        if (card == null || _state == null || !_state.Hand.Contains(card)) return false;
        if (card.IsUnplayable) return false;   // 저주 등 사용 불가 카드 — 손패에는 남지만 플레이 불가
        // 적 지정 카드의 조건은 살아 있는 적 중 하나라도 만족하면 손에서 쓸 수 있게 보이고, 실제 사용은 고른 적 기준으로 다시 본다
        if (CardEvaluation.GetUseMode(card, _state) != CardData.CardUseMode.SelectEnemy && !card.IsPlayConditionMet(_state)) return false;
        if (_state.Player != null && !_state.Player.Statuses.AllowsCardPlay(CreateCardPlayContext(card, null))) return false;
        if (!CanPayCardPlayCost(GetCardPlayCost(card))) return false;

        if (CardEvaluation.GetUseMode(card, _state) == CardData.CardUseMode.SelectEnemy)
        {
            foreach (var e in _state.Enemies)
                if (CardEvaluation.IsValidEnemyTarget(e, _state)
                    && (!card.HasPlayCondition || card.IsPlayConditionMet(_state, e))) return true;
            return false;
        }

        return true;
    }

    public bool TryPlayCard(CardData card, EnemyInstance target)
    {
        if (!EvaluateCardPlayability(card)) return false;
        var ctx = CreateCardPlayContext(card, target);
        var useMode = CardEvaluation.GetUseMode(ctx);
        if (useMode == CardData.CardUseMode.SelectEnemy && !CardEvaluation.IsValidEnemyTarget(target, _state))
            return false;
        if (useMode == CardData.CardUseMode.SelectEnemy && !card.IsPlayConditionMet(_state, target)) return false;

        var cost = GetCardPlayCost(card, target);
        if (!CanPayCardPlayCost(cost)) return false;

        // 비용 차감·패 제거는 즉시 처리해 UI가 바로 반영되도록 한다.
        // 이펙트 실행만 코루틴으로 분리해, 연타처럼 히트 사이 딜레이가 필요한 경우를 지원한다.
        BeginHandChangeBatch();
        try
        {
            PayCardPlayCost(cost, ctx);

            _state.Hand.Remove(card);
            _state.CardsPlayedThisTurn++;
            // 파워 카드는 isExhaust 설정과 무관하게 항상 소멸 — 패시브가 영구 등록되므로
            // 덱 순환으로 다시 뽑혀 중복 사용되는 것을 시스템 차원에서 차단한다.
            if (BattleState.IsFireSelectorCard(card)) { } // 조정간 카드는 매 턴 새로 받는다 — 어느 더미에도 남기지 않는다
            else if (card.IsExhaust || card.Type == CardData.CardType.Power)
                _state.ExhaustPile.Add(card);
            else
                _state.DiscardPile.Add(card);
            if (!_state.Player.IsDead) ctx.Modifiers.Commit(ctx);
            NotifyHandChanged();
        }
        finally
        {
            EndHandChangeBatch();
        }

        if (_state.Player.IsDead) return true;

        OnCardPlayed?.Invoke(card);
        _state.Player.Statuses.NotifyCardPlayed(ctx, _state.Player);
        EnqueueCardResolution(card, ctx);

        return true;
    }

    private void EnqueueCardResolution(CardData card, CardContext ctx)
    {
        _cardQueue.Enqueue(new PendingCard { Card = card, Context = ctx });
        if (_cardQueueRunning) return;
        _cardQueueRunning = true; // StartCoroutine이 첫 yield까지 바로 돌므로 먼저 세운다
        StartCoroutine(RunCardQueue());
    }

    private IEnumerator RunCardQueue()
    {
        while (_cardQueue.Count > 0)
        {
            var pending = _cardQueue.Dequeue();
            if (!_isInBattle) continue;
            if (!RetargetIfDead(pending)) continue;

            var motion = new CardMotionRequest(pending.Card);
            OnCardMotionRequested?.Invoke(motion);
            if (motion.HasImpactTiming)
            {
                float start = Time.time;
                while (!motion.ImpactReached && _isInBattle && Time.time - start < _attackImpactTimeout)
                    yield return null;
                if (!_isInBattle) continue;
            }

            var firedWeapon = pending.Card.IsWeaponShootingCard ? _state.CurrentWeapon : null;
            yield return ExecuteEffectsSequence(pending.Card.ActiveEffects, pending.Context);
            AmmoStatusEvents.NotifyCardResolved(_state, pending.Context);
            if (firedWeapon != null && firedWeapon.ShotLimit > 0) SpendWeaponCharge(firedWeapon);
        }
        _cardQueueRunning = false;
    }

    // 줄 서 있는 동안 대상이 쓰러졌으면 살아 있는 적으로 옮긴다. 살아 있는 적이 없으면 false
    private bool RetargetIfDead(PendingCard pending)
    {
        if (CardEvaluation.GetUseMode(pending.Context) != CardData.CardUseMode.SelectEnemy) return true;
        if (CardEvaluation.IsValidEnemyTarget(pending.Context.Target, _state)) return true;
        var living = _state.Enemies.FirstOrDefault(e => CardEvaluation.IsValidEnemyTarget(e, _state));
        if (living == null) return false;
        pending.Context.Target = living;
        return true;
    }

    private bool CanPayCardPlayCost(CardPlayCost cost)
    {
        if (_state?.Player == null) return false;
        if (_state.Energy < cost.Energy) return false;
        if (_state.Ammo < cost.Ammo) return false;
        if (_state.Player.HP < cost.Hp) return false;
        return true;
    }

    private void PayCardPlayCost(CardPlayCost cost, CardContext context)
    {
        _state.Energy -= cost.Energy;
        _state.ConsumeAmmo(cost.Ammo, context);

        if (cost.Hp > 0)
            _state.Player.TakeDamage(new DamageInfo(cost.Hp, null, true));
    }

    private CardContext CreateCardPlayContext(CardData card, EnemyInstance target)
    {
        return new CardContext
        {
            State      = _state,
            Battle     = this,
            Card       = card,
            Target     = target,
            AllEnemies = _state?.Enemies,
        };
    }

    // 지금 아이템을 사용할 수 있는 상태인지 (전투 중 + 플레이어 턴). UI 버튼 활성 판정용.
    public bool CanUseItemNow => _isInBattle && _state != null
                                 && _state.Phase == BattlePhase.PlayerTurn
                                 && !_isEndingPlayerTurn
                                 && !HandCardSelector.IsSelecting; // 손패 선택 중에는 아이템 사용 불가

    public bool CanUseItem(ItemData item)
    {
        if (item == null || !CanUseItemNow || item.IsQuestItem) return false; // 의뢰 물품은 사용 불가
        if (_currentBattleType == BattleType.Boss &&
            item.ItemEffects.Any(effect => effect is EscapeBattleEffect))
            return false;
        // 자동 매핑 기기는 '다음 전투' 예약형이라 전투 밖에서만 사용한다.
        if (item.lingeringEffects != null &&
            item.lingeringEffects.Any(effect => effect is RevealEnemyIntentsEffect))
            return false;
        return true;
    }

    // 아이템 사용. 카드 사용(TryPlayCard)과 동일 구조, 차이는 비용 없음 / 인벤토리에서 소비 / ctx.Item 세팅.
    public bool TryUseItem(ItemData item, EnemyInstance target)
    {
        if (_state == null || item == null) return false;
        if (!CanUseItem(item)) return false;

        // SelectTarget 아이템은 유효한 적 타겟 필요 (타겟팅 UI 미구현)
        if (item.UseMode == ItemData.ItemUseMode.SelectTarget &&
            (target == null || target.IsDead || !_state.Enemies.Contains(target)))
            return false;

        var ctx = new CardContext
        {
            State      = _state,
            Battle     = this,
            Card       = null,     // 카드 아님
            Item       = item,     // 아이템
            Target     = target,
            AllEnemies = _state.Enemies,
        };

        BeginHandChangeBatch();   // 아이템 효과가 손패를 건드릴 수 있어 카드와 동일하게 배치로 묶음
        try
        {
            EffectRunner.ExecuteImmediate(item.ItemEffects, ctx);
        }
        finally
        {
            EndHandChangeBatch();
        }

        if (ItemInventoryManager.Instance != null)
        {
            // 지속 효과가 있으면 이번 전투에 즉시 적용 + 남은 전투 수 등록 후 소비.
            // 없으면 그냥 소비 → OnInventoryChanged로 바 자동 갱신.
            ItemInventoryManager.Instance.ConsumeWithLingering(item, ctx);
        }
        return true;
    }

    // 연막 수류탄 전용. 보상 없이 전투를 끝내고 맵으로 돌아간다. 보스전에서는 실패한다.
    public bool TryEscapeBattle()
    {
        if (!_isInBattle || _state == null || _currentBattleType == BattleType.Boss)
            return false;

        StopAllCoroutines();
        _isEndingPlayerTurn = false;
        _isInBattle = false;

        foreach (var enemy in _state.Enemies)
            if (enemy != null) enemy.OnDied -= CheckVictory;

        OnBattleEscaped?.Invoke();
        if (GameManager.Instance != null) GameManager.Instance.SetPhase(GamePhase.Map);
        if (MapUIController.Instance != null) MapUIController.Instance.OpenMap();
        Debug.Log("[BattleManager] 연막 수류탄으로 전투에서 이탈했습니다. 보상은 생성되지 않습니다.");
        return true;
    }

    // 드로우 더미의 끝을 '위'로 보고 지정 장수만큼 비용 없이 순서대로 사용한다.
    // 대상 지정 카드는 살아있는 적 하나를 무작위로 고르며, 사용 불가 카드는 버린 더미로 보낸다.
    public void PlayTopDrawPileCardsForFree(int count)
    {
        if (!CanUseItemNow || count <= 0) return;
        StartCoroutine(PlayTopDrawPileCardsForFreeSequence(count));
    }

    private IEnumerator PlayTopDrawPileCardsForFreeSequence(int count)
    {
        for (int i = 0; i < count && _isInBattle; i++)
        {
            if (_state.DrawPile.Count == 0)
            {
                if (_state.DiscardPile.Count == 0) yield break;
                _state.DrawPile.AddRange(_state.DiscardPile);
                _state.DiscardPile.Clear();
                Shuffle(_state.DrawPile);
            }

            int topIndex = _state.DrawPile.Count - 1;
            CardData card = _state.DrawPile[topIndex];
            _state.DrawPile.RemoveAt(topIndex);
            if (card == null) continue;

            if (card.IsUnplayable)
            {
                _state.DiscardPile.Add(card);
                continue;
            }

            var ctx = CreateCardPlayContext(card, null);
            if (CardEvaluation.GetUseMode(ctx) == CardData.CardUseMode.SelectEnemy)
            {
                var living = _state.Enemies.Where(e => CardEvaluation.IsValidEnemyTarget(e, _state)).ToList();
                if (living.Count == 0) yield break;
                ctx.Target = living[_rnd.Next(living.Count)];
            }

            ctx.Modifiers.Commit(ctx);
            OnCardPlayed?.Invoke(card);
            OnCardMotionRequested?.Invoke(new CardMotionRequest(card));
            _state.Player.Statuses.NotifyCardPlayed(ctx, _state.Player);
            yield return EffectRunner.ExecuteSequence(card.ActiveEffects, ctx);
            AmmoStatusEvents.NotifyCardResolved(_state, ctx);

            if (card.IsExhaust || card.Type == CardData.CardType.Power)
                _state.ExhaustPile.Add(card);
            else
                _state.DiscardPile.Add(card);

            RefreshAllEnemyIntents();
            yield return null;
        }
    }
    
    private IEnumerator ExecuteEffectsSequence(System.Collections.Generic.IReadOnlyList<CardEffect> effects, CardContext ctx)
    {
        yield return EffectRunner.ExecuteSequence(effects, ctx);
        RefreshAllEnemyIntents();
    }

    public void RefreshAllEnemyIntents()
    {
        if (_state?.Enemies == null) return;
        foreach (var enemy in _state.Enemies)
        {
            if (enemy != null && !enemy.IsDead)
                enemy.NotifyIntentChanged();
        }
    }

    private void HandlePlayerDamaged(int actualDamage)
    {
        if (actualDamage > 0 && _state != null)
            _state.PlayerLostHpThisTurn = true;
    }

    // ─────────────────────────────────────────────
    // 카드 더미 조작 (Effect에서 호출 가능)
    // ─────────────────────────────────────────────

    public void TakeOutCardtoHand(int reservedSlots = 0)
    {
        int limit = BattleState.MaxHandSize - Mathf.Max(0, reservedSlots);
        if (_state.Hand.Count >= limit)
        {
            Debug.Log("손패가 가득 참.");
            return;
        }

        bool drew = false;
        for (int i = 0; i < _state.DrawCount && _state.Hand.Count < limit; i++)
        {
            if (_state.DrawPile.Count == 0)
            {
                if (_state.DiscardPile.Count == 0)
                {
                    Debug.Log("뽑을 카드 더미와 버릴 카드 더미가 모두 비어있음.");
                    break;
                }
                _state.DrawPile.AddRange(_state.DiscardPile);
                _state.DiscardPile.Clear();
                Shuffle(_state.DrawPile);
            }

            int idx = _rnd.Next(0, _state.DrawPile.Count);
            _state.Hand.Add(_state.DrawPile[idx]);
            _state.DrawPile.RemoveAt(idx);
            drew = true;
        }

        if (drew) NotifyHandChanged();
    }

    // DrawEffect에서 특정 매수만큼 드로우
    public void DrawCards(int count)
    {
        if (_state == null || count <= 0) return;

        bool drew = false;
        for (int i = 0; i < count && !_state.HandIsFull; i++)
        {
            if (_state.DrawPile.Count == 0)
            {
                if (_state.DiscardPile.Count == 0) break;
                _state.DrawPile.AddRange(_state.DiscardPile);
                _state.DiscardPile.Clear();
                Shuffle(_state.DrawPile);
            }

            int idx = _rnd.Next(0, _state.DrawPile.Count);
            _state.Hand.Add(_state.DrawPile[idx]);
            _state.DrawPile.RemoveAt(idx);
            drew = true;
        }

        if (drew) NotifyHandChanged();
    }

    public void AddCardToDrawPile(CardData card)
    {
        if (_state == null || card == null) return;
        _state.DrawPile.Add(_state.CreateCard(card));
        Shuffle(_state.DrawPile);
    }

    public void AddCardToDiscardPile(CardData card)
    {
        if (_state == null || card == null) return;
        _state.DiscardPile.Add(_state.CreateCard(card));
    }

    // 손패의 특정 카드를 버린 카드 더미로 보낸다 (DiscardEffect 등에서 호출).
    // 이미 손패에 없으면 아무 일도 하지 않는다 — 선택 대기 중 손패가 비는 경우를 조용히 흘려보낸다.
    public bool DiscardCardFromHand(CardData card)
    {
        if (_state == null || card == null) return false;
        if (!_state.Hand.Remove(card)) return false;

        _state.DiscardPile.Add(card);
        NotifyHandChanged();
        return true;
    }

    // 카드 한 장을 런타임 복사본으로 만들어 손패에 추가한다.
    public void AddCardToHand(CardData card)
    {
        if (_state == null || card == null || _state.HandIsFull) return;

        _state.Hand.Add(_state.CreateCard(card));
        NotifyHandChanged();
    }

    // 이미 전투 안에 있는 카드(소멸 더미에서 꺼낸 것 등)를 복사하지 않고 그대로 손패에 넣는다. 가득이면 버린 더미로.
    public void ReturnCardToHand(CardData card)
    {
        if (_state == null || card == null) return;
        if (_state.HandIsFull) { _state.DiscardPile.Add(card); return; }
        _state.Hand.Add(card);
        NotifyHandChanged();
    }

    public void AddCardsToHand(IEnumerable<CardData> cards)
    {
        if (_state == null || cards == null) return;
        bool added = false;
        foreach (var card in cards)
        {
            if (_state.HandIsFull) break;
            if (card == null) continue;
            _state.Hand.Add(_state.CreateCard(card));
            added = true;
        }
        if (added) NotifyHandChanged();
    }

    public List<CardData> GetRandomCardsFromPlayerDeck(int count, bool allowDuplicates = false)
    {
        var selectedCards = new List<CardData>();
        var playerDeck = DeckManager.Instance?.PlayerDeck;
        if (count <= 0 || playerDeck == null || playerDeck.Count == 0) return selectedCards;

        var candidates = new List<CardData>();
        foreach (var card in playerDeck)
        {
            if (card != null) candidates.Add(card);
        }

        if (candidates.Count == 0) return selectedCards;

        for (int i = 0; i < count; i++)
        {
            if (candidates.Count == 0) break;

            int index = _rnd.Next(0, candidates.Count);
            selectedCards.Add(candidates[index]);

            if (!allowDuplicates)
                candidates.RemoveAt(index);
        }

        return selectedCards;
    }

    // ─────────────────────────────────────────────
    // 동료 스킬 (지시). 기획: Docs/기획/동료_스킬.md
    // ─────────────────────────────────────────────

    private void SetupCompanionSkills()
    {
        _state.CompanionSkills.Clear();
        if (CooperationManager.Instance == null) return;
        foreach (var charState in CooperationManager.Instance.GetJoinedInRunCharStates())
        {
            var skill = charState.charData != null ? charState.charData.skill : null;
            if (skill == null) continue;
            _state.CompanionSkills.Add(new CompanionSkillSlot(
                charState, skill, CooperationManager.IsSkillEnhanced(charState), TrainingSession.IsActive));
        }
        OnCompanionSkillsChanged?.Invoke();
    }

    // 카드를 낼 수 있는 때와 같다 (내 턴, 턴 종료 처리·손패 선택 중이 아님)
    public bool CanUseCompanionSkill(CompanionSkillSlot slot)
    {
        if (slot == null || !slot.IsReady || !CanUseItemNow || !_state.CompanionSkills.Contains(slot)) return false;
        if (slot.Skill.selectEnemy && !_state.Enemies.Any(e => !e.IsDead)) return false;
        return true;
    }

    public bool TryUseCompanionSkill(CompanionSkillSlot slot, EnemyInstance target)
    {
        if (!CanUseCompanionSkill(slot)) return false;
        if (slot.Skill.selectEnemy && (target == null || target.IsDead || !_state.Enemies.Contains(target)))
            return false;

        var ctx = new CardContext
        {
            State      = _state,
            Battle     = this,
            Target     = target,
            AllEnemies = _state.Enemies,
        };

        slot.Consume();
        OnCompanionSkillsChanged?.Invoke();
        OnCompanionSkillUsed?.Invoke(slot);
        Debug.Log($"[BattleManager] 동료 스킬 '{slot.Skill.skillName}' ({slot.Owner.charID}{(slot.Enhanced ? ", 인연 강화" : "")})");
        StartCoroutine(ExecuteEffectsSequence(slot.Skill.EffectsOf(slot.Enhanced), ctx));
        return true;
    }

    // ─────────────────────────────────────────────
    // 승리 판정
    // ─────────────────────────────────────────────

    private readonly HashSet<EnemyInstance> _processedEnemyDeaths = new();

    public void SpawnEnemies(IEnumerable<EnemyData> enemies)
    {
        if (_state == null || enemies == null || !_isInBattle) return;
        var spawned = new List<EnemyInstance>();
        foreach (var data in enemies)
            if (data != null) spawned.Add(RegisterEnemy(data));
        foreach (var enemy in spawned) enemy.Statuses.NotifyBattleStart(_state, enemy);
        if (spawned.Count > 0) OnEnemiesChanged?.Invoke();
    }

    private void CheckVictory()
    {
        // 사망한 적은 기록/동료 사망 판정을 위해 유지한다. 패시브의 사망 효과를 먼저 처리한다.
        foreach (var enemy in new List<EnemyInstance>(_state.Enemies))
        {
            if (!enemy.IsDead || !_processedEnemyDeaths.Add(enemy)) continue;
            enemy.Statuses.NotifyDeath(_state, enemy);
        }

        // 살아남은 적에게 쓰러진 동료 수를 알린다 (3인 보스의 동료 사망 페이즈 등)
        int dead = 0;
        foreach (var e in _state.Enemies)
            if (e.IsDead) dead++;
        foreach (var e in _state.Enemies)
            if (!e.IsDead)
            {
                e.NotifyAlliesDefeated(dead);
                EnemyTargeting.ReleaseProtectionIfAlone(e, _state);
            }

        foreach (var e in _state.Enemies)
            if (!e.IsDead) return;
        Victory();
    }

    private void Victory()
    {
        // 승리 후 손패를 그대로 두면 맵으로 돌아갔을 때 손패가 가로채져서 맵 스크롤과 노드 클릭이 동작하지 않는 문제가 있었다.
        // 손패를 버리는 배치 처리로 해결. 승리 시 손패는 어차피 초기화되므로, 승리 후에 OnHandChanged가 한 번만 호출되도록...
        BeginHandChangeBatch();
        _isInBattle = false;
        try
        {
            foreach (var card in _state.Hand)
                _state.DiscardPile.Add(card);
            _state.Hand.Clear();
            NotifyHandChanged();
        }
        finally
        {
            EndHandChangeBatch();
        }

        var rewardData = GameManager.Instance.GetRewardProbability(_currentBattleType);
        // 보상 RNG — 노드 좌표로 재시드된 스트림이라 같은 노드면 항상 같은 보상.
        // 시드 규칙/스트림 구분은 RunRng에 통합돼 있다.
        var rewardRng = RunRng.For(RngStream.Reward,
                                   RunData.Instance.currentFloor,
                                   RunData.Instance.currentNodeIndex);
        var reward    = new BattleReward(GameManager.Instance.cardPools, rewardData, rewardRng);
        Debug.Log($"<color=#4ADE80>[BattleManager] 전투 승리! ({_currentBattleType}) 모든 적을 무찔렀습니다.</color>");
        foreach (var slot in _state.CompanionSkills) slot.OnBattleWon(); // 전투 충전 스킬: 일반·엘리트·보스 모두 1
        OnBattleVictory?.Invoke(reward);
        foreach (var e in _state.Enemies)
            e.OnDied -= CheckVictory;
    }

    private void Defeat()
    {
        _isInBattle = false;
        Debug.Log($"<color=#F87171>[BattleManager] 전투 패배... 플레이어가 쓰러졌습니다.</color>");
        OnBattleDefeat?.Invoke();
    }

    // ─────────────────────────────────────────────
    // 내부 유틸
    // ─────────────────────────────────────────────

    private void NotifyHandChanged()
    {
        if (_handChangeBatchDepth > 0) { _hasPendingHandChange = true; return; }
        OnHandChanged?.Invoke();
    }

    // 충전식 무기(WeaponData.ShotLimit)의 남은 사격 횟수. 제한이 없는 무기는 -1
    public int WeaponShotsLeft => WeaponCharges.Left(_state?.CurrentWeapon);
    public event Action<WeaponData> OnWeaponDepleted; // 사용 횟수를 다 써서 기본 무기로 돌아감

    // 사격 한 번을 센다. 다 쓰면 그 무기로 바꾸는 카드를 런 덱 · 전투 더미에서 빼고 기본 무기로 돌아간다.
    private void SpendWeaponCharge(WeaponData weapon)
    {
        WeaponCharges.Add(weapon);
        if (!WeaponCharges.IsSpent(weapon)) return;
        if (DeckManager.Instance != null)
            DeckManager.Instance.RemoveCardsWhere(c => BattleState.ChangesWeaponTo(c, weapon));
        _state.RemoveWeaponChangeCards(weapon);
        Debug.Log($"[BattleManager] 무기 사용 횟수 소진: {weapon.WeaponName} → 기본 무기로 복귀");
        OnWeaponDepleted?.Invoke(weapon);
        if (_state.CurrentWeapon == weapon && _isInBattle) _state.ChangePlayerWeapon(RunLoadout.Usable, forced: true); // 소진은 변경 금지 중에도 바꾼다
        else NotifyHandChanged();
    }

    // 무기 장착 · 조정간 전환은 BattleState가 전부 처리한다 (BattleState.ChangePlayerWeapon / ToggleFireMode).
    // 여기서는 그 결과를 화면에 알리기만 한다
    public bool ChangePlayerWeapon(WeaponData weapon) => _state != null && _state.ChangePlayerWeapon(weapon);
    public bool ToggleFireMode() => _state != null && _state.ToggleFireMode();

    public event Action OnFireModeChanged; // 조정간(단발 / 연사)이 바뀜. 무기를 바꿔 단발로 돌아간 때도 알린다

    private void HandleWeaponChanged(WeaponData weapon)
    {
        NotifyHandChanged();
        OnWeaponChanged?.Invoke(weapon);
        OnFireModeChanged?.Invoke();
    }

    private void HandleFireModeChanged()
    {
        NotifyHandChanged();
        OnFireModeChanged?.Invoke();
    }

    private void OnDestroy()
    {
        _state?.ReleaseRuntimeCards();
        if (Instance == this) Instance = null;
    }

    private void BeginHandChangeBatch() => _handChangeBatchDepth++;

    private void EndHandChangeBatch()
    {
        _handChangeBatchDepth--;
        if (_handChangeBatchDepth > 0) return;
        bool changed = _hasPendingHandChange;
        _hasPendingHandChange = false;
        if (changed) OnHandChanged?.Invoke();
    }

    private void Shuffle(List<CardData> deck)
    {
        for (int i = 0; i < deck.Count; i++)
        {
            int j = _rnd.Next(i, deck.Count);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
    }

    // 반복 사용되는 WaitForSeconds 객체를 현재 설정값 기준으로 다시 만든다.
    private void RefreshWaitCache()
    {
        _lungeOutWait = new WaitForSeconds(_lungeOutWaitDuration);
        _lungeBackAndPostActionWait = new WaitForSeconds(_lungeBackWaitDuration + _postActionDelay);
    }

#if UNITY_EDITOR
    // Inspector 값 변경 시 에디터에서 대기 객체 캐시를 최신 값으로 갱신한다.
    private void OnValidate()
    {
        RefreshWaitCache();
    }
#endif

    // ─────────────────────────────────────────────
    // 테스트용 (빌드 전 제거)
    // ─────────────────────────────────────────────

    public void TestVictory(BattleType battleType)
    {
        _currentBattleType = battleType;
        Victory();
    }

    private void Update()
    {
        if (Keyboard.current[Key.V].wasPressedThisFrame)
            TestVictory(BattleType.Normal);

#if UNITY_EDITOR
        if (_state?.Player != null)
            _passiveDebugView = _state.Player.DebugPassiveInfo;
#endif
    }
}

// 카드 모션 요청. 맞는 순간을 알려 줄 수 있는 모션이면 HasImpactTiming을 켜고, 그 순간 MarkImpact를 부른다
public sealed class CardMotionRequest
{
    public readonly CardData Card;
    public bool HasImpactTiming;
    public bool ImpactReached { get; private set; }
    public CardMotionRequest(CardData card) => Card = card;
    public void MarkImpact() => ImpactReached = true;
}

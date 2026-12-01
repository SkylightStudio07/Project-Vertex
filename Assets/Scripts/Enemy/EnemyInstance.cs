// ============================================================
// filename   : EnemyInstance.cs
// description   : EnemyData SO의 런타임 래퍼.
//             전투 중 HP, 블록, 패시브(상태이상 포함)를 보유.
//             퍼포먼스 문제 때문에 일부러 MonoBehaviour 상속 안 했으니까 수정 ㄴㄴ.
// ============================================================

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemyInstance : ICombatant
{
    public EnemyData Data { get; private set; }

    private int _hp;
    private int _block;
    private readonly List<IPassiveLogic> _passives = new();
    private readonly StatusContainer _statuses;

    // 패턴 진행 인덱스. openingActions가 있으면 우선 그걸 먼저 진행하고, 끝나면 activityPatterns로 넘어감
    private int _openingIndex;
    private int _patternIndex;
    // 랜덤 패턴일 때 직전 행동과 다른 것을 뽑기 위한 난수
    private System.Random _rng;
    // 자동 매핑처럼 미래 인텐트를 확인했을 때 랜덤 적의 다음 행동도 실제 실행과 일치해야 한다.
    // 미리 뽑은 행동을 큐에 보존하고 AdvancePattern에서 그대로 소비한다.
    private readonly List<EnemyAction> _queuedRandomActions = new();
    // 적의 현재 인텐트
    private EnemyAction _action;

    // 현재 페이즈. -1이면 기본 패턴(EnemyData의 openingActions/activityPatterns).
    private int _phaseIndex = -1;
    private EnemyPhase CurrentPhase => _phaseIndex >= 0 ? Data.phases[_phaseIndex] : null;
    private List<EnemyAction> CurrentOpenings => CurrentPhase != null ? CurrentPhase.openingActions : Data.openingActions;
    private List<EnemyAction> CurrentPatterns => CurrentPhase != null ? CurrentPhase.activityPatterns : Data.activityPatterns;
    private EnemyActivityPatternType CurrentPatternType => CurrentPhase != null ? CurrentPhase.activityPatternType : Data.activityPatternType;
    public int PhaseIndex => _phaseIndex;
    private int _alliesDefeated; // 같은 전투에서 쓰러진 다른 적 수 (BattleManager가 알려준다)

    public int  HP     => _hp;
    public int  MaxHP  => Data.health;
    public int  Block  => _block;
    public bool IsDead => _hp <= 0;
    public List<IPassiveLogic> Passives => _passives;
    public StatusContainer Statuses => _statuses;

    public Sprite EnemySprite { get; private set; }
    public Sprite[] IdleFrames => Data != null ? Data.idleFrames : null;
    public float IdleFrameRate => (Data != null && Data.idleFrameRate > 0.01f) ? Data.idleFrameRate : 12f;
    // 지금 행동에 따로 지정된 모션 (EnemyData.actionMotions). 없으면 null
    public EnemyData.ActionMotion CurrentMotion => Data != null ? Data.MotionFor(GetCurrentAction()) : null;
    // 아래 셋은 지금 행동 기준 — 행동별 모션이 있으면 그 시트, 없으면 기본 공격 시트
    public Sprite[] AttackFrames => CurrentMotion?.frames ?? (Data != null ? Data.attackFrames : null);
    public float AttackFrameRate
    {
        get
        {
            var m = CurrentMotion;
            if (m != null) return m.frameRate > 0.01f ? m.frameRate : 24f;
            return (Data != null && Data.attackFrameRate > 0.01f) ? Data.attackFrameRate : 16f;
        }
    }
    public float AttackScale
    {
        get
        {
            var m = CurrentMotion;
            if (m != null && m.scale > 0.01f) return m.scale;
            return Data != null ? Data.AttackScaleMultiplier : 1f;
        }
    }
    public float AttackHitDelay(float fallback)
    {
        var m = CurrentMotion;
        if (m != null && m.hitDelay >= 0f) return m.hitDelay;
        return Data != null && Data.attackHitDelay >= 0f ? Data.attackHitDelay : fallback;
    }
    public float SpriteScale => (Data != null && Data.spriteScale > 0.01f) ? Data.spriteScale : 1.0f;
    public float IntentOffsetY => Data != null ? Data.intentOffsetY : 0f;
    // 이번 행동에 공격 모션(시트 · 돌진)을 재생하는가
    // 강화(버프) 행동은 어떤 적이든 돌진하지 않는다 — 금빛 실루엣 파동(BattleImpactFx)으로만 보여 준다
    public bool PlaysAttackMotionNow
    {
        get
        {
            if (CurrentMotion != null) return true; // 행동별 모션이 있으면 강화 · 방어 행동이어도 재생한다
            var intent = GetCurrentAction()?.intentType;
            if (intent == IntentType.Buff) return false;
            return Data == null || !Data.attackMotionOnAttackOnly || intent == IntentType.Attack;
        }
    }

    public event Action<int> OnDamaged;       // 실제 HP 감소량
    public event Action<int> OnBlocked;       // 방어도가 흡수한 양
    public event Action<int> OnBlockChanged;  // 현재 블록 수치(흡수/리셋 포함 — 모든 변화에 발화)
    public event Action<int> OnBlockGained;   // 실제로 늘어난 방어도량. AddBlock에서만, 0 이하면 발화 안 함
                                               // (OnBlockChanged는 흡수/리셋에도 같이 울려서 "획득 연출" 트리거로 못 씀)
    public event Action      OnDied;
    public event Action      OnIntentChanged; // GetCurrentAction()이 가리키는 행동이 바뀜 (TakeTurn 후)
    public event Action      OnActionStarted; // 행동 실행 직전 발화 — EnemyView가 공격 모션 재생에 사용
    public event Action<EnemyPhase> OnPhaseChanged; // HP 조건으로 새 페이즈에 진입함 (인텐트도 새 패턴으로 바뀐 뒤 발화)

    public EnemyInstance(EnemyData data, System.Random rng = null)
    {
        Data        = data;
        _hp         = data.health;
        EnemySprite = data.enemyImage;
        _rng = rng ?? new System.Random();
        _statuses = new StatusContainer(_passives);
        _statuses.OnChanged += () => OnIntentChanged?.Invoke();
        // 고유 패시브 (전투 시작 전에 붙여서 NotifyBattleStart도 받는다)
        if (data.startingStatuses != null)
            foreach (var s in data.startingStatuses)
                if (s?.status != null) AddPassive(s.status.CreateInstance(s.stacks, source: this));
        // 첫 인텐트 결정
        DetermineCurrentAction();
    }

    public void NotifyIntentChanged() => OnIntentChanged?.Invoke();

    // 예정 행동을 교체한다. 바로 다음 순서의 행동으로 교체하면 그 위치로 옮겨 중복 실행을 막는다.
    public bool TryReplaceCurrentAction(EnemyAction expectedAction, EnemyAction replacementAction)
    {
        if (IsDead || expectedAction == null || replacementAction == null ||
            expectedAction == replacementAction || _action != expectedAction) return false;

        bool inOpening = CurrentOpenings != null && _openingIndex < CurrentOpenings.Count;
        if (!inOpening && CurrentPatternType == EnemyActivityPatternType.Sequential &&
            CurrentPatterns != null && CurrentPatterns.Count > 0)
        {
            int nextIndex = (_patternIndex + 1) % CurrentPatterns.Count;
            if (CurrentPatterns[nextIndex] == replacementAction)
                _patternIndex = nextIndex;
        }

        _action = replacementAction;
        OnIntentChanged?.Invoke();
        return true;
    }

    // 블록 흡수 → HP 감소. 패시브 배율은 DamageCalculator가 호출 전에 이미 적용함.
    public void TakeDamage(DamageInfo info)
    {
        if (IsDead || info.Amount <= 0) return;

        bool blockBroken = false;
        int phaseBefore = _phaseIndex;
        int amount = info.Amount;

        if (!info.IsPiercing)
        {
            // 일부 관통(PiercePercent): 관통 몫은 방어도를 건너뛰고, 나머지만 방어도가 막는다
            int pierced = info.PiercedPart;
            int absorbed = Math.Min(_block, amount - pierced);
            if (absorbed > 0)
            {
                _block -= absorbed;
                amount -= absorbed;
                blockBroken = _block == 0;
                OnBlockChanged?.Invoke(_block);
                OnBlocked?.Invoke(absorbed);
            }
        }

        if (amount > 0)
        {
            _hp = Math.Max(0, _hp - amount);
            OnDamaged?.Invoke(amount);
            if (!IsDead) CheckPhaseTransition();
        }

        if (IsDead)
        {
            Debug.Log($"<color=#F87171>[Battle] 적 처치 완료: '{Data?.enemyName}' 사망!</color>");
            OnDied?.Invoke();
        }

        // 같은 피격 안에서 즉시 알린다. 사망하거나 새 페이즈에 진입하면 그 처리를 우선한다.
        if (!IsDead && blockBroken && _phaseIndex == phaseBefore)
            _statuses.NotifyBlockBroken(this);
    }

    // 같은 전투의 다른 적이 쓰러졌을 때 BattleManager가 호출 — 동료 사망 조건 페이즈 검사용.
    public void NotifyAlliesDefeated(int count)
    {
        if (IsDead) return;
        _alliesDefeated = count;
        CheckPhaseTransition();
    }

    // 다음 페이즈 조건을 만족했으면 그 페이즈로 넘어간다. 한 번에 여러 조건을 넘으면 가장 뒤 페이즈로.
    private void CheckPhaseTransition()
    {
        if (Data.phases == null || Data.phases.Count == 0 || MaxHP <= 0) return;

        float ratio = (float)_hp / MaxHP;
        int next = _phaseIndex;
        for (int i = _phaseIndex + 1; i < Data.phases.Count; i++)
        {
            var phase = Data.phases[i];
            if (phase == null) continue;
            bool met = phase.trigger == EnemyPhaseTrigger.AlliesDefeated
                ? _alliesDefeated >= phase.alliesDefeated
                : ratio <= phase.hpRatioThreshold;
            if (met) next = i;
        }
        if (next == _phaseIndex) return;

        _phaseIndex = next;
        _openingIndex = 0;
        _patternIndex = 0;
        _queuedRandomActions.Clear();
        DetermineCurrentAction();
        Debug.Log($"<color=#F59E0B>[Battle] '{Data.enemyName}' 페이즈 {_phaseIndex + 1} 진입 (HP {_hp}/{MaxHP})</color>");
        OnPhaseChanged?.Invoke(CurrentPhase);
        OnIntentChanged?.Invoke();
    }

    public void AddBlock(int amount) => AddBlockRaw(_statuses.ModifyBlockGain(amount, this));

    // 방어도 보정 없이 그대로 얻는다 (부여 시점에 이미 보정을 반영해 고정한 수치용)
    public void AddBlockRaw(int amount)
    {
        if (amount <= 0) return;
        _block += amount;
        OnBlockChanged?.Invoke(_block);
        OnBlockGained?.Invoke(amount);
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || IsDead) return;
        _hp = Math.Min(MaxHP, _hp + amount);
    }

    public void ResetBlock()
    {
        if (_block == 0) return;
        _block = 0;
        OnBlockChanged?.Invoke(_block);
    }

    // 패시브 추가 — 같은 타입이면 스택 합산
    public void AddPassive(IPassiveLogic passive)
    {
        _statuses.Add(passive);
    }

    public void StartTurnPassives(BattleState state)
    {
        _statuses.NotifyTurnStart(state, this);
    }

    public void EndTurnPassives(BattleState state)
    {
        _statuses.NotifyTurnEnd(state, this);
    }

    public void RemoveExpiredPassives()
    {
        _statuses.RemoveExpired();
    }

    public EnemyAction GetCurrentAction()
    {
        if (GetStun(out var stun) != null) return stun.skippedAction;
        if (CurrentPatterns == null || CurrentPatterns.Count == 0)
            return null;

        return _action;
    }

    public bool IsStunned => GetStun(out _) != null;

    private StatusInstance GetStun(out StunStatusBehavior behavior)
    {
        foreach (var passive in _statuses.Entries)
            if (passive is StatusInstance status && !status.IsExpired && status.Definition != null)
                foreach (var rule in status.Definition.Behaviors)
                    if (rule is StunStatusBehavior stun) { behavior = stun; return status; }
        behavior = null;
        return null;
    }

    public bool TrySkipStunnedAction()
    {
        var status = GetStun(out _);
        if (status == null) return false;
        status.ReduceMagnitude(1);
        _statuses.RemoveExpired();
        OnIntentChanged?.Invoke();
        return true;
    }

    public void AdvancePattern()
    {
        if(CurrentOpenings != null && _openingIndex < CurrentOpenings.Count)
        {
            _openingIndex++;
        }
        else if (CurrentPatterns != null && CurrentPatterns.Count > 0 && CurrentPatternType == EnemyActivityPatternType.Sequential)
            _patternIndex = (_patternIndex + 1) % CurrentPatterns.Count;

        DetermineCurrentAction();
    }

    private void DetermineCurrentAction()
    {
        if (CurrentOpenings != null && _openingIndex < CurrentOpenings.Count)
        {
            _action = CurrentOpenings[_openingIndex];
            return;
        }

        var patterns = CurrentPatterns;
        if(patterns == null || patterns.Count == 0)
        {
            _action = null;
            return;
        }

        if (CurrentPatternType == EnemyActivityPatternType.Random)
        {
            if (_queuedRandomActions.Count > 0)
            {
                _action = _queuedRandomActions[0];
                _queuedRandomActions.RemoveAt(0);
            }
            else
            {
                _action = GetRandomAction(patterns);
            }
        }
        else
        {
            _action = patterns[_patternIndex % patterns.Count];
        }
    }

    // 현재 행동 다음에 실행될 행동들을 반환한다. 랜덤 패턴은 여기서 미리 결정해 큐에 넣으므로
    // UI에 보인 결과와 실제 행동 순서가 달라지지 않는다.
    public IReadOnlyList<EnemyAction> GetUpcomingActions(int count)
    {
        var result = new List<EnemyAction>();
        if (count <= 0 || Data == null) return result;

        var stunStatus = GetStun(out var stun);
        if (stunStatus != null)
        {
            for (int i = 1; i < stunStatus.Stacks && result.Count < count; i++) result.Add(stun.skippedAction);
            if (_action != null && result.Count < count) result.Add(_action);
        }

        var openings = CurrentOpenings;
        var patterns = CurrentPatterns;
        int openingIndex = _openingIndex;
        int patternIndex = _patternIndex;
        bool inOpening = openings != null && openingIndex < openings.Count;
        int randomQueueIndex = 0;
        EnemyAction previous = _action;

        for (int i = result.Count; i < count; i++)
        {
            EnemyAction next = null;
            if (inOpening)
            {
                openingIndex++;
                if (openingIndex < openings.Count)
                {
                    next = openings[openingIndex];
                }
                else
                {
                    inOpening = false;
                    next = GetPatternPreview(patterns, ref patternIndex, ref randomQueueIndex, previous, false);
                }
            }
            else
            {
                next = GetPatternPreview(patterns, ref patternIndex, ref randomQueueIndex, previous, true);
            }

            if (next == null) break;
            result.Add(next);
            previous = next;
        }

        return result;
    }

    private EnemyAction GetPatternPreview(
        List<EnemyAction> patterns,
        ref int patternIndex,
        ref int randomQueueIndex,
        EnemyAction previous,
        bool advanceSequential)
    {
        if (patterns == null || patterns.Count == 0) return null;

        if (CurrentPatternType == EnemyActivityPatternType.Sequential)
        {
            if (advanceSequential) patternIndex = (patternIndex + 1) % patterns.Count;
            return patterns[patternIndex % patterns.Count];
        }

        while (_queuedRandomActions.Count <= randomQueueIndex)
        {
            EnemyAction prior = _queuedRandomActions.Count > 0
                ? _queuedRandomActions[_queuedRandomActions.Count - 1]
                : previous;
            _queuedRandomActions.Add(GetRandomActionAvoiding(patterns, prior));
        }
        return _queuedRandomActions[randomQueueIndex++];
    }

    private EnemyAction GetRandomActionAvoiding(List<EnemyAction> patterns, EnemyAction previous)
    {
        if (patterns.Count == 1) return patterns[0];
        EnemyAction next;
        int guard = 0;
        do { next = patterns[_rng.Next(patterns.Count)]; }
        while (next == previous && ++guard < 16);
        return next;
    }

    private EnemyAction GetRandomAction(List<EnemyAction> patterns)
    {
        if (patterns == null || patterns.Count == 0)
            return null;
        if (patterns.Count == 1)
            return patterns[0];

        // 직전 확정 행동과 다른 것을 우선 뽑아 같은 행동 연속을 완화한다. 전투 시드(_rng)로 결정론 보장.
        EnemyAction next;
        int guard = 0;
        do { next = patterns[_rng.Next(patterns.Count)]; }
        while (next == _action && ++guard < 16);
        return next;
    }

    // 표시할 의도 종류는 EnemyAction에 명시하고, 효과에서는 공격 수치만 계산한다.
    public int? GetIntentDamageAmount()
        => GetIntentDamageAmount(out _, out _);

    // 총피해량은 강공격 판정에, 타격당 피해와 타수는 의도 UI 표시에 사용한다.
    public int? GetIntentDamageAmount(out int? damagePerHit, out int hitCount)
    {
        damagePerHit = null;
        hitCount = 0;
        var action = GetCurrentAction();
        var state = BattleManager.Instance?.State;
        if (action?.effects == null || state == null) return null;

        var context = new CardContext
        {
            State = state,
            Battle = BattleManager.Instance,
            ActingEnemy = this,
            SourceOverride = this,
            PrimaryTargetOverride = state.Player,
            AllEnemies = state.Enemies,
        };
        var preview = EffectRunner.Preview(action.effects, context);
        damagePerHit = preview.DamagePerHit;
        hitCount = preview.HitCount;
        return preview.HasDamage ? preview.TotalDamage : null;
    }

    // 행동 실행 직전 알림. EnemyView가 공격 모션(전진→후퇴 등)을 트리거하는 데 사용.
    // BattleManager(다른 클래스)에서 이벤트를 직접 invoke할 수 없어서 래퍼로 노출.
    public void NotifyActionStarted() => OnActionStarted?.Invoke();

    // 현재 패턴의 효과를 실행하고 다음 패턴으로 진행한다.
    // 턴 시작·종료 패시브와 생존 확인은 호출부(BattleManager의 코루틴 등) 책임.
    // battle은 CardContext.Battle을 채우기 위해서만 필요 (DrawEffect 등 일부 효과가 참조).
    public void ExecuteCurrentAction(BattleState state, BattleManager battle)
    {
        if (TrySkipStunnedAction()) return;
        var action = GetCurrentAction();
        if (action != null && action.effects != null)
        {
            var ctx = new CardContext
            {
                State       = state,
                Battle      = battle,
                ActingEnemy = this,
                AllEnemies  = state.Enemies,
            };
            EffectRunner.ExecuteImmediate(action.effects, ctx);
        }

        state.Player?.Statuses.NotifyIncomingEnemyActionEnd(state, state.Player, this, action);
        _statuses.NotifyEnemyActionEnd(state, this, action);
        AdvancePattern();
        OnIntentChanged?.Invoke(); // 다음 턴에 보여줄 인텐트가 바뀌었으니 뷰 갱신 알림
    }

    public IEnumerator ExecuteCurrentActionCoroutine(BattleState state, BattleManager battle)
    {
        if (TrySkipStunnedAction()) yield break;
        var action = GetCurrentAction();
        if (action != null && action.effects != null)
        {
            var context = new CardContext
            {
                State = state,
                Battle = battle,
                ActingEnemy = this,
                SourceOverride = this,
                PrimaryTargetOverride = state.Player,
                AllEnemies = state.Enemies,
            };
            yield return EffectRunner.ExecuteSequence(action.effects, context);
        }

        state.Player?.Statuses.NotifyIncomingEnemyActionEnd(state, state.Player, this, action);
        _statuses.NotifyEnemyActionEnd(state, this, action);
        AdvancePattern();
        OnIntentChanged?.Invoke();
    }

    // 턴 시작 패시브 → 생존 확인 → 행동 실행 → 턴 종료 패시브의 동기 버전.
    // BattleManager는 이제 코루틴으로 단계별 호출하지만, 연출 없이 즉시 처리해야 하는
    // 테스트/디버그 코드를 위해 남겨둔다.
    // 반환값: 이번 턴에 실제로 행동을 실행했는지 여부.
    public bool TakeTurn(BattleState state, BattleManager battle)
    {
        if (IsDead) return false;

        StartTurnPassives(state);
        if (IsDead) return false; // 패시브로 죽었으면 행동하지 않음

        if (TrySkipStunnedAction())
        {
            if (!state.Player.IsDead) EndTurnPassives(state);
            return false;
        }

        NotifyActionStarted();
        ExecuteCurrentAction(state, battle);
        if (!IsDead && !state.Player.IsDead) EndTurnPassives(state);
        return true;
    }
}

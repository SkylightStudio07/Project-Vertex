using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 전투 내 플레이어를 ICombatant로 표현하는 래퍼.
// HP/MaxHP는 런 영속 데이터인 GameManager에서 읽고,
// Block·Passives는 전투 스코프에서 관리한다.
public class PlayerCombatant : ICombatant
{
    private int _block;
    private readonly List<IPassiveLogic> _passives = new();
    private readonly StatusContainer _statuses;

    public PlayerCombatant() => _statuses = new StatusContainer(_passives);

    public int HP     => GameManager.Instance.PlayerHP;
    public int MaxHP  => GameManager.Instance.MaxPlayerHP;
    public int Block  => _block;
    public bool GainedBlockThisTurn { get; private set; }
    public void ResetBlockGainHistory() => GainedBlockThisTurn = false;
    public bool IsDead => HP <= 0;
    public List<IPassiveLogic> Passives => _passives;
    public StatusContainer Statuses => _statuses;

    public event Action<int> OnDamaged;
    public event Action<int> OnBlocked; // 블록으로 흡수한 데미지량. ResetBlock()으로 0이 되는 것과는 구분된 신호.
    public event Action<int> OnBlockGained; // 방어도 카드 등으로 실제로 늘어난 방어도량(패시브 보정 후). 0 이하면 발화 안 함.
    public event Action      OnDied;
    public event Action<int> OnHealed; // 실제로 오른 체력 (최대 체력에 막힌 만큼은 빠진다)

    public void TakeDamage(DamageInfo info)
    {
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
                OnBlocked?.Invoke(absorbed);
            }
        }

        if (amount > 0)
            GameManager.Instance.TakeDamage(amount);

        OnDamaged?.Invoke(amount);
        if (IsDead) OnDied?.Invoke();
    }

    // 최종 방어도가 음수가 되지 않도록 패시브 보정 후 Max(0)로 하한 처리.
    // 실제로 증가한 만큼만 OnBlockGained로 알린다 — 패시브가 보정을 음수로 걸어서
    // 순증가가 없거나(0 이하) 오히려 줄어드는 경우엔 "방어도 획득" 연출을 띄우면 안 되기 때문.
    public void AddBlock(int amount) => ApplyBlockGain(PreviewBlockGain(amount));

    // 민첩 등 방어도 보정 없이 그대로 얻는다 (부여 시점에 이미 보정을 반영해 고정한 수치용)
    public void AddBlockRaw(int amount) => ApplyBlockGain(amount);

    private void ApplyBlockGain(int finalAmount)
    {
        int before = _block;
        _block = Math.Max(0, _block + finalAmount);
        int gained = _block - before;

        if (gained > 0)
        {
            GainedBlockThisTurn = true;
            OnBlockGained?.Invoke(gained);
        }
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || GameManager.Instance == null) return;
        int before = GameManager.Instance.PlayerHP;
        GameManager.Instance.HealPlayer(amount);
        int healed = GameManager.Instance.PlayerHP - before;
        if (healed > 0) OnHealed?.Invoke(healed);
    }

    // 패시브 보정이 반영된 "이번에 얻게 될" 방어도 획득량. AddBlock과 같은 계산의 읽기 전용 버전 —
    // 카드 설명문의 보정 수치 표시(BlockEffect.GetDisplayValue)에서 사용한다.
    public int PreviewBlockGain(int amount)
    {
        return _statuses.ModifyBlockGain(amount, this);
    }

    public void ResetBlock() => _block = 0;

    // 패시브 추가. StatusInstance의 병합 정책은 StatusContainer가 처리한다.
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

#if UNITY_EDITOR
    public List<string> DebugPassiveInfo => _passives
        .Select(p => p is StatusInstance s
            ? $"{s.Definition?.DisplayName ?? "Missing Status"} (x{s.Stacks})"
            : p.GetType().Name)
        .ToList();
#endif
}

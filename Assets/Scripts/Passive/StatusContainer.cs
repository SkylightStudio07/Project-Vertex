using System;
using System.Collections.Generic;

// 플레이어와 적이 공유하는 상태/패시브 저장소.
public sealed class StatusContainer
{
    private readonly List<IPassiveLogic> _entries;

    public event Action OnChanged;
    // 상태가 새로 붙거나 겹쳐 쌓였을 때 (상태, 이번에 더해진 수치). 전투 연출(BattleImpactFx)이 "취약 +2"를 띄운다
    public event Action<StatusInstance, int> OnStatusAdded;

    public StatusContainer(List<IPassiveLogic> entries) => _entries = entries;
    public IReadOnlyList<IPassiveLogic> Entries => _entries;

    public void Add(IPassiveLogic passive)
    {
        if (passive == null) return;

        if (passive is StatusInstance incoming)
        {
            foreach (var entry in _entries)
            {
                if (entry is StatusInstance existing && existing.TryMerge(incoming))
                {
                    OnChanged?.Invoke();
                    OnStatusAdded?.Invoke(existing, incoming.Stacks);
                    return;
                }
            }
        }

        _entries.Add(passive);
        OnChanged?.Invoke();
        if (passive is StatusInstance added) OnStatusAdded?.Invoke(added, added.Stacks);
    }

    public StatusInstance Find(StatusDefinition definition)
    {
        if (definition == null) return null;
        foreach (var entry in _entries)
            if (entry is StatusInstance status && status.Definition == definition) return status;
        return null;
    }

    // Separate 정책이면 같은 정의가 여러 인스턴스로 있을 수 있으므로 스택을 합산한다 (그 외 정책은 항상 하나)
    public int GetMagnitude(StatusDefinition definition)
    {
        if (definition == null) return 0;
        int total = 0;
        foreach (var entry in _entries)
            if (entry is StatusInstance status && status.Definition == definition) total += status.Stacks;
        return total;
    }

    public int GetTotalMagnitude(StatusDisposition disposition)
    {
        int total = 0;
        foreach (var entry in _entries)
            if (entry is StatusInstance status && status.Definition != null &&
                status.Definition.GetDisposition(status.Stacks) == disposition)
                total += Math.Abs(status.Stacks);
        return total;
    }

    public bool Has(StatusDefinition definition, int minimumMagnitude = 1)
        => Math.Abs(GetMagnitude(definition)) >= Math.Max(0, minimumMagnitude);

    public bool HasDisposition(StatusDisposition disposition, int minimumMagnitude = 1)
        => GetTotalMagnitude(disposition) >= Math.Max(0, minimumMagnitude);

    public void Modify(StatusDefinition definition, StatusStackOperation operation, int amount)
    {
        if (definition == null) return;
        bool found = false;
        int remainingReduce = amount; // Reduce는 먼저 얻은 인스턴스부터 차례로 깎는다
        foreach (var entry in _entries)
        {
            if (entry is not StatusInstance status || status.Definition != definition) continue;
            switch (operation)
            {
                case StatusStackOperation.Reduce:
                    if (remainingReduce <= 0) break;
                    int before = Math.Abs(status.Stacks);
                    status.ReduceMagnitude(remainingReduce);
                    remainingReduce -= before - Math.Abs(status.Stacks);
                    break;
                case StatusStackOperation.Multiply: status.MultiplyMagnitude(amount); break;
                case StatusStackOperation.Set:
                    // 여러 인스턴스면 첫 인스턴스에 값을 두고 나머지는 지운다
                    if (found) status.RemoveAll(); else status.SetMagnitude(amount);
                    break;
                case StatusStackOperation.RemoveAll: status.RemoveAll(); break;
            }
            found = true;
        }
        if (!found) return;
        RemoveExpired();
        OnChanged?.Invoke();
    }

    public int ModifyBlockGain(int amount, ICombatant owner)
    {
        foreach (var entry in _entries)
            amount = entry.ModifyBlockGain(amount, owner);
        return Math.Max(0, amount);
    }

    public CardPlayCost ModifyCardPlayCost(CardPlayCost cost, CardContext context)
    {
        foreach (var entry in _entries)
            if (entry is StatusInstance status)
                cost = status.ModifyCardPlayCost(cost, context);

        cost.ClampToNonNegative();
        return cost;
    }

    public bool AllowsCardPlay(CardContext context)
    {
        foreach (var entry in _entries)
            if (entry is StatusInstance status && !status.AllowsCardPlay(context)) return false;
        return true;
    }

    public void NotifyBattleStart(BattleState state, ICombatant owner)
    {
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
            passive.OnBattleStart(CardContext.CreatePassiveContext(state, owner, null, passive), owner);
        RemoveExpired();
    }

    public void NotifyEnemyActionEnd(BattleState state, EnemyInstance owner, EnemyAction action)
    {
        foreach (var passive in new List<IPassiveLogic>(_entries))
            if (passive is StatusInstance status && status.Definition != null)
            {
                var context = CardContext.CreatePassiveContext(state, owner, null, status);
                foreach (var behavior in status.Definition.Behaviors)
                    behavior?.OnEnemyActionEnd(status, context, action);
            }
        RemoveExpired();
    }

    public void NotifyIncomingEnemyActionEnd(BattleState state, ICombatant owner, EnemyInstance attacker, EnemyAction action)
    {
        foreach (var passive in new List<IPassiveLogic>(_entries))
            if (passive is StatusInstance status && !status.IsExpired && status.Definition != null)
            {
                var context = CardContext.CreatePassiveContext(state, owner, attacker, status);
                foreach (var behavior in status.Definition.Behaviors)
                    behavior?.OnIncomingEnemyActionEnd(status, context, action);
            }
        RemoveExpired();
    }

    // 사망 효과는 BattleManager가 승리 판정 전에 개체당 한 번 호출한다.
    public void NotifyDeath(BattleState state, ICombatant owner)
    {
        foreach (var passive in new List<IPassiveLogic>(_entries))
            if (passive is StatusInstance status && !status.IsExpired && status.Definition != null)
            {
                var context = CardContext.CreatePassiveContext(state, owner, null, status);
                foreach (var behavior in status.Definition.Behaviors)
                    behavior?.OnDeath(status, context, owner);
            }
        RemoveExpired();
    }

    public void NotifyCardPlayed(CardContext context, ICombatant owner)
    {
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
        {
            var passiveContext = CardContext.CreatePassiveContext(
                context?.State,
                owner,
                context?.PrimaryTarget,
                passive,
                parent: context);
            passive.OnCardPlayed(passiveContext, owner);
        }
        RemoveExpired();
    }

    // 주인이 상태를 새로 얻었다 (ApplyStatusEffect). 얻은 상태 자신에게도 알린다 — 그 상태가 반응하는지는 behavior가 정한다
    public void NotifyStatusGained(CardContext context, ICombatant owner, StatusDefinition gained, int amount)
    {
        if (gained == null || amount <= 0) return;
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
        {
            if (passive is not StatusInstance status || !_entries.Contains(passive)) continue;
            var passiveContext = CardContext.CreatePassiveContext(context?.State, owner, context?.PrimaryTarget, passive, parent: context);
            status.OnStatusGained(passiveContext, owner, gained, amount);
        }
        RemoveExpired();
    }

    public void NotifyTurnStart(BattleState state, ICombatant owner)
    {
        RemoveExpired();
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
            if (passive is StatusInstance status) status.ResetTurnUsage();
        foreach (var passive in snapshot)
        {
            if (owner.IsDead) break;
            if (!_entries.Contains(passive)) continue;
            passive.OnTurnStart(CardContext.CreatePassiveContext(state, owner, null, passive), owner);
        }
        TickDurations(snapshot, StatusDurationPolicy.DecreaseOnTurnStart, owner);
    }

    public void NotifyTurnEnd(BattleState state, ICombatant owner)
    {
        RemoveExpired();
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
        {
            if (owner.IsDead) break;
            if (!_entries.Contains(passive)) continue;
            passive.OnTurnEnd(CardContext.CreatePassiveContext(state, owner, null, passive), owner);
        }
        TickDurations(snapshot, StatusDurationPolicy.DecreaseOnTurnEnd, owner);
    }

    private void TickDurations(List<IPassiveLogic> snapshot, StatusDurationPolicy timing, ICombatant owner)
    {
        // 이번 이벤트에서 새로 등록된 인스턴스는 즉시 감소시키지 않는다. 기존 인스턴스에 병합된 수치는 감소 대상이다.
        // 적이 플레이어에게 건 상태는 기존대로 첫 감소를 건너뛴다.
        // 적이 자신에게 건 턴 종료 감소 상태도 부여한 행동 직후 사라지지 않도록 첫 감소를 건너뛴다.
        // 자기 턴 시작에 감소하는 상태(동기화 중·불가침)는 다음 행동 전에 정상 만료한다.
        foreach (var passive in snapshot)
            if (passive is StatusInstance status && _entries.Contains(passive))
            {
                bool skipFirstTick = status.Source is EnemyInstance &&
                    (owner is PlayerCombatant ||
                     object.ReferenceEquals(status.Source, owner) && timing == StatusDurationPolicy.DecreaseOnTurnEnd);
                status.TickDown(timing, skipFirstTick);
            }
        RemoveExpired();
        OnChanged?.Invoke();
    }

    // 체력이 줄지 않고 방어도만 정확히 소진된 경우에도 상태에 알린다.
    public void NotifyBlockBroken(ICombatant owner)
    {
        foreach (var entry in new List<IPassiveLogic>(_entries))
        {
            if (owner.IsDead) break;
            if (entry is not StatusInstance status || status.IsExpired ||
                status.Definition == null || !_entries.Contains(status)) continue;

            foreach (var behavior in status.Definition.Behaviors)
            {
                if (owner.IsDead || status.IsExpired || !_entries.Contains(status)) break;
                behavior?.OnBlockBroken(status, owner);
            }
        }
        RemoveExpired();
    }

    public void NotifyAfterDamageTaken(
        BattleState state,
        ICombatant owner,
        ICombatant attacker,
        int actualDamage,
        CardContext originContext = null)
    {
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
        {
            var context = CardContext.CreatePassiveContext(
                state,
                owner,
                attacker,
                passive,
                actualDamage,
                originContext);
            passive.OnAfterDamageTaken(context, owner);
        }
        RemoveExpired();
    }

    public void NotifyAfterDamageDealt(
        BattleState state,
        ICombatant owner,
        ICombatant target,
        int actualDamage,
        CardContext originContext = null)
    {
        var snapshot = new List<IPassiveLogic>(_entries);
        foreach (var passive in snapshot)
        {
            var context = CardContext.CreatePassiveContext(
                state,
                owner,
                target,
                passive,
                actualDamage,
                originContext);
            passive.OnAfterDamageDealt(context, owner);
        }
        RemoveExpired();
    }

    public void RemoveExpired()
    {
        bool anyRemoved = false;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i] is StatusInstance status && status.IsExpired)
            {
                _entries.RemoveAt(i);
                anyRemoved = true;
            }
        }
        if (anyRemoved)
            OnChanged?.Invoke();
    }
}

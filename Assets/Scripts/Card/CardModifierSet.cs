using System;
using System.Collections.Generic;
using System.Linq;

// 카드 한 번의 평가/실행에 적용할 변경 결과. UI는 새로 평가하고 실행은 확정한 결과를 유지한다.
public sealed class CardModifierSet
{
    private sealed class Entry
    {
        public StatusInstance Status;
        public StatusBehavior Behavior;
        public CardModifier Modifier;
    }

    public static readonly CardModifierSet Empty = new(Array.Empty<Entry>());
    private readonly Entry[] _entries;
    private bool _committed;

    private CardModifierSet(Entry[] entries) => _entries = entries;

    // 상태를 변경하지 않고 규칙만 수집한다. 같은 우선순위는 상태 등록 순서로 적용한다.
    public static CardModifierSet Capture(CardContext context)
    {
        if (context?.State?.Player == null || context.Card == null ||
            context.TriggeringPassive != null || context.Source != context.State.Player)
            return Empty;

        var entries = new List<Entry>();
        foreach (var passive in context.State.Player.Passives)
        {
            if (passive is not StatusInstance status || status.IsExpired || status.Definition == null) continue;
            foreach (var behavior in status.Definition.Behaviors)
            {
                var modifier = behavior?.CreateCardModifier(status, context);
                if (modifier != null)
                    entries.Add(new Entry { Status = status, Behavior = behavior, Modifier = modifier });
            }
        }
        return entries.Count == 0 ? Empty
            : new CardModifierSet(entries.OrderBy(entry => entry.Modifier.Priority).ToArray());
    }

    public CardData.CardUseMode ResolveUseMode(CardData.CardUseMode original)
    {
        if (original == CardData.CardUseMode.Unplayable) return original;
        foreach (var entry in _entries) original = entry.Modifier.ModifyUseMode(original);
        return original;
    }

    public EffectTargetMode ResolveTargetMode(EffectTargetMode original)
    {
        foreach (var entry in _entries) original = entry.Modifier.ModifyTargetMode(original);
        return original;
    }

    public float DamageMultiplier
    {
        get
        {
            float multiplier = 1f;
            foreach (var entry in _entries) multiplier *= entry.Modifier.DamageMultiplier;
            return UnityEngine.Mathf.Max(0f, multiplier);
        }
    }

    // 사용 성공 후에만 호출한다. 상태 소모 이후에도 위 변경 결과는 그대로 유지한다.
    public void Commit(CardContext context)
    {
        if (_committed || _entries.Length == 0 || context?.State?.Player == null) return;
        _committed = true;
        foreach (var entry in _entries)
            if (!entry.Status.IsExpired)
                entry.Behavior.OnCardModifierCommitted(entry.Status, context);
        context.State.Player.RemoveExpiredPassives();
    }
}

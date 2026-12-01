// ============================================================
// filename   : CardModifierSet.cs
// 작성자    : Bai Kyungmin
// 작성일    : 2026-11-30
// description   : 한 번의 카드 평가·실행에 적용할 상태 변경 결과를 보관하고 사용 확정을 알리는 클래스.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 현재 카드에 적용되는 변경 규칙을 수집·보관하는 클래스 추가.
// Capture는 상태를 소모하지 않고 규칙을 수집하며, 우선순위와 상태 등록 순서에 따라 적용.
// Commit은 사용 성공 시 한 번만 상태에 알리고 만료 상태를 정리하여 손패 설명 갱신을 유도.
// 상태가 소모된 뒤에도 확정한 변경 결과를 유지해 실행 대기 중인 카드와 다단 공격의 대상·배율이 풀리지 않도록 함.
// ============================================================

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

// ============================================================
// filename   : EffectTargetSelector.cs
// 작성자    : xidsf
// 작성일    : 2026-09-07
// description   : 시전자·단일 대상·전체 적·무작위 적 등의 효과 적용 대상을 선택하는 구조체.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 상태가 변경한 대상을 설명문과 실제 효과에 함께 반영.
// GetDisplayText 추가 및 Resolve의 대상 판정을 CardEvaluation.GetTargetMode로 통일.
// 기존 대상 이름 정의를 활용해 설명문 문자열을 직접 치환하지 않고 {인덱스.targets}를 표시.
// 플레이어가 적을 단일 대상으로 선택할 때 현재 전투 소속·생존·보호 여부를 공통 규칙으로 검사.
// ============================================================

using System;
using System.Collections.Generic;

public enum EffectTargetMode
{
    Source,
    PrimaryTarget,
    AllOpponents,
    RandomOpponent,
}

[Serializable]
public struct EffectTargetSelector
{
    public EffectTargetMode mode;

    public EffectTargetSelector(EffectTargetMode mode) => this.mode = mode;

    public static EffectTargetSelector Source => new(EffectTargetMode.Source);
    public static EffectTargetSelector PrimaryTarget => new(EffectTargetMode.PrimaryTarget);

    public override string ToString() => mode switch
    {
        EffectTargetMode.Source => "자신",
        EffectTargetMode.PrimaryTarget => "선택한 대상",
        EffectTargetMode.AllOpponents => "모든 적",
        EffectTargetMode.RandomOpponent => "무작위 적",
        _ => mode.ToString(),
    };

    public string GetDisplayText(CardContext context)
        => new EffectTargetSelector(CardEvaluation.GetTargetMode(mode, context)).ToString();

    public List<ICombatant> Resolve(CardContext context)
    {
        var result = new List<ICombatant>();
        if (context?.State == null) return result;

        ICombatant source = context.Source;
        var effectiveMode = CardEvaluation.GetTargetMode(mode, context);
        switch (effectiveMode)
        {
            case EffectTargetMode.Source:
                AddAlive(result, source);
                break;
            case EffectTargetMode.PrimaryTarget:
                // 상태로 적 선택 방식이 된 효과도 일반적인 적 선택 규칙을 따른다.
                if (source != context.State.Player || context.PrimaryTarget is not EnemyInstance enemy ||
                    CardEvaluation.IsValidEnemyTarget(enemy, context.State))
                    AddAlive(result, context.PrimaryTarget);
                break;
            case EffectTargetMode.AllOpponents:
                AddOpponents(result, context, source);
                break;
            case EffectTargetMode.RandomOpponent:
                var opponents = new List<ICombatant>();
                AddOpponents(opponents, context, source);
                if (opponents.Count > 0)
                {
                    int index = context.Battle != null
                        ? context.Battle.Rnd.Next(opponents.Count)
                        : UnityEngine.Random.Range(0, opponents.Count);
                    result.Add(opponents[index]);
                }
                break;
        }
        return result;
    }

    private static void AddOpponents(List<ICombatant> result, CardContext context, ICombatant source)
    {
        if (source is EnemyInstance)
        {
            AddAlive(result, context.State.Player);
            return;
        }

        if (context.State.Enemies == null) return;
        foreach (var enemy in context.State.Enemies)
            if (!EnemyTargeting.IsProtected(enemy, context.State)) AddAlive(result, enemy);
    }

    private static void AddAlive(List<ICombatant> result, ICombatant combatant)
    {
        if (combatant != null && !combatant.IsDead) result.Add(combatant);
    }
}

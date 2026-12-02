// ============================================================
// filename   : ClearBlockEffect.cs
// 작성자    : Bai Kyungmin
// 작성일    : 2026-11-30
// description   : 선택된 대상의 현재 방어도를 제거하는 카드 효과.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 도어 브리칭의 방어도 제거를 구현하기 위한 효과 추가.
// EffectTargetSelector로 대상을 선택한 뒤 ResetBlock을 호출하여 기존 방어도 변경 알림을 활용.
// 상태에 따라 광역이 단일 대상으로 바뀌면 방어도 제거 대상도 같은 선택 규칙을 따르도록 함.
// ============================================================

[System.Serializable]
public sealed class ClearBlockEffect : CardEffect
{
    public EffectTargetSelector targets = new(EffectTargetMode.AllOpponents);

    public override void Execute(CardContext context)
    {
        if (context?.State == null) return;
        foreach (var target in targets.Resolve(context))
            target.ResetBlock();
    }
}

// ============================================================
// filename   : AmmoConsumeAllDamageEffect.cs
// 작성자    : SkylightStudio07
// 작성일    : 2026-07-08
// description   : 남은 탄약을 모두 소비해 탄약 수에 비례한 단발 또는 다단 피해를 주는 효과.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 탄약당 피해 계수 표시와 실제 피해 요청을 공통 평가 경로에 연결.
// GetDisplayValue를 추가하여 CardContext의 변경 결과에 따른 피해 배율을 설명의 damagePerAmmo에 반영.
// 실제 피해는 CardEvaluation.DealDamage로 요청하여 기존 DamageCalculator의 HP 차감 흐름을 사용.
// ============================================================

// 남은 탄약을 전량 소모한다. 기본은 damagePerAmmo × 소모량의 단발 피해,
// separateHits를 켜면 탄약 하나당 damagePerAmmo의 개별 타격을 준다.
// (슬더스의 '소용돌이'처럼 자원을 전부 태우는 카드). 탄약 0이면 아무 일도 없음.
// 카드 자체의 ammoCost는 0이어야 함 — 코스트로 먼저 차감되면 여기서 셀 탄약이 줄어든다.
[System.Serializable]
public class AmmoConsumeAllDamageEffect : CardEffect
{
    public int damagePerAmmo = 8;
    public bool separateHits;
    public EffectTargetSelector targets = EffectTargetSelector.PrimaryTarget;

    // 탄약당 피해 계수도 영거리 사격 배율로 표시한다. 실제 피해에는 실행 시 한 번만 곱한다.
    public override int GetDisplayValue(string fieldName, int rawValue, CardContext context)
    {
        if (fieldName != nameof(damagePerAmmo) || context?.State?.Player == null) return rawValue;
        var preview = context.CreateAmmoPreview();
        return UnityEngine.Mathf.RoundToInt(rawValue * preview.Modifiers.DamageMultiplier);
    }

    public override void Execute(CardContext ctx)
    {
        if (ctx?.State == null) return;

        int ammo = ctx.State.Ammo;
        if (ammo <= 0) return;

        ctx.State.ConsumeAmmo(ammo, ctx);

        int damage = (separateHits ? damagePerAmmo : damagePerAmmo * ammo) + AmmoStatusEvents.DamageBonus(ctx);
        int hits = separateHits ? ammo : 1;
        foreach (var target in targets.Resolve(ctx))
            for (int i = 0; i < hits && !target.IsDead; i++)
                CardEvaluation.DealDamage(new DamageInfo(damage, ctx.Source, false, true), target, ctx);
    }
}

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

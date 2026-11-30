// 상태가 카드에 제공하는 변경 규칙. 생성 시 값을 확정하며 상태의 수명을 참조하지 않는다.
public abstract class CardModifier
{
    public virtual int Priority => 0;
    public virtual CardData.CardUseMode ModifyUseMode(CardData.CardUseMode current) => current;
    public virtual EffectTargetMode ModifyTargetMode(EffectTargetMode current) => current;
    public virtual float DamageMultiplier => 1f;
}

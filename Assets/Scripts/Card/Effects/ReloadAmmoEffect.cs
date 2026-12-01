// 현재 총기의 최대 탄약으로 재장전한다. 일반 탄약 획득(AddAmmoEffect)과는 별도 동작이다.
// "빈 탄창이면 ~" 같은 조건부 효과는 이 효과 앞에 ConditionalEffect(PlayerAmmoCondition)로 건다.
[System.Serializable]
public class ReloadAmmoEffect : CardEffect
{
    public override void Execute(CardContext context)
    {
        context?.State?.ReloadAmmo(byCard: true);
    }
}

// 이번 턴 동안 카드로 총기를 바꿀 수 없게 한다 (퀵 스왑). 전환 효과 뒤에 둘 것.
// 금지 중에 낸 전환 카드는 전환만 일어나지 않고 나머지 효과는 그대로 실행된다.
// 충전식 무기가 소진돼 기본 무기로 돌아가는 것은 막지 않는다.
[System.Serializable]
public class LockWeaponChangeEffect : CardEffect
{
    public override void Execute(CardContext context)
    {
        if (context?.State != null) context.State.WeaponChangeLocked = true;
    }
}

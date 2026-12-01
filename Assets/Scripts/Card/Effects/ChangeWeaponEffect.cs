[System.Serializable]
public class ChangeWeaponEffect : CardEffect
{
    public WeaponData weapon;

    public override void Execute(CardContext context)
    {
        // 플레이어에 적용하는 전투 효과. 빈 이벤트 Context에는 적용하지 않는다.
        if (context?.State?.Player == null) return;
        context.State.ChangePlayerWeapon(weapon); // 장착은 BattleState 한 곳에서 처리한다 (사용 횟수 소진 검사 포함)
    }
}

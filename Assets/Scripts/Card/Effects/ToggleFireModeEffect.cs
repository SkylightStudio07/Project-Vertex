// 조정간을 전환한다 (단발 ↔ 연사). 조정간이 없는 총을 들고 있으면 아무 일도 하지 않는다.
[System.Serializable]
public class ToggleFireModeEffect : CardEffect
{
    public override void Execute(CardContext context)
    {
        if (context?.State?.Player == null) return;
        if (context.Battle != null && context.Battle.State == context.State)
            context.Battle.ToggleFireMode();
        else
            context.State.ToggleFireMode();
    }
}

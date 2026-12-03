// 다음 재장전까지 현재 총기의 최대 탄약을 늘리고 그만큼 탄약을 채운다 (확장 탄창).
// 재장전 효과 뒤에 둘 것 — 재장전이 이전 확장을 지우므로 앞에 두면 바로 사라진다.
// 전투 내내 유지되는 확장은 IncreaseMagazineEffect를 쓴다.
[System.Serializable]
public class TemporaryMagazineEffect : CardEffect
{
    public int amount = 1;

    public override void Execute(CardContext context) => context?.State?.AddTemporaryMagazine(amount);
}

using System.Collections.Generic;

// 사용 횟수가 정해진 무기(WeaponData.ShotLimit)가 이번 런에서 몇 발 쐈는지.
// 런 단위 — 새 런 덱을 만들 때(DeckManager.InitializeStartingDeck) 비운다.
public static class WeaponCharges
{
    private static readonly Dictionary<WeaponData, int> s_used = new();

    public static void Reset() => s_used.Clear();

    public static int Used(WeaponData weapon)
        => weapon != null && s_used.TryGetValue(weapon, out int n) ? n : 0;

    // 남은 횟수. 제한이 없는 무기는 -1
    public static int Left(WeaponData weapon)
        => weapon == null || weapon.ShotLimit <= 0 ? -1 : System.Math.Max(0, weapon.ShotLimit - Used(weapon));

    public static bool IsSpent(WeaponData weapon) => Left(weapon) == 0;

    public static void Add(WeaponData weapon)
    {
        if (weapon == null || weapon.ShotLimit <= 0) return;
        s_used[weapon] = Used(weapon) + 1;
    }
}

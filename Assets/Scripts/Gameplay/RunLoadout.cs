using UnityEngine;

// 이번 런(또는 훈련)에 들고 나간 무기. 전투는 시작할 때마다 이 무기를 장착한다.
// 전환 카드로 바꾼 무기는 그 전투에서만 유지된다 — 다음 전투는 다시 여기서 시작한다.
// 고른 무기가 없으면 카탈로그의 기본 무기(WeaponCatalog.Default)다. static이라 씬을 넘어 유지된다.
public static class RunLoadout
{
    private static WeaponData s_weapon;

    public static WeaponData Weapon => s_weapon != null ? s_weapon : WeaponCatalog.Default;

    // 전투 시작 · 충전식 무기 소진 때 장착할 무기. 런 무기의 사용 횟수가 남아 있지 않으면 기본 무기
    public static WeaponData Usable => WeaponCharges.IsSpent(Weapon) ? WeaponCatalog.Default : Weapon;

    public static void Select(WeaponData weapon) => s_weapon = weapon;
    public static void Clear() => s_weapon = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_weapon = null;
}

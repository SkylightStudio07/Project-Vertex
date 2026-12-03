using UnityEngine;

// 이번 런(또는 훈련)에 들고 나간 무기. 전투는 시작할 때마다 이 무기를 장착한다.
// 전환 카드로 바꾼 무기는 그 전투에서만 유지된다 — 다음 전투는 다시 여기서 시작한다.
//
// 정해지는 순서:
//   1. 임시 지정(Select) — 훈련장이 고른 총기. 훈련이 끝나면 Clear로 푼다
//   2. 시작 무기(Choose) — 출정 준비 화면에서 고른, 해금된 무기. 저장된다 (PlayerRecord)
//   3. 카탈로그의 기본 무기 (WeaponCatalog.Default)
public static class RunLoadout
{
    private static WeaponData s_weapon;

    public static WeaponData Weapon => s_weapon != null ? s_weapon : StartWeapon;

    // 출정 준비에서 고른 시작 무기. 고른 적이 없거나, 해금이 안 됐거나, 카탈로그에서 빠졌으면 기본 무기.
    // 저장 기록은 플레이 중에만 읽는다 (에디터 테스트가 개발자의 저장 상태에 흔들리지 않게)
    public static WeaponData StartWeapon
    {
        get
        {
            if (!Application.isPlaying) return WeaponCatalog.Default;
            string key = PlayerRecord.StartWeaponKey;
            if (!string.IsNullOrEmpty(key))
                foreach (var weapon in WeaponCatalog.All)
                    if (weapon != null && PlayerRecord.KeyOf(weapon) == key)
                        return WeaponUnlocks.IsUnlocked(weapon) ? weapon : WeaponCatalog.Default;
            return WeaponCatalog.Default;
        }
    }

    // 전투 시작 · 충전식 무기 소진 때 장착할 무기. 런 무기의 사용 횟수가 남아 있지 않으면 기본 무기
    public static WeaponData Usable => WeaponCharges.IsSpent(Weapon) ? WeaponCatalog.Default : Weapon;

    // 시작 무기를 고른다 (출정 준비). 해금되지 않은 무기는 고를 수 없다
    public static bool Choose(WeaponData weapon)
    {
        if (!WeaponUnlocks.IsUnlocked(weapon)) return false;
        PlayerRecord.SetStartWeapon(weapon);
        return true;
    }

    // 임시 지정 (훈련장). 해금 여부와 상관없다
    public static void Select(WeaponData weapon) => s_weapon = weapon;
    public static void Clear() => s_weapon = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_weapon = null;
}

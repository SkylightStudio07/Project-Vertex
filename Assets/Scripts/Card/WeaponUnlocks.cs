using System.Collections;
using System.Collections.Generic;
using System.Reflection;

// 시작 무기 해금. 런에서 어떤 총기로 바꾸는 카드(ChangeWeaponEffect)를 처음 얻으면
// 그 총기가 풀려서, 다음부터 출정 준비 화면에서 시작 무기로 고를 수 있다.
// 기본 무기(WeaponCatalog.Default)는 처음부터 풀려 있다. 기록은 PlayerRecord에 남는다.
// 기획: Docs/기획/무기_시스템.md 11절
public static class WeaponUnlocks
{
    public static bool IsUnlocked(WeaponData weapon)
        => weapon != null && (weapon == WeaponCatalog.Default || PlayerRecord.IsWeaponUnlocked(weapon));

    // 덱에 카드가 들어올 때 DeckManager가 부른다. 이번에 새로 풀린 무기를 돌려준다 (없으면 빈 목록)
    public static List<WeaponData> UnlockFromCard(CardData card)
    {
        var unlocked = new List<WeaponData>();
        foreach (var weapon in WeaponsSwitchedBy(card))
            if (weapon != WeaponCatalog.Default && WeaponCatalog.Contains(weapon) && PlayerRecord.UnlockWeapon(weapon))
                unlocked.Add(weapon);
        return unlocked;
    }

    // 카드가 바꿔 주는 총기 (기본 · 강화 효과, 조건부 효과 안쪽 포함)
    public static HashSet<WeaponData> WeaponsSwitchedBy(CardData card)
    {
        var found = new HashSet<WeaponData>();
        if (card == null) return found;
        Collect(card.CardEffect, found, 0);
        Collect(card.UpgradedEffects, found, 0);
        return found;
    }

    private static void Collect(IEnumerable effects, HashSet<WeaponData> found, int depth)
    {
        if (effects == null || depth > 6) return;
        foreach (var item in effects)
        {
            if (item is not CardEffect effect) continue;
            if (effect is ChangeWeaponEffect change && change.weapon != null) found.Add(change.weapon);
            // 안쪽에 효과 목록을 가진 효과 (조건부 · 처치 시 등)
            foreach (var field in effect.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (typeof(IEnumerable<CardEffect>).IsAssignableFrom(field.FieldType))
                    Collect(field.GetValue(effect) as IEnumerable, found, depth + 1);
        }
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Vertex/기록/시작 무기 전부 해금")]
    private static void UnlockAll()
    {
        foreach (var weapon in WeaponCatalog.All) PlayerRecord.UnlockWeapon(weapon);
        UnityEngine.Debug.Log("[WeaponUnlocks] 시작 무기 전부 해금");
    }
#endif
}

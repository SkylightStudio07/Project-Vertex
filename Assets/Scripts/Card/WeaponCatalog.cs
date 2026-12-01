using System.Collections.Generic;
using UnityEngine;

// 게임에 있는 모든 무기의 목록. Assets/Data/Weapons에 WeaponData 에셋을 만들면 에디터가 자동으로 여기에 넣는다
// (WeaponCatalogSync). 화면과 전투는 무기를 각자 들고 있지 않고 이 목록을 읽는다.
// 빠진 값은 WeaponCatalogTests가 잡는다. 기획: Docs/기획/무기_시스템.md 10절
[CreateAssetMenu(fileName = "WeaponCatalog", menuName = "Game Asset/Weapon Catalog")]
public class WeaponCatalog : ScriptableObject
{
    public const string ResourcePath = "WeaponCatalog"; // Assets/Resources/WeaponCatalog.asset

    [Tooltip("런과 전투가 들고 시작하는 무기. 사용 횟수를 다 쓴 충전식 무기도 이 무기로 돌아간다")]
    [SerializeField] private WeaponData defaultWeapon;
    [Tooltip("모든 무기. 이 순서대로 화면에 나온다. 새 에셋은 자동으로 끝에 붙고, 순서는 여기서 바꾼다")]
    [SerializeField] private List<WeaponData> weapons = new();

    private static WeaponCatalog s_instance;

    public static WeaponCatalog Instance
    {
        get
        {
            if (s_instance == null) s_instance = Resources.Load<WeaponCatalog>(ResourcePath);
            return s_instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_instance = null;

    public static WeaponData Default => Instance != null ? Instance.defaultWeapon : null;
    public static IReadOnlyList<WeaponData> All => Instance != null ? Instance.weapons : System.Array.Empty<WeaponData>();

    // 훈련장에서 고를 수 있는 무기 (WeaponData.ShowInTraining)
    public static List<WeaponData> ForTraining()
    {
        var list = new List<WeaponData>();
        foreach (var weapon in All)
            if (weapon != null && weapon.ShowInTraining) list.Add(weapon);
        return list;
    }

    // 무기고 · 출정 준비의 무기 칸에 나오는 무기 (WeaponData.ShowInLobby). 칸은 이 순서대로 채운다
    public static List<WeaponData> ForLobby()
    {
        var list = new List<WeaponData>();
        foreach (var weapon in All)
            if (weapon != null && weapon.ShowInLobby) list.Add(weapon);
        return list;
    }

    public static bool Contains(WeaponData weapon)
    {
        if (weapon == null) return false;
        foreach (var w in All) if (w == weapon) return true;
        return false;
    }

#if UNITY_EDITOR
    // 폴더에 있는 무기 에셋과 목록을 맞춘다 (WeaponCatalogSync). 있던 순서는 지키고, 새 무기는 끝에 붙이고, 없어진 무기는 뺀다.
    // 바뀐 것이 있으면 true
    public bool EditorSync(IReadOnlyList<WeaponData> found)
    {
        var next = new List<WeaponData>();
        foreach (var w in weapons)
            if (w != null && Has(found, w) && !next.Contains(w)) next.Add(w);
        foreach (var w in found)
            if (w != null && !next.Contains(w)) next.Add(w);

        bool changed = next.Count != weapons.Count;
        for (int i = 0; !changed && i < next.Count; i++) changed = next[i] != weapons[i];
        if (changed) weapons = next;
        return changed;
    }

    private static bool Has(IReadOnlyList<WeaponData> list, WeaponData weapon)
    {
        foreach (var w in list) if (w == weapon) return true;
        return false;
    }
#endif
}

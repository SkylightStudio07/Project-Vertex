using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Assets/Data/Weapons의 WeaponData 에셋을 WeaponCatalog에 자동으로 등록한다.
// 무기 에셋을 만들거나 지우거나 옮기면 바로 돌고, 메뉴(Tools > Vertex > 무기 카탈로그 동기화)로도 돌릴 수 있다.
public class WeaponCatalogSync : AssetPostprocessor
{
    public const string WeaponFolder = "Assets/Data/Weapons";
    public const string CatalogPath = "Assets/Resources/" + WeaponCatalog.ResourcePath + ".asset";

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        bool touched = imported.Concat(deleted).Concat(moved).Concat(movedFrom)
            .Any(p => p.StartsWith(WeaponFolder + "/") && p.EndsWith(".asset"));
        if (touched) EditorApplication.delayCall += () => Sync();
    }

    public static List<WeaponData> FindWeaponAssets()
        => AssetDatabase.FindAssets("t:WeaponData", new[] { WeaponFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => p, System.StringComparer.Ordinal)
            .Select(AssetDatabase.LoadAssetAtPath<WeaponData>)
            .Where(w => w != null)
            .ToList();

    [MenuItem("Tools/Vertex/무기 카탈로그 동기화")]
    public static void SyncFromMenu() => Debug.Log(Sync() ? "[WeaponCatalog] 목록을 갱신했습니다." : "[WeaponCatalog] 바뀐 것이 없습니다.");

    // 바뀐 것이 있으면 true. 카탈로그 에셋이 없으면 아무것도 하지 않는다
    public static bool Sync()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatalogPath);
        if (catalog == null) return false;
        if (!catalog.EditorSync(FindWeaponAssets())) return false;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssetIfDirty(catalog);
        return true;
    }
}

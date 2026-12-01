using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// 무기 카탈로그 검증. 새 무기를 만들 때 빠뜨린 값(사격 카드 · 그림 · 조정간 짝)과
// 카탈로그에 없는 무기를 가리키는 카드를 여기서 잡는다. 기획: Docs/기획/무기_시스템.md 10절
public class WeaponCatalogTests
{
    private const string PlayerCharPath = "Assets/Data/Player/PlayerChar.asset";
    private const string CardFolder = "Assets/Data/Cards";

    private static IReadOnlyList<WeaponData> Weapons => WeaponCatalog.All;

    [Test]
    public void CatalogLoadsFromResources()
    {
        var asset = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(WeaponCatalogSync.CatalogPath);
        Assert.That(asset, Is.Not.Null, $"{WeaponCatalogSync.CatalogPath}가 없습니다");
        Assert.That(WeaponCatalog.Instance, Is.SameAs(asset));
    }

    [Test]
    public void CatalogListsEveryWeaponAssetOnce()
    {
        var found = WeaponCatalogSync.FindWeaponAssets();
        Assert.That(Weapons, Has.None.Null);
        Assert.That(Weapons, Is.Unique);
        Assert.That(Weapons.Select(Name), Is.EquivalentTo(found.Select(Name)),
            "카탈로그와 Assets/Data/Weapons가 다릅니다. Tools > Vertex > 무기 카탈로그 동기화");

        // 무기 에셋은 한 폴더에만 둔다 — 다른 곳에 만들면 카탈로그에 들어오지 않는다
        var outside = AssetDatabase.FindAssets("t:WeaponData")
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !p.StartsWith(WeaponCatalogSync.WeaponFolder + "/"));
        Assert.That(outside, Is.Empty, "Assets/Data/Weapons 밖에 있는 무기 에셋");
    }

    [Test]
    public void DefaultWeaponIsUsableForever()
    {
        var def = WeaponCatalog.Default;
        Assert.That(def, Is.Not.Null, "카탈로그에 기본 무기가 없습니다");
        Assert.That(WeaponCatalog.Contains(def), Is.True);
        Assert.That(def.ShotLimit, Is.Zero, "기본 무기는 사용 횟수 제한이 없어야 합니다 (소진된 무기가 돌아올 곳)");
    }

    [Test]
    public void EveryWeaponHasItsRules()
    {
        Assert.That(Weapons.Select(w => w.WeaponName), Is.Unique, "무기 이름이 겹칩니다");
        var problems = new List<string>();
        foreach (var w in Weapons)
        {
            string n = Name(w);
            if (string.IsNullOrEmpty(w.WeaponName)) problems.Add($"{n}: 이름 없음");
            if (w.MaxAmmo <= 0) problems.Add($"{n}: 최대 탄약 0");
            if (w.ShootingCard == null) problems.Add($"{n}: 사격 카드 없음 (장착할 수 없는 무기)");
            else if (w.ShootingCard.GetAmmoCost(false) > w.MaxAmmo) problems.Add($"{n}: 사격 카드 탄약 비용이 탄창보다 큼");

            // 조정간: 연사 카드와 전환 카드는 짝으로 있어야 한다
            if (w.HasFireSelector)
            {
                if (w.FireSelectorCard == null) problems.Add($"{n}: 연사 카드는 있는데 조정간 카드가 없음 (전환할 방법이 없음)");
                else if (!BattleState.IsFireSelectorCard(w.FireSelectorCard)) problems.Add($"{n}: 조정간 카드에 ToggleFireModeEffect가 없음");
                if (w.BurstShootingCard.GetAmmoCost(false) > w.MaxAmmo) problems.Add($"{n}: 연사 카드 탄약 비용이 탄창보다 큼");
            }
            else if (w.FireSelectorCard != null) problems.Add($"{n}: 조정간 카드는 있는데 연사 카드가 없음");
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    [Test]
    public void EveryWeaponCanBeEquipped()
    {
        WeaponCharges.Reset();
        var state = new BattleState { Player = new PlayerCombatant() };
        try
        {
            foreach (var w in Weapons)
            {
                Assert.That(state.ChangePlayerWeapon(w), Is.True, $"{Name(w)}: 장착 실패");
                Assert.That(state.CurrentWeapon, Is.SameAs(w));
                Assert.That(state.Ammo, Is.EqualTo(w.MaxAmmo), $"{Name(w)}: 장착 직후 탄약");
                Assert.That(state.BurstFire, Is.False);
            }
        }
        finally { state.ReleaseRuntimeCards(); }
    }

    [Test]
    public void PlayerHasSpritesForEveryWeapon()
    {
        var player = AssetDatabase.LoadAssetAtPath<PlayerCharData>(PlayerCharPath);
        Assert.That(player, Is.Not.Null, PlayerCharPath);
        var problems = new List<string>();
        foreach (var w in Weapons)
        {
            string n = Name(w);
            var set = player.weaponVisuals.Find(v => v != null && v.weapon == w);
            if (set == null) { problems.Add($"{n}: PlayerChar.weaponVisuals에 없음 (기본 그림으로 조용히 대체됨)"); continue; }
            bool idle = set.standingSprite != null || (set.idleFrames != null && set.idleFrames.Length > 0);
            bool attack = (set.attackFrames != null && set.attackFrames.Length > 0)
                          || (set.attackClips != null && set.attackClips.Length > 0)
                          || (set.attackSequence != null && set.attackSequence.Length > 0);
            if (!idle) problems.Add($"{n}: 대기 그림 없음");
            if (!attack) problems.Add($"{n}: 공격 그림 없음");
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    // 카드가 가리키는 무기(전환 · 탄창 확장 · 무기 조건)는 비어 있지 않고 카탈로그에 있어야 한다
    [Test]
    public void CardsPointAtCatalogWeapons()
    {
        var problems = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:CardData", new[] { CardFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var card = AssetDatabase.LoadAssetAtPath<CardData>(path);
            if (card == null) continue;
            var it = new SerializedObject(card).GetIterator();
            bool enter = true;
            while (it.Next(enter))
            {
                enter = it.propertyType != SerializedPropertyType.String;
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.type != "PPtr<$WeaponData>") continue;
                var weapon = it.objectReferenceValue as WeaponData;
                if (weapon == null) problems.Add($"{path} ({it.propertyPath}): 무기가 비어 있거나 지워진 에셋");
                else if (!WeaponCatalog.Contains(weapon)) problems.Add($"{path} ({it.propertyPath}): 카탈로그에 없는 무기 {Name(weapon)}");
            }
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    private static string Name(WeaponData weapon) => weapon != null ? weapon.name : "(null)";
}

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// 무기 카탈로그 검증. 새 무기를 만들 때 빠뜨린 값(사격 카드 · 그림 · 조정간 짝 · 로비 그림)과
// 카탈로그에 없는 무기를 가리키는 카드를 여기서 잡는다. 무기 하나의 검사 항목은 WeaponValidation에 있다.
// 기획: Docs/기획/무기_시스템.md 10절
public class WeaponCatalogTests
{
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

    // 무기 인스펙터 맨 위에 나오는 "채워야 할 것"과 같은 검사 (WeaponValidation)
    [Test]
    public void EveryWeaponIsComplete()
    {
        Assert.That(Weapons.Select(w => w.WeaponName), Is.Unique, "무기 이름이 겹칩니다");
        var problems = new List<string>();
        foreach (var w in Weapons)
            foreach (string problem in WeaponValidation.Problems(w))
                problems.Add($"{Name(w)}: {problem}");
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

    // 탄착 설정: 손대지 않은 무기는 공용 연출과 같은 기본값이어야 하고, 지정한 그림 · 빔은 Resources에 있어야 한다
    [Test]
    public void ImpactSettingsAreValid()
    {
        var problems = new List<string>();
        foreach (var w in Weapons)
        {
            var impact = w.Impact;
            if (impact == null) { problems.Add($"{Name(w)}: 탄착 설정이 null"); continue; }
            if (impact.impactCount < 1) problems.Add($"{Name(w)}: 탄착 그림 개수 {impact.impactCount}");
            if (impact.impactScale <= 0f) problems.Add($"{Name(w)}: 탄착 크기 배율 {impact.impactScale}");
            if (!string.IsNullOrEmpty(impact.impactKind) && Resources.LoadAll<Sprite>("BattleFx/HitImpact/" + impact.impactKind).Length == 0)
                problems.Add($"{Name(w)}: Resources/BattleFx/HitImpact/{impact.impactKind}에 그림이 없음");
            if (!string.IsNullOrEmpty(impact.beamKind) && Resources.LoadAll<Texture2D>("BattleFx/Beam/" + impact.beamKind).Length == 0)
                problems.Add($"{Name(w)}: Resources/BattleFx/Beam/{impact.beamKind}에 그림이 없음");
            if (impact.sequence && string.IsNullOrEmpty(impact.impactKind)) problems.Add($"{Name(w)}: 이어 재생(sequence)인데 탄착 그림 이름이 없음");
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

    // 시작 무기 해금: 로비에 나오는 무기는 그 총기로 바꾸는 카드를 런에서 얻을 길이 있어야 풀 수 있다.
    // 얻는 길은 전투 보상 풀과 이벤트(레일건은 밀수꾼 이벤트에서만 나온다) 두 가지다.
    [Test]
    public void EveryLobbyWeaponCanBeUnlockedByACard()
    {
        var pool = AssetDatabase.LoadAssetAtPath<PlayerRewardPoolSO>("Assets/Data/Reward/PlayerRewardPool.asset");
        Assert.That(pool, Is.Not.Null);
        var obtainable = new HashSet<CardData>();
        foreach (var list in new[] { pool.commonCards, pool.rareCards, pool.uniqueCards })
            obtainable.UnionWith(list);

        var events = AssetDatabase.FindAssets("", new[] { "Assets/Data/Events" }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
        foreach (var path in AssetDatabase.GetDependencies(events, true))
            if (AssetDatabase.LoadAssetAtPath<CardData>(path) is CardData card) obtainable.Add(card);

        var reachable = new HashSet<WeaponData>();
        foreach (var card in obtainable) reachable.UnionWith(WeaponUnlocks.WeaponsSwitchedBy(card));

        var stuck = WeaponCatalog.ForLobby().Where(w => w != WeaponCatalog.Default && !reachable.Contains(w)).Select(Name);
        Assert.That(stuck, Is.Empty, "전환 카드를 얻을 길이 없어 영영 잠겨 있는 무기");
    }

    [Test]
    public void SwitchCardsNameTheirWeapon()
    {
        var rifle = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/돌격소총.asset");
        var swap = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Player/일반/스킬/소총 전환.asset");
        Assert.That(WeaponUnlocks.WeaponsSwitchedBy(swap), Is.EquivalentTo(new[] { rifle }));
        var plain = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Player/일반/공격/일점사.asset");
        Assert.That(WeaponUnlocks.WeaponsSwitchedBy(plain), Is.Empty);
        Assert.That(WeaponUnlocks.IsUnlocked(WeaponCatalog.Default), Is.True, "기본 무기는 처음부터 풀려 있다");
    }

    private static string Name(WeaponData weapon) => weapon != null ? weapon.name : "(null)";
}

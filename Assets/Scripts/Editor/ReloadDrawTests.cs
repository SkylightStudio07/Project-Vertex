// ============================================================
// filename   : ReloadDrawTests.cs
// 작성자    : GongJaCh
// 작성일    : 2026-11-23
// description   : 재장전 상태 효과와 손패 설명 갱신을 검증하는 EditMode 테스트.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 재장전 알림과 손패 설명 갱신 회귀 테스트 추가.
// 재장전 부가 효과 이후 알림, 미리보기 알림 차단, 실제 HandView 갱신 및 전투 교체·해제 시 구독 정리를 검증.
// ============================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// 끝없는 굴레(ReloadDraw): 재장전할 때마다 스택 수만큼 카드를 뽑는다. DrawEffect.scaling 기본값은 기존 카드에 영향이 없어야 한다.
public class ReloadDrawTests
{
    private const string ReloadDrawPath = "Assets/Data/Status/ReloadDraw.asset";
    private const string SniperPath = "Assets/Data/Weapons/스나이퍼.asset";

    private readonly List<UnityEngine.Object> _assets = new();
    private GameObject _battleObject;
    private BattleManager _previousBattle, _battle;
    private BattleState _state;
    private StatusDefinition _reloadDraw;

    private static void Singleton(Type type, object value) => type.GetProperty("Instance").SetValue(null, value);

    [SetUp]
    public void SetUp()
    {
        _previousBattle = BattleManager.Instance;
        _battleObject = new GameObject("ReloadDraw test battle");
        _battle = _battleObject.AddComponent<BattleManager>();
        Singleton(typeof(BattleManager), _battle);

        _state = new BattleState { Player = new PlayerCombatant() };
        typeof(BattleManager).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_battle, _state);
        for (int i = 0; i < 6; i++)
        {
            var card = ScriptableObject.CreateInstance<CardData>();
            _assets.Add(card);
            _state.DrawPile.Add(card);
        }

        var sniper = AssetDatabase.LoadAssetAtPath<WeaponData>(SniperPath);
        Assert.IsNotNull(sniper);
        _state.ChangePlayerWeapon(sniper); // 재장전 이벤트가 돌도록 총기를 든다 (상태를 걸기 전이라 아무것도 뽑지 않음)

        _reloadDraw = AssetDatabase.LoadAssetAtPath<StatusDefinition>(ReloadDrawPath);
        Assert.IsNotNull(_reloadDraw);
    }

    [TearDown]
    public void TearDown()
    {
        _state?.ReleaseRuntimeCards();
        if (_battleObject != null) UnityEngine.Object.DestroyImmediate(_battleObject);
        Singleton(typeof(BattleManager), _previousBattle);
        foreach (var asset in _assets)
            if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
        _assets.Clear();
    }

    private void ApplyReloadDraw() => _state.Player.AddPassive(_reloadDraw.CreateInstance(1));

    [Test]
    public void OneStack_DrawsOneCardPerReload()
    {
        ApplyReloadDraw();
        _state.ReloadAmmo();
        Assert.AreEqual(1, _state.Hand.Count);
    }

    [Test]
    public void TwoStacks_DrawTwoCardsPerReload()
    {
        ApplyReloadDraw();
        ApplyReloadDraw();
        Assert.AreEqual(2, _state.Player.Statuses.GetMagnitude(_reloadDraw), "같은 상태는 합쳐지고 스택이 더해진다");

        _state.ReloadAmmo();
        Assert.AreEqual(2, _state.Hand.Count);
    }

    [Test]
    public void DrawEffectWithoutScaling_StillDrawsFixedCount()
    {
        EffectRunner.ExecuteImmediate(new List<CardEffect> { new DrawEffect { count = 2 } },
                                      new CardContext { State = _state, Battle = _battle });
        Assert.AreEqual(2, _state.Hand.Count);
    }

    [Test]
    public void ReloadNotificationRunsAfterAmmoFlagsAndReloadEffectsAreUpdated()
    {
        _state.ChangePlayerWeapon(AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/권총.asset"));
        ApplyReloadDraw();
        int notifications = 0;
        _state.OnAmmoReloaded += () =>
        {
            notifications++;
            Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));
            Assert.That(_state.FirstAmmoUseAvailable && _state.LastAmmoUseAvailable, Is.True);
            Assert.That(_state.Hand.Count, Is.EqualTo(1), "재장전 드로우 효과 이후 알림이어야 합니다.");
        };
        _state.Ammo = 0;
        Assert.That(_state.ReloadAmmo(), Is.True);
        Assert.That(notifications, Is.EqualTo(1));
    }

    [Test]
    public void PreviewReloadDoesNotNotifyLiveHandOrChangeLiveAmmo()
    {
        int notifications = 0;
        _state.OnAmmoReloaded += () => notifications++;
        _state.Ammo = 0;
        EffectRunner.Preview(new List<CardEffect> { new ReloadAmmoEffect() }, new CardContext { State = _state });
        Assert.That(notifications, Is.Zero);
        Assert.That(_state.Ammo, Is.Zero);
    }

    [Test]
    public void ReloadRefreshesHandDescriptionWithoutDrawOrStatusChange()
    {
        var shot = PrepareEmptyPistolWithMastery();
        var hand = AttachHandDescription(shot);
        Assert.That(Plain(hand.label.text), Does.Contain("6 대미지"));
        int handChanges = 0;
        int statusChanges = 0;
        _battle.OnHandChanged += () => handChanges++;
        _state.Player.Statuses.OnChanged += () => statusChanges++;

        new ReloadAmmoEffect().Execute(new CardContext { State = _state, Battle = _battle });

        Assert.That(_state.FirstAmmoUseAvailable, Is.True);
        Assert.That(Plain(hand.label.text), Does.Contain("10 대미지"));
        Assert.That(handChanges, Is.Zero);
        Assert.That(statusChanges, Is.Zero);
    }

    [Test]
    public void HandUnsubscribesReloadWhenReboundToAnotherBattleOrDestroyed()
    {
        var shot = PrepareEmptyPistolWithMastery();
        var hand = AttachHandDescription(shot);
        var nextState = new BattleState { Player = new PlayerCombatant() };
        nextState.ChangePlayerWeapon(AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/권총.asset"));
        var mastery = FirstShotBonusStatus();
        nextState.Player.AddPassive(mastery.CreateInstance(1, 4));
        typeof(BattleManager).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_battle, nextState);
        Watch(hand.handView);

        hand.label.text = "이전 전투 알림 무시";
        _state.ReloadAmmo();
        Assert.That(hand.label.text, Is.EqualTo("이전 전투 알림 무시"));
        nextState.ReloadAmmo();
        Assert.That(Plain(hand.label.text), Does.Contain("10 대미지"));

        // EditMode에서 자동 실행되지 않는 Unity 수명주기 해제도 직접 검증한다.
        typeof(HandView).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hand.handView, null);
        UnityEngine.Object.DestroyImmediate(hand.handView.gameObject);
        hand.label.text = "해제된 손패 알림 무시";
        nextState.ReloadAmmo();
        Assert.That(hand.label.text, Is.EqualTo("해제된 손패 알림 무시"));
    }

    // 초탄 피해 상태(탄창 숙련)는 #77에서 지워졌다. 재장전으로 설명이 바뀌는 상황을 만들기 위한 테스트 전용 상태
    [Serializable]
    private sealed class FirstShotBonusBehavior : StatusBehavior
    {
        public override int CardDamageBonus(StatusInstance status, CardContext context)
            => context?.IsFirstAmmoUse == true ? status.Potency : 0;
    }

    private StatusDefinition FirstShotBonusStatus()
    {
        var def = ScriptableObject.CreateInstance<StatusDefinition>();
        _assets.Add(def);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        typeof(StatusDefinition).GetField("statusId", flags).SetValue(def, "TestFirstShotBonus");
        typeof(StatusDefinition).GetField("durationPolicy", flags).SetValue(def, StatusDurationPolicy.Permanent);
        typeof(StatusDefinition).GetField("behaviors", flags).SetValue(def, new List<StatusBehavior> { new FirstShotBonusBehavior() });
        return def;
    }

    private CardData PrepareEmptyPistolWithMastery()
    {
        var pistol = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/권총.asset");
        _state.ChangePlayerWeapon(pistol);
        var shot = _state.CreateCard(pistol.ShootingCard);
        _state.Hand.Add(shot);
        _state.ConsumeAmmo(_state.Ammo, new CardContext { State = _state, Card = shot });
        var mastery = FirstShotBonusStatus();
        _state.Player.AddPassive(mastery.CreateInstance(1, 4));
        return shot;
    }

    private (HandView handView, TMPro.TextMeshProUGUI label) AttachHandDescription(CardData shot)
    {
        GameObject NewObject(string name)
        {
            var obj = new GameObject(name);
            _assets.Add(obj);
            return obj;
        }
        var view = NewObject("Reload description card").AddComponent<CardView>();
        var label = NewObject("Reload description label").AddComponent<TMPro.TextMeshProUGUI>();
        typeof(CardView).GetField("descriptionText", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(view, label);
        typeof(CardView).GetProperty("Data").SetValue(view, shot);
        typeof(BattleManager).GetField("_isInBattle", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_battle, true);
        var handView = NewObject("Reload description hand").AddComponent<HandView>();
        var views = (List<CardView>)typeof(HandView).GetField("_cardViews", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(handView);
        views.Add(view);
        Watch(handView);
        view.RefreshDescription();
        return (handView, label);
    }

    private static void Watch(HandView handView)
        => typeof(HandView).GetMethod("WatchBattleState", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(handView, null);

    private static string Plain(string text)
        => System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// 돌격소총과 함께 넣은 카드 5장 (소총 전환 · 제압 사격 · 일점사 · 화력전개V · 전술방패) 검사.
// 총기 조건이 없는 카드라 어느 총으로도 동작해야 한다. 기대값은 카드 에셋의 수치에서 읽는다.
// 기획: Docs/기획/무기_시스템.md 9절
public class RifleCardTests
{
    private const string Root = "Assets/Data/Cards/Player/";
    private const string RifleSwap = "일반/스킬/소총 전환";
    private const string Suppress = "일반/공격/제압 사격";
    private const string FocusFire = "일반/공격/일점사";
    private const string Firepower = "희귀/파워/화력전개V";
    private const string Shield = "고유/파워/전술방패";
    private const string Shot = "테스트/권총 사격"; // 무기 사격 카드 (든 총의 사격 카드로 바뀐다)

    private GameObject _gameObject, _battleObject;
    private GameManager _previousGame;
    private BattleManager _previousBattle, _battle;
    private BattleState _state;
    private static void Field(object o, string name, object value) => o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(o, value);
    private static void Singleton(Type type, object value) => type.GetProperty("Instance").SetValue(null, value);
    private static WeaponData Weapon(string name) => AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Data/Weapons/{name}.asset");
    private static StatusDefinition Status(string name) => AssetDatabase.LoadAssetAtPath<StatusDefinition>($"Assets/Data/Status/{name}.asset");

    private CardData Card(string path, bool upgraded = false)
    {
        var template = AssetDatabase.LoadAssetAtPath<CardData>(Root + path + ".asset");
        Assert.That(template, Is.Not.Null, path);
        var card = _state.CreateCard(template);
        card.isUpgraded = upgraded;
        return card;
    }

    private static T Effect<T>(CardData card, int nth = 0) where T : CardEffect
    {
        int seen = 0;
        foreach (var e in card.ActiveEffects)
            if (e is T t && seen++ == nth) return t;
        Assert.Fail($"{card.CardName}: {typeof(T).Name} 효과 없음");
        return null;
    }

    [SetUp]
    public void SetUp()
    {
        _previousGame = GameManager.Instance; _previousBattle = BattleManager.Instance;
        Singleton(typeof(GameManager), null); Singleton(typeof(BattleManager), null);
        _gameObject = new GameObject("Rifle test game");
        var game = _gameObject.AddComponent<GameManager>();
        Singleton(typeof(GameManager), game);
        typeof(GameManager).GetProperty("PlayerHP").SetValue(game, 80);
        _battleObject = new GameObject("Rifle test battle");
        _battle = _battleObject.AddComponent<BattleManager>();
        Singleton(typeof(BattleManager), _battle);
        WeaponCharges.Reset();
        _state = new BattleState { Player = new PlayerCombatant(), Energy = 99 };
        _state.ChangePlayerWeapon(Weapon("돌격소총"));
        Field(_battle, "_state", _state); Field(_battle, "_rnd", new System.Random(1));
    }

    [TearDown]
    public void TearDown()
    {
        _state?.ReleaseRuntimeCards();
        if (_battleObject != null) Object.DestroyImmediate(_battleObject);
        if (_gameObject != null) Object.DestroyImmediate(_gameObject);
        Singleton(typeof(GameManager), _previousGame); Singleton(typeof(BattleManager), _previousBattle);
    }

    private CardContext Play(string path, Target target = null, bool upgraded = false) => Play(Card(path, upgraded), target);

    private CardContext Play(CardData card, Target target = null)
    {
        var ctx = new CardContext { State = _state, Battle = _battle, Card = card, PrimaryTargetOverride = target };
        var cost = _battle.GetCardPlayCost(card);
        Assert.That(_state.Ammo, Is.GreaterThanOrEqualTo(cost.Ammo), $"{card.CardName}: 탄약 부족");
        _state.Energy -= cost.Energy;
        _state.ConsumeAmmo(cost.Ammo, ctx);
        Run(EffectRunner.ExecuteSequence(card.ActiveEffects, ctx));
        return ctx;
    }

    private static void Run(IEnumerator enumerator)
    {
        while (enumerator.MoveNext()) if (enumerator.Current is IEnumerator nested) Run(nested);
    }

    // 플레이어 턴을 넘긴 것처럼: 턴 종료 훅 → 턴 시작 훅 (턴당 1회 표시 · 탄약 사용량 초기화)
    private void NextTurn()
    {
        _state.Player.EndTurnPassives(_state);
        _state.AmmoSpentThisTurn = 0;
        _state.Player.ResetBlock();
        _state.Player.StartTurnPassives(_state);
    }

    public static IEnumerable<TestCaseData> Cards()
    {
        foreach (string path in new[] { RifleSwap, Suppress, FocusFire, Firepower, Shield })
            foreach (bool upgraded in new[] { false, true })
                yield return new TestCaseData(path, upgraded).SetName($"Card_{path.Substring(path.LastIndexOf('/') + 1)}_{(upgraded ? "Upgraded" : "Normal")}");
    }

    // 카드마다: 효과 · 설명이 갖춰져 있고, 등급에 맞는 보상 풀에 한 번만 들어 있고, 무기 조건 없이 낼 수 있다
    [TestCaseSource(nameof(Cards))]
    public void CardIsCompleteAndPlayable(string path, bool upgraded)
    {
        var template = AssetDatabase.LoadAssetAtPath<CardData>(Root + path + ".asset");
        var card = Card(path, upgraded);
        Assert.That(card.ActiveEffects, Is.Not.Empty);
        Assert.That(card.CardName, Does.EndWith(upgraded ? "+" : card.BaseCardName));
        Assert.That(card.GetFullDescription(), Does.Not.Contain("{"), "치환되지 않은 토큰");
        Assert.That(card.CardEffect[0], Is.Not.SameAs(card.UpgradedEffects[0]), "기본 · 강화 효과가 같은 객체");

        var pool = AssetDatabase.LoadAssetAtPath<PlayerRewardPoolSO>(CardAuthoringCatalog.DefaultPoolPath);
        var own = template.Rarity == CardData.CardRarity.Common ? pool.commonCards : template.Rarity == CardData.CardRarity.Rare ? pool.rareCards : pool.uniqueCards;
        Assert.That(own.FindAll(c => c == template).Count, Is.EqualTo(1), $"{template.Rarity} 보상 풀에 한 번만 들어 있어야 함");

        // 총기 조건 금지: 무기를 직접 보는 조건이 없어야 한다
        foreach (var e in card.ActiveEffects)
        {
            Assert.That(e, Is.Not.InstanceOf<ConditionalEffect>().Or.Matches<CardEffect>(x => ((ConditionalEffect)x).condition is not PlayerWeaponCondition));
            if (e is DamageEffect d && d.conditionalBonuses != null)
                foreach (var b in d.conditionalBonuses) Assert.That(b.condition, Is.Not.InstanceOf<PlayerWeaponCondition>());
        }

        _state.ChangePlayerWeapon(Weapon("권총")); // 다른 총으로도 낼 수 있다
        Play(card, new Target());
    }

    [Test]
    public void RifleSwapEquipsRifleWithFullMagazineAndExhausts()
    {
        var rifle = Weapon("돌격소총");
        _state.ChangePlayerWeapon(Weapon("권총"));
        var card = Card(RifleSwap);
        Assert.That(card.IsExhaust, Is.True);
        Assert.That(Card(RifleSwap, upgraded: true).EnergyCost, Is.LessThan(card.EnergyCost));
        Play(card);
        Assert.That(_state.CurrentWeapon, Is.SameAs(rifle));
        Assert.That(_state.Ammo, Is.EqualTo(rifle.MaxAmmo));
        Assert.That(_state.BurstFire, Is.False);
    }

    [Test]
    public void SuppressAddsBonusToEveryLaterHitThisTurn()
    {
        var card = Card(Suppress);
        int damage = Effect<DamageEffect>(card).amount, bonus = Effect<ApplyStatusEffect>(card).amount;
        int single = Effect<DamageEffect>(Card(Shot)).amount;
        var target = new Target(); var other = new Target();

        Play(card, target);
        Assert.That(target.Hits, Is.EqualTo(new[] { damage }), "제압 사격 자신의 타격에는 붙지 않는다");

        target.Hits.Clear();
        Play(Shot, target);
        Assert.That(target.Hits, Is.EqualTo(new[] { single + bonus }));
        Play(Shot, other);
        Assert.That(other.Hits, Is.EqualTo(new[] { single }), "제압이 걸리지 않은 대상");

        // 연사는 타격마다 받는다
        _state.ReloadAmmo(); _state.ToggleFireMode(); target.Hits.Clear();
        var burst = Card(Shot);
        var hit = Effect<DamageEffect>(burst);
        Play(burst, target);
        Assert.That(target.Hits.Count, Is.EqualTo(hit.hitCount));
        Assert.That(target.Hits, Is.All.EqualTo(hit.amount + bonus));

        // 공격자가 없는 피해(지속 피해)에는 붙지 않는다
        var dot = DamageCalculator.ApplyIncoming(new DamageInfo(3), target.Passives, _state);
        Assert.That(dot.Amount, Is.EqualTo(3));

        // 대상의 턴이 끝나면 사라진다
        target.Statuses.NotifyTurnEnd(_state, target);
        Assert.That(target.Statuses.GetMagnitude(Status("Suppressed")), Is.Zero);
    }

    [Test]
    public void SuppressStacksWhenUsedTwice()
    {
        int bonus = Effect<ApplyStatusEffect>(Card(Suppress)).amount;
        var target = new Target();
        Play(Suppress, target); Play(Suppress, target);
        Assert.That(target.Statuses.GetMagnitude(Status("Suppressed")), Is.EqualTo(bonus * 2));
    }

    [Test]
    public void FocusFireScalesWithAmmoLeftAfterTheShot()
    {
        int damage = Effect<DamageEffect>(Card(FocusFire)).amount;
        var target = new Target();
        Play(FocusFire, target); // 탄창 6 → 쏘고 5발 남음
        Assert.That(target.Hits, Is.EqualTo(new[] { damage + _state.MaxAmmo - 1 }));

        _state.Ammo = 1; target.Hits.Clear();
        Play(FocusFire, target); // 마지막 한 발: 남은 탄약 0
        Assert.That(target.Hits, Is.EqualTo(new[] { damage }));

        // 설명문도 같은 값을 보여 준다 (미리보기는 상태를 바꾸지 않는다)
        _state.ReloadAmmo();
        var card = Card(FocusFire);
        Assert.That(card.GetFullDescription(_state), Does.Contain((damage + _state.MaxAmmo - 1).ToString()));
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));
    }

    [Test]
    public void FirepowerGrantsStrengthOncePerTurnAtThreeAmmo()
    {
        var strength = Status("Strength");
        int single = Effect<DamageEffect>(Card(Shot)).amount;
        Play(Firepower);
        var target = new Target();

        Play(Shot, target); Play(Shot, target);
        Assert.That(_state.Player.Statuses.GetMagnitude(strength), Is.Zero, "탄약 2개: 아직");
        target.Hits.Clear();
        Play(Shot, target); // 세 번째 탄약: 힘이 먼저 오르고 이 사격에도 붙는다
        Assert.That(_state.Player.Statuses.GetMagnitude(strength), Is.EqualTo(1));
        Assert.That(target.Hits, Is.EqualTo(new[] { single + 1 }));
        Play(Shot, target); Play(Shot, target); Play(Shot, target);
        Assert.That(_state.Player.Statuses.GetMagnitude(strength), Is.EqualTo(1), "턴마다 한 번");

        // 다음 턴: 연사 한 번(탄약 3)으로 바로 발동, 세 타격 모두 힘 2를 받는다
        NextTurn();
        _state.ReloadAmmo(); _state.ToggleFireMode(); target.Hits.Clear();
        var burst = Card(Shot);
        Play(burst, target);
        Assert.That(_state.Player.Statuses.GetMagnitude(strength), Is.EqualTo(2));
        Assert.That(target.Hits, Is.All.EqualTo(Effect<DamageEffect>(burst).amount + 2));
    }

    [Test]
    public void FirepowerPreviewDoesNotGrantStrength()
    {
        Play(Firepower);
        _state.ToggleFireMode();
        var burst = Card(Shot);
        EffectRunner.Preview(burst.ActiveEffects, new CardContext { State = _state, Battle = _battle, Card = burst, PrimaryTargetOverride = new Target() });
        burst.GetFullDescription(_state);
        Assert.That(_state.Player.Statuses.GetMagnitude(Status("Strength")), Is.Zero);
        Assert.That(_state.AmmoSpentThisTurn, Is.Zero);
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));
    }

    [Test]
    public void ShieldBlocksPerAmmoLeftAtEndOfTurn()
    {
        int perAmmo = Effect<ApplyStatusEffect>(Card(Shield)).amount;
        Play(Shield);
        Play(Shot, new Target()); // 6 → 5
        Assert.That(_state.Player.Block, Is.Zero);
        _state.Player.EndTurnPassives(_state);
        Assert.That(_state.Player.Block, Is.EqualTo(5 * perAmmo));

        // 탄창을 비우면 얻지 못한다
        _state.Player.ResetBlock(); _state.Player.StartTurnPassives(_state);
        _state.Ammo = 0;
        _state.Player.EndTurnPassives(_state);
        Assert.That(_state.Player.Block, Is.Zero);
    }

    // ── 설명과 효과가 어긋나 있던 권총 카드 (같은 전투 준비를 쓰므로 여기에 둔다) ──

    // 퀵 스왑: 권총으로 바꾼 뒤 이번 턴에는 카드로 총기를 바꿀 수 없다
    [Test]
    public void QuickSwapLocksWeaponChangeForTheTurn()
    {
        var pistol = Weapon("권총"); var rifle = Weapon("돌격소총");
        Play("일반/스킬/퀵 스왑");
        Assert.That(_state.CurrentWeapon, Is.SameAs(pistol));
        Assert.That(_state.WeaponChangeLocked, Is.True);

        Play(RifleSwap);
        Assert.That(_state.CurrentWeapon, Is.SameAs(pistol), "변경 금지 중에는 전환 카드로 바뀌지 않는다");
        Assert.That(_state.ChangePlayerWeapon(rifle, forced: true), Is.True, "소진 같은 강제 전환은 통과한다");

        _state.ChangePlayerWeapon(pistol, forced: true);
        _state.WeaponChangeLocked = false; // 다음 플레이어 턴 시작 (BattleManager)
        Play(RifleSwap);
        Assert.That(_state.CurrentWeapon, Is.SameAs(rifle));
    }

    // 확장 탄창: 재장전하고, 다음 재장전까지 최대 탄약 +1
    [Test]
    public void ExtendedMagazineLastsUntilNextReload()
    {
        int max = _state.MaxAmmo;
        _state.Ammo = 1;
        var card = Card("일반/스킬/확장 탄창");
        int bonus = Effect<TemporaryMagazineEffect>(card).amount;
        Play(card);
        Assert.That(_state.MaxAmmo, Is.EqualTo(max + bonus));
        Assert.That(_state.Ammo, Is.EqualTo(max + bonus));

        _state.Ammo = 0;
        _state.ReloadAmmo();
        Assert.That(_state.MaxAmmo, Is.EqualTo(max), "다음 재장전에서 끝난다");
        Assert.That(_state.Ammo, Is.EqualTo(max));

        Play(Card("일반/스킬/확장 탄창"));
        _state.ChangePlayerWeapon(Weapon("권총"));
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo), "총기를 바꾸면 사라진다");
        Assert.That(_state.MaxAmmo, Is.EqualTo(Weapon("권총").MaxAmmo));
    }

    // 약실 확인: 설명의 숫자가 실제 수치(강화 전후)와 같다
    [TestCase(false)]
    [TestCase(true)]
    public void ChamberCheckDescriptionMatchesBonus(bool upgraded)
    {
        var card = Card("일반/스킬/약실 확인", upgraded);
        int potency = Effect<ApplyStatusEffect>(card).potency;
        Assert.That(card.GetDescription(upgraded), Does.Contain($"피해가 {potency} 증가"));
    }

    // 이슈 #81: 조정간 카드가 손패 한도(10장)를 넘기면 안 된다
    [Test]
    public void TurnStartDrawLeavesRoomForFireSelector()
    {
        var filler = AssetDatabase.LoadAssetAtPath<CardData>(Root + Suppress + ".asset");
        _state.Hand.Clear();
        for (int i = 0; i < 20; i++) _state.DrawPile.Add(_state.CreateCard(filler));
        _state.DrawCount = 12;

        // 턴 시작과 같은 순서 (BattleManager.StartPlayerTurn)
        _state.RemoveFireSelectorCards();
        _battle.TakeOutCardtoHand(_state.FireSelectorSlots);
        _state.BeginFireSelectorTurn();

        Assert.That(_state.Hand.Count, Is.EqualTo(BattleState.MaxHandSize));
        Assert.That(_state.Hand.FindAll(BattleState.IsFireSelectorCard).Count, Is.EqualTo(1), "조정간 카드는 꼭 한 장 들어온다");
    }

    [Test]
    public void FireSelectorNeverOverfillsHand()
    {
        var filler = AssetDatabase.LoadAssetAtPath<CardData>(Root + Suppress + ".asset");
        _state.ChangePlayerWeapon(Weapon("권총"));
        _state.Phase = BattlePhase.PlayerTurn;
        _state.BeginFireSelectorTurn();
        _state.Hand.Clear();
        for (int i = 0; i < BattleState.MaxHandSize; i++) _state.Hand.Add(_state.CreateCard(filler));

        _state.ChangePlayerWeapon(Weapon("돌격소총")); // 손패가 가득 찬 채로 조정간 총을 든다
        Assert.That(_state.Hand.Count, Is.EqualTo(BattleState.MaxHandSize));

        _state.Hand.RemoveAt(0);
        _state.BeginFireSelectorTurn(); // 자리가 있으면 다음 턴에 들어온다
        Assert.That(_state.Hand.FindAll(BattleState.IsFireSelectorCard).Count, Is.EqualTo(1));
        Assert.That(_state.Hand.Count, Is.EqualTo(BattleState.MaxHandSize));
    }

    private sealed class Target : ICombatant
    {
        public int HP { get; set; } = 500;
        public int MaxHP => 500; public int Block => 0; public bool IsDead => HP <= 0;
        public List<int> Hits = new();
        public List<IPassiveLogic> Passives { get; } = new();
        public StatusContainer Statuses { get; }
        public Target() => Statuses = new StatusContainer(Passives);
        public void TakeDamage(DamageInfo info) { Hits.Add(info.Amount); HP = Math.Max(0, HP - info.Amount); }
        public void AddBlock(int amount) { } public void Heal(int amount) { }
        public void AddPassive(IPassiveLogic p) => Statuses.Add(p);
        public void ResetBlock() { } public void RemoveExpiredPassives() => Statuses.RemoveExpired();
    }
}

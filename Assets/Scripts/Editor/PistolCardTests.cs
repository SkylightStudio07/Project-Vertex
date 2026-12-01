using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// 탄약 · 재장전 · 권총 전환 카드 검사.
// 처음에는 권총 카드 20종 묶음을 검사했다. #77에서 초탄 · 막탄 카드 8종이 빠지고 나머지는 이름과 수치가 바뀌어,
// 지금 남아 있는 카드 기준으로 다시 썼다.
// 기대값은 카드 에셋의 수치에서 읽는다 — 밸런스 수치를 고쳐도 테스트는 깨지지 않고, 동작(재장전 · 전환 · 상태)이 바뀌면 깨진다.
public class PistolCardTests
{
    private const string Root = "Assets/Data/Cards/Player/";
    private const string Counter = "일반/공격/반격";          // 이번 턴에 방어도를 얻었으면 추가 피해
    private const string ReturnFire = "일반/공격/응사";       // 방어도 + 피해, 탄약 1
    private const string Barrage = "일반/스킬/탄막";          // 이번 턴 쓴 탄약만큼 방어도
    private const string Breather = "일반/스킬/숨 고르기";    // 방어도 + 재장전
    private const string Sidearm = "일반/스킬/사이드암";      // 방어도 + 권총 전환
    private const string ReloadCheck = "일반/스킬/장전 점검"; // 재장전 + 뽑기
    private const string EmptyMag = "일반/스킬/바닥난 탄창";  // 재장전, 탄약 0이었으면 뽑기
    private const string ChamberCheck = "일반/스킬/약실 확인"; // 재장전 + 다음 탄약 카드 피해 증가
    private const string QuickSwap = "일반/스킬/퀵 스왑";     // 권총 전환 + 뽑기
    private const string Disengage = "희귀/스킬/이탈 기동";   // 권총 전환 + 뽑기 + 에너지
    private const string ReloadLeisure = "일반/파워/장전의 여유"; // 재장전할 때마다 방어도
    private const string ExtendedMag = "일반/스킬/확장 탄창";
    private const string QuickDraw = "일반/공격/퀵 드로우";   // 피해 + 권총 전환 + 뽑기
    private const string Shot = "테스트/권총 사격";           // 탄약 1을 쓰는 기본 사격 (방어도 없음)

    private static readonly string[] RewardCards =
    {
        Counter, ReturnFire, Barrage, Breather, Sidearm, ReloadCheck, EmptyMag,
        ChamberCheck, QuickSwap, Disengage, ReloadLeisure, ExtendedMag, QuickDraw,
    };

    private GameObject _gameObject, _battleObject;
    private GameManager _previousGame;
    private BattleManager _previousBattle, _battle;
    private BattleState _state;
    private static void Field(object o, string name, object value) => o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(o, value);
    private static void Singleton(Type type, object value) => type.GetProperty("Instance").SetValue(null, value);
    private static WeaponData Weapon(string name) => AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Data/Weapons/{name}.asset");
    private static CardData Template(string path) => AssetDatabase.LoadAssetAtPath<CardData>(Root + path + ".asset");

    private CardData Card(string path, bool upgraded = false)
    {
        var template = Template(path);
        Assert.That(template, Is.Not.Null, path);
        var card = _state.CreateCard(template);
        card.isUpgraded = upgraded;
        return card;
    }

    // 카드 에셋의 n번째 T 효과 (조건부 효과 안쪽까지 찾는다)
    private static T Effect<T>(CardData card, int nth = 0) where T : CardEffect
    {
        var found = new List<T>();
        void Walk(IEnumerable<CardEffect> effects)
        {
            foreach (var e in effects)
            {
                if (e is T t) found.Add(t);
                if (e is ConditionalEffect c && c.effectsWhenMet != null) Walk(c.effectsWhenMet);
            }
        }
        Walk(card.ActiveEffects);
        Assert.That(found.Count, Is.GreaterThan(nth), $"{card.CardName}: {typeof(T).Name} 효과 없음");
        return found[nth];
    }

    [SetUp]
    public void SetUp()
    {
        _previousGame = GameManager.Instance; _previousBattle = BattleManager.Instance;
        Singleton(typeof(GameManager), null); Singleton(typeof(BattleManager), null);
        _gameObject = new GameObject("Pistol test game");
        var game = _gameObject.AddComponent<GameManager>();
        Singleton(typeof(GameManager), game);
        typeof(GameManager).GetProperty("PlayerHP").SetValue(game, 80);
        _battleObject = new GameObject("Pistol test battle");
        _battle = _battleObject.AddComponent<BattleManager>();
        Singleton(typeof(BattleManager), _battle);
        WeaponCharges.Reset();
        _state = new BattleState { Player = new PlayerCombatant(), Energy = 99 };
        _state.ChangePlayerWeapon(Weapon("권총"));
        Field(_battle, "_state", _state); Field(_battle, "_rnd", new System.Random(1));
        for (int i = 0; i < 8; i++) _state.DrawPile.Add(Card(ReturnFire)); // 뽑기 효과가 뽑을 카드
    }

    [TearDown]
    public void TearDown()
    {
        _state?.ReleaseRuntimeCards();
        if (_battleObject != null) Object.DestroyImmediate(_battleObject);
        if (_gameObject != null) Object.DestroyImmediate(_gameObject);
        Singleton(typeof(GameManager), _previousGame); Singleton(typeof(BattleManager), _previousBattle);
    }

    private CardContext Play(string path, Target target = null, bool upgraded = false)
    {
        var card = Card(path, upgraded);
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

    public static IEnumerable<TestCaseData> Cards()
    {
        foreach (string path in RewardCards)
            foreach (bool upgraded in new[] { false, true })
                yield return new TestCaseData(path, upgraded).SetName($"Card_{path.Substring(path.LastIndexOf('/') + 1)}_{(upgraded ? "Upgraded" : "Normal")}");
    }

    // 카드마다: 그림 · 효과 · 설명이 갖춰져 있고, 등급에 맞는 보상 풀에 한 번만 들어 있고, 실제로 낼 수 있다
    [TestCaseSource(nameof(Cards))]
    public void CardIsCompleteAndPlayable(string path, bool upgraded)
    {
        var template = Template(path);
        var card = Card(path, upgraded);
        Assert.That(card.CardImage, Is.Not.Null, "카드 그림 없음");
        Assert.That(card.IsWeaponShootingCard, Is.False);
        Assert.That(card.ActiveEffects, Is.Not.Empty);
        Assert.That(card.CardName, Is.Not.Empty);
        Assert.That(card.GetFullDescription(), Does.Not.Contain("{"), "치환되지 않은 토큰");

        var pool = AssetDatabase.LoadAssetAtPath<PlayerRewardPoolSO>(CardAuthoringCatalog.DefaultPoolPath);
        int common = pool.commonCards.Count(c => c == template), rare = pool.rareCards.Count(c => c == template), unique = pool.uniqueCards.Count(c => c == template);
        Assert.That(common + rare + unique, Is.EqualTo(1), "보상 풀에 한 번만 들어 있어야 함");
        int own = template.Rarity == CardData.CardRarity.Common ? common : template.Rarity == CardData.CardRarity.Rare ? rare : unique;
        Assert.That(own, Is.EqualTo(1), $"등급({template.Rarity})과 다른 보상 풀에 들어 있음");

        _state.ChangePlayerWeapon(Weapon("스나이퍼")); // 전환 카드가 실제로 전환하도록 다른 총을 든다
        Play(path, new Target(), upgraded);
    }

    [Test]
    public void CounterGainsBonusOnlyAfterBlockThisTurn()
    {
        var damage = Effect<DamageEffect>(Card(Counter));
        int bonus = damage.conditionalBonuses[0].amount;
        var target = new Target();
        Play(Counter, target);
        Assert.That(target.Hits, Is.EqualTo(new[] { damage.amount }));

        Play(ReturnFire, new Target()); // 방어도를 얻는다
        Assert.That(_state.Player.GainedBlockThisTurn, Is.True);
        _state.ReloadAmmo(); target.Hits.Clear();
        Play(Counter, target);
        Assert.That(target.Hits, Is.EqualTo(new[] { damage.amount + bonus }));

        _state.Player.ResetBlockGainHistory();
        Assert.That(new PlayerGainedBlockCondition().IsMet(new CardContext { State = _state }), Is.False);
    }

    [Test]
    public void ReturnFireBlocksThenHits()
    {
        var card = Card(ReturnFire);
        var target = new Target();
        Play(ReturnFire, target);
        Assert.That(_state.Player.Block, Is.EqualTo(Effect<BlockEffect>(card).amount));
        Assert.That(target.Hits, Is.EqualTo(new[] { Effect<DamageEffect>(card).amount }));
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo - 1));
    }

    [Test]
    public void BarrageBlocksPerAmmoSpentAndExpiresAtEndOfTurn()
    {
        int perAmmo = Effect<ApplyStatusEffect>(Card(Barrage)).amount;
        Play(Barrage);
        Play(Shot, new Target());
        Assert.That(_state.Player.Block, Is.EqualTo(perAmmo));
        Play(Shot, new Target());
        Assert.That(_state.Player.Block, Is.EqualTo(perAmmo * 2));

        _state.Player.EndTurnPassives(_state); _state.ReloadAmmo();
        Play(Shot, new Target());
        Assert.That(_state.Player.Block, Is.EqualTo(perAmmo * 2), "턴이 끝나면 탄막은 사라진다");
    }

    [Test]
    public void ReloadCardsRefillAndDraw()
    {
        _state.Ammo = 0;
        Play(Breather);
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));
        Assert.That(_state.Player.Block, Is.EqualTo(Effect<BlockEffect>(Card(Breather)).amount));

        _state.Ammo = 1;
        Play(ReloadCheck);
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));
        Assert.That(_state.Hand.Count, Is.EqualTo(Effect<DrawEffect>(Card(ReloadCheck)).count));
    }

    [Test]
    public void EmptyMagDrawsOnlyWhenAmmoWasZero()
    {
        int draw = Effect<DrawEffect>(Card(EmptyMag)).count;
        _state.Ammo = 0;
        Play(EmptyMag);
        Assert.That(_state.Hand.Count, Is.EqualTo(draw));
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));

        Play(EmptyMag); // 탄약이 남아 있었다: 재장전만
        Assert.That(_state.Hand.Count, Is.EqualTo(draw));
    }

    [Test]
    public void ChamberCheckBoostsOnlyTheNextAmmoCard()
    {
        int bonus = Effect<ApplyStatusEffect>(Card(ChamberCheck)).potency;
        int shot = Effect<DamageEffect>(Card(Shot)).amount;
        _state.Ammo = 0;
        Play(ChamberCheck);
        Assert.That(_state.Ammo, Is.EqualTo(_state.MaxAmmo));

        var target = new Target();
        Play(Shot, target);
        Assert.That(target.Hits, Is.EqualTo(new[] { shot + bonus }));
        target.Hits.Clear();
        Play(Shot, target);
        Assert.That(target.Hits, Is.EqualTo(new[] { shot }));
    }

    [Test]
    public void ReloadLeisureBlocksOnEveryReloadAndPreviewIsReadOnly()
    {
        int perReload = Effect<ApplyStatusEffect>(Card(ReloadLeisure)).amount;
        Play(ReloadLeisure);
        Assert.That(_state.ChangePlayerWeapon(Weapon("권총")), Is.False); // 같은 무기: 재장전 없음
        Assert.That(_state.Player.Block, Is.Zero);

        _state.ReloadAmmo();
        Assert.That(_state.Player.Block, Is.EqualTo(perReload));

        // 재장전 카드를 미리 봐도 실제 방어도 · 탄약은 그대로다
        _state.Ammo = 1;
        var card = Card(ReloadCheck);
        EffectRunner.Preview(card.ActiveEffects, new CardContext { State = _state, Card = card });
        Assert.That(_state.Player.Block, Is.EqualTo(perReload));
        Assert.That(_state.Ammo, Is.EqualTo(1));

        _state.ChangePlayerWeapon(Weapon("스나이퍼")); // 전환도 재장전이다
        Assert.That(_state.Player.Block, Is.EqualTo(perReload * 2));
    }

    [Test]
    public void SwapCardsReturnToPistolWithFullMagazine()
    {
        var pistol = Weapon("권총"); var sniper = Weapon("스나이퍼");

        _state.ChangePlayerWeapon(sniper);
        Play(Sidearm);
        Assert.That(_state.CurrentWeapon, Is.SameAs(pistol));
        Assert.That(_state.Ammo, Is.EqualTo(pistol.MaxAmmo));
        Assert.That(_state.Player.Block, Is.EqualTo(Effect<BlockEffect>(Card(Sidearm)).amount));

        _state.ChangePlayerWeapon(sniper); int hand = _state.Hand.Count;
        Play(QuickSwap);
        Assert.That(_state.CurrentWeapon, Is.SameAs(pistol));
        Assert.That(_state.Hand.Count, Is.EqualTo(hand + Effect<DrawEffect>(Card(QuickSwap)).count));

        _state.ChangePlayerWeapon(sniper); hand = _state.Hand.Count; int energy = _state.Energy;
        Play(Disengage);
        Assert.That(_state.CurrentWeapon, Is.SameAs(pistol));
        Assert.That(_state.Hand.Count, Is.EqualTo(hand + Effect<DrawEffect>(Card(Disengage)).count));
        Assert.That(_state.Energy, Is.EqualTo(energy - Card(Disengage).EnergyCost + Effect<GainEnergyEffect>(Card(Disengage)).amount));

        _state.ChangePlayerWeapon(sniper); hand = _state.Hand.Count;
        var target = new Target();
        Play(QuickDraw, target);
        Assert.That(_state.CurrentWeapon, Is.SameAs(pistol));
        Assert.That(target.Hits, Is.EqualTo(new[] { Effect<DamageEffect>(Card(QuickDraw)).amount }));
        Assert.That(_state.Hand.Count, Is.EqualTo(hand + Effect<DrawEffect>(Card(QuickDraw)).count));

        var fresh = new BattleState { Player = new PlayerCombatant() };
        fresh.ChangePlayerWeapon(pistol);
        Assert.That(fresh.Ammo, Is.EqualTo(pistol.MaxAmmo));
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

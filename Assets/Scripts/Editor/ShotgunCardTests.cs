// ============================================================
// filename   : ShotgunCardTests.cs
// 작성자    : Bai Kyungmin
// 작성일    : 2026-11-30
// description   : 샷건 카드 데이터와 공통 카드 평가·상태 소모·손패 복구를 검증하는 EditMode 테스트.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 샷건 카드 5장과 카드 변경 규칙의 동작을 검증하는 테스트 추가.
// 기본/강화 수치·기본 이미지·효과 참조, 상태에 따른 설명·대상·피해 변경 및 사용 후 남은 카드 복구를 검증.
// 사용 실패 시 상태 유지, 방어도 제거 순서, 다단·연속 사용, 취약·약화 표시와 실제 피해 일치를 검증.
// 실제 CardView 갱신과 테스트 전용 새 상태의 확장을 확인하여 UI 연결 및 상태 종류별 분기 없는 공통 경로를 검증.
// ============================================================

using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public class ShotgunCardTests
{
    private readonly List<Object> _objects = new();
    private BattleState _state;
    private BattleManager _battle, _previousBattle;
    private GameManager _previousGame;
    private StatusDefinition Focus => AssetDatabase.LoadAssetAtPath<StatusDefinition>("Assets/Data/Status/NextAreaAttackFocus.asset");

    [SetUp]
    public void SetUp()
    {
        _previousGame = GameManager.Instance;
        _previousBattle = BattleManager.Instance;
        Singleton(typeof(GameManager), null);
        Singleton(typeof(BattleManager), null);
        var game = NewObject("Shotgun test game").AddComponent<GameManager>();
        Singleton(typeof(GameManager), game);
        typeof(GameManager).GetProperty("PlayerHP").SetValue(game, 80);
        _battle = NewObject("Shotgun test battle").AddComponent<BattleManager>();
        Singleton(typeof(BattleManager), _battle);
        _state = new BattleState { Player = new PlayerCombatant(), Energy = 10, Ammo = 10 };
        Field(_battle, "_state", _state);
        Field(_battle, "_rnd", new System.Random(1));
        Field(_battle, "_cardQueueRunning", true); // 사용 확정과 효과 실행을 분리해서 검사한다.
        Enemy();
        Enemy();
    }

    [TearDown]
    public void TearDown()
    {
        _state.ReleaseRuntimeCards();
        foreach (var obj in _objects) if (obj != null) Object.DestroyImmediate(obj);
        _objects.Clear();
        Singleton(typeof(GameManager), _previousGame);
        Singleton(typeof(BattleManager), _previousBattle);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FiveAssetsMatchApprovedValuesAndHaveIndependentUpgradeEffects(bool upgraded)
    {
        var pointBlank = LoadCard("희귀", "영거리 사격", upgraded);
        Assert.That(pointBlank.EnergyCost, Is.EqualTo(upgraded ? 0 : 1));
        Assert.That(pointBlank.IsExhaust, Is.True);
        Assert.That(((ApplyStatusEffect)pointBlank.ActiveEffects[0]).status, Is.SameAs(Focus));
        Assert.That(((NextAreaAttackFocusStatusBehavior)Focus.Behaviors[0]).multiplier, Is.EqualTo(2));
        var door = LoadCard("일반", "도어 브리칭", upgraded);
        Assert.That(door.EnergyCost, Is.Zero);
        Assert.That(door.AmmoCost, Is.EqualTo(upgraded ? 0 : 1));
        Assert.That(door.IsExhaust, Is.True);
        Assert.That(door.ActiveEffects[0], Is.TypeOf<ClearBlockEffect>());
        Assert.That(((DamageEffect)door.ActiveEffects[1]).amount, Is.EqualTo(upgraded ? 10 : 5));
        var net = LoadCard("희귀", "대 드론용 그물 산탄", upgraded);
        Assert.That(net.Type, Is.EqualTo(CardData.CardType.Skill));
        Assert.That(net.EnergyCost, Is.Zero);
        Assert.That(net.AmmoCost, Is.EqualTo(1));
        Assert.That(net.IsExhaust, Is.True);
        Assert.That(((ApplyStatusEffect)net.ActiveEffects[0]).amount, Is.EqualTo(upgraded ? 3 : 2));
        Assert.That(((ApplyStatusEffect)net.ActiveEffects[1]).amount, Is.EqualTo(upgraded ? 3 : 2));
        var pump = LoadCard("일반", "펌프 액션", upgraded);
        Assert.That(pump.EnergyCost, Is.EqualTo(1));
        Assert.That(pump.IsExhaust, Is.False);
        Assert.That(((GainEnergyEffect)pump.ActiveEffects[0]).amount, Is.EqualTo(upgraded ? 3 : 2));
        var dragon = LoadCard("일반", "드래곤 피스톨", upgraded);
        Assert.That(dragon.EnergyCost, Is.EqualTo(1));
        Assert.That(dragon.IsExhaust, Is.False);
        Assert.That(((ApplyStatusEffect)dragon.ActiveEffects[0]).status.name, Is.EqualTo("Burn"));
        Assert.That(((ApplyStatusEffect)dragon.ActiveEffects[0]).amount, Is.EqualTo(upgraded ? 3 : 2));
        var shotgun = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/산탄총.asset");
        Assert.That(shotgun.WeaponName, Is.EqualTo("산탄총"));
        Assert.That(((ChangeWeaponEffect)pump.ActiveEffects[1]).weapon, Is.SameAs(shotgun));
        Assert.That(((ChangeWeaponEffect)dragon.ActiveEffects[1]).weapon, Is.SameAs(shotgun));
        foreach (var card in new[] { pointBlank, door, net, pump, dragon })
        {
            Assert.That(card.CardImage, Is.Not.Null);
            Assert.That(card.CardBackground, Is.Not.Null);
            Assert.That(card.GetFullDescription(), Does.Not.Contain("{"));
            Assert.That(card.CardEffect[0], Is.Not.SameAs(card.UpgradedEffects[0]));
        }
    }

    [Test]
    public void GainingFocusConvertsOnlyAreaAttacksWithoutChangingOriginalAmounts()
    {
        var area = HandCard();
        var single = HandCard(mode: EffectTargetMode.PrimaryTarget);
        var random = HandCard(mode: EffectTargetMode.RandomOpponent);
        var skill = HandCard(type: CardData.CardType.Skill);
        var locked = HandCard();
        Field(locked, "useMode", CardData.CardUseMode.Unplayable);
        GainFocus();
        GainFocus();
        Assert.That(CardEvaluation.GetUseMode(area, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        Assert.That(Text(area), Is.EqualTo("선택한 대상에게 피해 10"));
        Assert.That(((DamageEffect)area.ActiveEffects[0]).amount, Is.EqualTo(5));
        foreach (var card in new[] { single, random, skill, locked }) Assert.That(CardEvaluation.GetUseMode(card, _state), Is.EqualTo(card.UseMode));
        Assert.That(locked.UseMode, Is.EqualTo(CardData.CardUseMode.Unplayable));
        Assert.That(_state.Player.Statuses.GetMagnitude(Focus), Is.EqualTo(1));
        Assert.That(Text(area), Is.EqualTo("선택한 대상에게 피해 10"));
    }

    [Test]
    public void DrawingOrGeneratingWhileFocusedConvertsCardsAndRemovingStatusRestoresThem()
    {
        var existing = HandCard();
        GainFocus();
        var template = Card();
        _state.DrawPile.Add(template);
        _battle.DrawCards(1);
        Assert.That(CardEvaluation.GetUseMode(template, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        _battle.AddCardToHand(template);
        var generated = _state.Hand[_state.Hand.Count - 1];
        Assert.That(CardEvaluation.GetUseMode(generated, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        _state.Player.Statuses.Modify(Focus, StatusStackOperation.RemoveAll, 0);
        foreach (var card in new[] { existing, template, generated })
        {
            Assert.That(CardEvaluation.GetUseMode(card, _state), Is.EqualTo(CardData.CardUseMode.DropToPlayArea));
            Assert.That(Text(card), Is.EqualTo("모든 적에게 피해 5"));
        }
    }

    [Test]
    public void PreviewShowsFocusedDamageAfterClearingBlockWithoutConsumingOrMutatingState()
    {
        var door = LoadCard("일반", "도어 브리칭");
        _state.Hand.Add(door);
        GainFocus();
        var chosen = _state.Enemies[0];
        chosen.AddBlock(20);
        var context = Context(door, chosen);
        var preview = EffectRunner.Preview(door.ActiveEffects, context);
        Assert.That(preview.GetHpLoss(chosen, chosen.Block), Is.EqualTo(10));
        Assert.That(preview.DamageByTarget.Count, Is.EqualTo(1));
        Assert.That(chosen.Block, Is.EqualTo(20));
        Assert.That(chosen.HP, Is.EqualTo(100));
        Assert.That(context.AmmoSpent, Is.Zero);
        Assert.That(_state.Player.Statuses.Has(Focus), Is.True);
        Assert.That(Text(door), Is.EqualTo("선택한 대상의 방어도를 제거하고, 10의 피해를 줍니다. 소멸."));
    }

    [Test]
    public void UsingConvertedCardConsumesFocusAndRestoresOtherCardsBeforeAllHitsResolve()
    {
        var attack = HandCard(hits: 2);
        var other = HandCard();
        GainFocus();
        var context = Context(attack, _state.Enemies[0]);
        context.Modifiers.Commit(context);
        Assert.That(_state.Player.Statuses.Has(Focus), Is.False);
        Assert.That(CardEvaluation.GetUseMode(other, _state), Is.EqualTo(CardData.CardUseMode.DropToPlayArea));
        Assert.That(Text(other), Is.EqualTo("모든 적에게 피해 5"));
        EffectRunner.ExecuteImmediate(attack.ActiveEffects, context);
        Assert.That(_state.Enemies[0].HP, Is.EqualTo(80));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(100));
        var second = Context(other, _state.Enemies[0]);
        second.Modifiers.Commit(second);
        EffectRunner.ExecuteImmediate(other.ActiveEffects, second);
        Assert.That(_state.Enemies[0].HP, Is.EqualTo(75));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(95));
    }

    [Test]
    public void ManagerRejectsMissingTargetAndUnaffordablePlayWithoutConsumingFocus()
    {
        var door = LoadCard("일반", "도어 브리칭");
        _state.Hand.Add(door);
        GainFocus();
        Assert.That(_battle.TryPlayCard(door, null), Is.False);
        _state.Ammo = 0;
        Assert.That(_battle.TryPlayCard(door, _state.Enemies[0]), Is.False);
        Assert.That(_state.Player.Statuses.Has(Focus), Is.True);
        _state.Ammo = 1;
        Assert.That(_battle.TryPlayCard(door, _state.Enemies[0]), Is.True);
        Assert.That(_state.Player.Statuses.Has(Focus), Is.False);
        Assert.That(_state.Ammo, Is.Zero);
        var queue = (IEnumerable)typeof(BattleManager).GetField("_cardQueue", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_battle);
        foreach (var pending in queue)
        {
            var context = (CardContext)pending.GetType().GetField("Context").GetValue(pending);
            EffectRunner.ExecuteImmediate(door.ActiveEffects, context);
        }
        Assert.That(_state.Enemies[0].HP, Is.EqualTo(90));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(100));
    }

    [Test]
    public void AreaSkillDoesNotConsumeFocusAndDoorNormallyClearsEveryEnemyBlock()
    {
        var skill = HandCard(type: CardData.CardType.Skill);
        GainFocus();
        var skillContext = Context(skill, null);
        skillContext.Modifiers.Commit(skillContext);
        Assert.That(_state.Player.Statuses.Has(Focus), Is.True);
        _state.Player.Statuses.Modify(Focus, StatusStackOperation.RemoveAll, 0);
        var door = LoadCard("일반", "도어 브리칭");
        foreach (var enemy in _state.Enemies) enemy.AddBlock(20);
        var context = Context(door, null);
        var preview = EffectRunner.Preview(door.ActiveEffects, context);
        foreach (var enemy in _state.Enemies) Assert.That(preview.GetHpLoss(enemy, 20), Is.EqualTo(5));
        EffectRunner.ExecuteImmediate(door.ActiveEffects, context);
        foreach (var enemy in _state.Enemies)
        {
            Assert.That(enemy.Block, Is.Zero);
            Assert.That(enemy.HP, Is.EqualTo(95));
        }
    }

    [Test]
    public void FocusedDoorClearsOnlyChosenEnemyBlockAndLeavesOtherEnemiesUntouched()
    {
        var door = LoadCard("일반", "도어 브리칭");
        _state.Hand.Add(door);
        foreach (var enemy in _state.Enemies) enemy.AddBlock(20);
        GainFocus();
        var context = Context(door, _state.Enemies[0]);
        context.Modifiers.Commit(context);
        EffectRunner.ExecuteImmediate(door.ActiveEffects, context);
        Assert.That(_state.Enemies[0].Block, Is.Zero);
        Assert.That(_state.Enemies[0].HP, Is.EqualTo(90));
        Assert.That(_state.Enemies[1].Block, Is.EqualTo(20));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(100));
    }

    [Test]
    public void RapidlyPlayingTwoAreaCardsReservesFocusOnlyForFirstCard()
    {
        var first = HandCard();
        var second = HandCard();
        GainFocus();
        Assert.That(_battle.TryPlayCard(first, _state.Enemies[0]), Is.True);
        Assert.That(_battle.TryPlayCard(second, null), Is.True);
        var queue = (IEnumerable)typeof(BattleManager).GetField("_cardQueue", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_battle);
        foreach (var pending in queue)
        {
            var context = (CardContext)pending.GetType().GetField("Context").GetValue(pending);
            EffectRunner.ExecuteImmediate(context.Card.ActiveEffects, context);
        }
        Assert.That(_state.Enemies[0].HP, Is.EqualTo(85));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(95));
    }

    [Test]
    public void NestedAreaAttackAndAmmoCoefficientUseSameFocusRules()
    {
        var card = HandCard();
        var area = card.CardEffect[0];
        card.CardEffect.Clear();
        card.CardEffect.Add(new RepeatEffect { count = 2, effects = new List<CardEffect> { area } });
        GainFocus();
        Assert.That(CardEvaluation.GetUseMode(card, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        var context = Context(card, _state.Enemies[0]);
        context.Modifiers.Commit(context);
        EffectRunner.ExecuteImmediate(card.ActiveEffects, context);
        Assert.That(_state.Enemies[0].HP, Is.EqualTo(80));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(100));
        card.CardEffect.Clear();
        card.CardEffect.Add(new AmmoConsumeAllDamageEffect {
            damagePerAmmo = 3, targets = new EffectTargetSelector(EffectTargetMode.AllOpponents) });
        card.cardDescription = "{0.targets}에게 탄약당 피해 {0.damagePerAmmo}";
        GainFocus();
        Assert.That(Text(card), Is.EqualTo("선택한 대상에게 탄약당 피해 6"));
        Assert.That(_state.Ammo, Is.EqualTo(10));
    }

    [Test]
    public void ExistingGrenadeDescriptionAndOriginalAssetFollowFocusWithoutAssetChanges()
    {
        var template = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Data/Cards/Player/일반/공격/수류탄.asset");
        var card = _state.CreateCard(template);
        _state.Hand.Add(card);
        var originalText = template.GetFullDescription();
        var originalMode = template.UseMode;
        GainFocus();
        Assert.That(Text(card), Does.Contain("선택한 대상"));
        Assert.That(CardEvaluation.GetUseMode(card, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        Assert.That(template.UseMode, Is.EqualTo(originalMode));
        Assert.That(template.GetFullDescription(), Is.EqualTo(originalText));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AreaDebuffCardsApplyBothStatesToEveryEnemy(bool upgraded)
    {
        var net = LoadCard("희귀", "대 드론용 그물 산탄", upgraded);
        var dragon = LoadCard("일반", "드래곤 피스톨", upgraded);
        EffectRunner.ExecuteImmediate(net.ActiveEffects, Context(net, null));
        EffectRunner.ExecuteImmediate(dragon.ActiveEffects, Context(dragon, null));
        foreach (var enemy in _state.Enemies)
            foreach (var name in new[] { "Vulnerable", "Weak", "Burn" })
                Assert.That(enemy.Statuses.GetMagnitude(AssetDatabase.LoadAssetAtPath<StatusDefinition>($"Assets/Data/Status/{name}.asset")),
                    Is.EqualTo(upgraded ? 3 : 2));
    }

    [Test]
    public void CardViewRefreshesUnusedCardsWhenCommittedStatusDisappears()
    {
        var played = HandCard();
        var unused = HandCard();
        var view = NewObject("Card evaluation view").AddComponent<CardView>();
        var label = NewObject("Card evaluation label").AddComponent<TMPro.TextMeshProUGUI>();
        Field(view, "descriptionText", label);
        typeof(CardView).GetProperty("Data").SetValue(view, unused);
        Field(_battle, "_isInBattle", true);
        _state.Player.Statuses.OnChanged += () => view.RefreshDescription();

        view.RefreshDescription();
        Assert.That(Plain(label.text), Is.EqualTo("모든 적에게 피해 5"));
        GainFocus();
        Assert.That(Plain(label.text), Is.EqualTo("선택한 대상에게 피해 10"));
        Assert.That(CardEvaluation.GetUseMode(unused, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        Assert.That(_battle.TryPlayCard(played, _state.Enemies[0]), Is.True);
        Assert.That(Plain(label.text), Is.EqualTo("모든 적에게 피해 5"));
        Assert.That(CardEvaluation.GetUseMode(unused, _state), Is.EqualTo(CardData.CardUseMode.DropToPlayArea));
    }

    [Test]
    public void WeakVulnerableDescriptionPreviewAndActualFocusedDamageAgree()
    {
        var card = HandCard();
        var chosen = _state.Enemies[0];
        var weak = AssetDatabase.LoadAssetAtPath<StatusDefinition>("Assets/Data/Status/Weak.asset");
        var vulnerable = AssetDatabase.LoadAssetAtPath<StatusDefinition>("Assets/Data/Status/Vulnerable.asset");
        _state.Player.AddPassive(weak.CreateInstance(1));
        chosen.AddPassive(vulnerable.CreateInstance(1));
        GainFocus();

        Assert.That(Text(card), Is.EqualTo("선택한 대상에게 피해 8"));
        Assert.That(Plain(CardEvaluation.GetDescription(card, _state, chosen)),
            Is.EqualTo("선택한 대상에게 피해 12"));
        var context = Context(card, chosen);
        var preview = EffectRunner.Preview(card.ActiveEffects, context);
        Assert.That(preview.GetHpLoss(chosen, 0), Is.EqualTo(12));
        Assert.That(_state.Player.Statuses.Has(Focus), Is.True);
        context.Modifiers.Commit(context);
        EffectRunner.ExecuteImmediate(card.ActiveEffects, context);
        Assert.That(chosen.HP, Is.EqualTo(88));
        Assert.That(_state.Enemies[1].HP, Is.EqualTo(100));
    }

    [Test]
    public void UpgradeComparisonEvaluatesEachStatesOwnTargetsAndDamage()
    {
        var card = HandCard();
        Field(card, "upgradedState", new CardUpgradeState {
            cardName = "Test+", effects = new List<CardEffect> {
                new DamageEffect { amount = 9, targets = EffectTargetSelector.PrimaryTarget } } });
        card.isUpgraded = true;
        GainFocus();
        Assert.That(Plain(card.GetDescription(false, _state)), Is.EqualTo("선택한 대상에게 피해 10"));
        Assert.That(Plain(card.GetDescription(true, _state)), Is.EqualTo("선택한 대상에게 피해 9"));
        Assert.That(_state.Player.Statuses.Has(Focus), Is.True);
    }

    [Test]
    public void NewStatusChangesDescriptionUseModeTargetsAndDamageThroughSameExtension()
    {
        var definition = ScriptableObject.CreateInstance<StatusDefinition>();
        _objects.Add(definition);
        var behavior = new TestAreaAttackBehavior();
        Field(definition, "behaviors", new List<StatusBehavior> { behavior });
        var card = HandCard(mode: EffectTargetMode.PrimaryTarget);
        Field(card, "useMode", CardData.CardUseMode.SelectEnemy);
        _state.Player.AddPassive(definition.CreateInstance(1));

        Assert.That(CardEvaluation.GetUseMode(card, _state), Is.EqualTo(CardData.CardUseMode.DropToPlayArea));
        Assert.That(Text(card), Is.EqualTo("모든 적에게 피해 15"));
        var context = Context(card, null);
        var preview = EffectRunner.Preview(card.ActiveEffects, context);
        Assert.That(preview.DamageByTarget.Count, Is.EqualTo(2));
        Assert.That(behavior.CommitCount, Is.Zero);
        context.Modifiers.Commit(context);
        context.Modifiers.Commit(context);
        Assert.That(behavior.CommitCount, Is.EqualTo(1));
        Assert.That(_state.Player.Statuses.Has(definition), Is.False);
        EffectRunner.ExecuteImmediate(card.ActiveEffects, context);
        foreach (var enemy in _state.Enemies) Assert.That(enemy.HP, Is.EqualTo(85));
        Assert.That(CardEvaluation.GetUseMode(card, _state), Is.EqualTo(CardData.CardUseMode.SelectEnemy));
        Assert.That(Text(card), Is.EqualTo("선택한 대상에게 피해 5"));
    }

    // 테스트 전용 새 상태. 공통 코드에 타입 분기나 등록을 추가하지 않아도 동작해야 한다.
    private sealed class TestAreaAttackBehavior : StatusBehavior
    {
        public int CommitCount;
        public override CardModifier CreateCardModifier(StatusInstance status, CardContext context)
            => context.Card.Type == CardData.CardType.Attack ? new TestAreaAttackModifier() : null;
        public override void OnCardModifierCommitted(StatusInstance status, CardContext context)
        {
            CommitCount++;
            status.RemoveAll();
        }
    }

    private sealed class TestAreaAttackModifier : CardModifier
    {
        public override CardData.CardUseMode ModifyUseMode(CardData.CardUseMode current)
            => CardData.CardUseMode.DropToPlayArea;
        public override EffectTargetMode ModifyTargetMode(EffectTargetMode current)
            => current == EffectTargetMode.PrimaryTarget ? EffectTargetMode.AllOpponents : current;
        public override float DamageMultiplier => 3f;
    }

    private void GainFocus()
        => new ApplyStatusEffect { status = Focus, amount = 1, targets = EffectTargetSelector.Source }.Execute(new CardContext { State = _state });
    private CardContext Context(CardData card, EnemyInstance target)
        => new() { State = _state, Card = card, Target = target, AllEnemies = _state.Enemies };
    private static string Plain(string text) => Regex.Replace(text, "<[^>]+>", "");
    private string Text(CardData card) => Plain(CardEvaluation.GetDescription(card, _state));
    private CardData HandCard(CardData.CardType type = CardData.CardType.Attack,
        EffectTargetMode mode = EffectTargetMode.AllOpponents, int hits = 1)
    {
        var card = Card(type, mode, hits);
        _state.Hand.Add(card);
        return card;
    }
    private CardData Card(CardData.CardType type = CardData.CardType.Attack,
        EffectTargetMode mode = EffectTargetMode.AllOpponents, int hits = 1)
    {
        var card = ScriptableObject.CreateInstance<CardData>();
        _objects.Add(card);
        Field(card, "cardType", type);
        Field(card, "normalState", new CardUpgradeState { cardName = "Test", effects = new List<CardEffect> {
            new DamageEffect { amount = 5, hitCount = hits, targets = new EffectTargetSelector(mode) } } });
        card.cardDescription = "{0.targets}에게 피해 {0.amount}";
        return card;
    }
    private CardData LoadCard(string folder, string name, bool upgraded = false)
    {
        var template = AssetDatabase.LoadAssetAtPath<CardData>($"Assets/Data/Cards/Player/{folder}/{name}.asset");
        Assert.That(template, Is.Not.Null, name);
        var card = _state.CreateCard(template);
        card.isUpgraded = upgraded;
        return card;
    }
    private GameObject NewObject(string name)
    {
        var obj = new GameObject(name);
        _objects.Add(obj);
        return obj;
    }
    private void Enemy()
    {
        var data = ScriptableObject.CreateInstance<EnemyData>();
        data.health = 100;
        _objects.Add(data);
        _state.Enemies.Add(new EnemyInstance(data));
    }
    private static void Field(object owner, string name, object value)
        => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);
    private static void Singleton(System.Type type, object value) => type.GetProperty("Instance").SetValue(null, value);
}

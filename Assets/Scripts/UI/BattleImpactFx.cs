using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 전투 타격감. 피해가 들어가는 순간을 묵직하게 만든다. 입력은 막지 않는다(전부 raycastTarget off).
//   - 피해 숫자: 맞은 적 위로 숫자가 튀어 오른다. 큰 피해일수록 크게. 플레이어가 맞으면 HP 바 위에(붉게), 방어도로 막은 양은 작게 "막음 N"
//   - 히트스톱: 맞는 순간 시간을 아주 잠깐 거의 멈춘다. 피해에 비례(최대 hitStopMax). 처치 시 조금 더 길게
//   - 화면 흔들림: 전장(배경·적·캐릭터)만 흔든다. HUD는 흔들지 않는다. 피해 shakeThreshold 이상·처치·플레이어 피격 때
//   - 플레이어 피격: 화면 가장자리 붉은 비네트
//   - 효과음: 클립을 넣으면 재생 (피격 / 큰 피격 / 처치 / 플레이어 피격 / 막음)
//   - 강한 공격 (기준 HeavyAttack): 플레이어의 큰 한 방(20+)·적의 강한 공격(15+)은 전장 줌 + 긴 히트스톱.
//     적의 치명 공격(30+)은 치기 전 예비 동작(적 떨림 + 화면 가장자리 어둡게) → 맞는 순간 더 큰 줌·히트스톱·흔들림
// 마지막 적을 쓰러뜨리는 타격은 히트스톱 대신 작전 종료 슬로모션(BattleOperationFx)에 맡긴다.
// 세기는 전부 인스펙터에서 조절. UI 요소는 Awake에서 코드로 만든다.
public partial class BattleImpactFx : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private int sortingOrder = 95; // 손패(5)·카드 컷인(90) 위, 배너(210) 아래

    [Header("피해 숫자")]
    [SerializeField] private float numberSize = 46f;
    [SerializeField] private float bigNumberSize = 64f;
    [SerializeField, Min(1)] private int bigDamage = 15;           // 이 이상이면 큰 숫자
    [SerializeField] private Color numberColor = new(0.086f, 0.094f, 0.106f, 1f);   // 먹색 (밝은 전장 위)
    [SerializeField] private Color bigNumberColor = new(0.051f, 0.722f, 0.949f, 1f);
    [SerializeField] private Color playerNumberColor = new(0.93f, 0.33f, 0.31f, 1f);
    [SerializeField] private Color blockNumberColor = new(0.36f, 0.38f, 0.41f, 1f);
    [SerializeField] private string playerAnchorName = "PlayerDraft"; // 플레이어 피해 숫자를 띄울 캐릭터 (Canvas 바로 아래 이름)

    [Header("히트스톱 (실제 시간, 초)")]
    [SerializeField] private bool hitStop = true;
    [SerializeField] private float hitStopBase = 0.035f;
    [SerializeField] private float hitStopPerDamage = 0.003f;
    [SerializeField] private float hitStopMax = 0.11f;
    [SerializeField] private float hitStopKillBonus = 0.05f;
    [SerializeField, Range(0f, 0.5f)] private float hitStopScale = 0.04f;

    [Header("화면 흔들림")]
    [SerializeField] private string[] shakeTargetNames = { "Background", "EnemyArea", "PlayerDraft", "CoopDraft", "PlayerShadow", "PartyViewer", "CoopTransform1", "CoopTransform2", "CoopTransform3" };
    [SerializeField, Min(0)] private int shakeThreshold = 8;
    [SerializeField] private float shakeStrength = 9f;      // 기준 피해(shakeThreshold)일 때 픽셀
    [SerializeField] private float shakeStrengthMax = 26f;
    [SerializeField] private float shakeDuration = 0.22f;

    [Header("강한 공격 (HeavyAttack 기준)")]
    [SerializeField] private float bigHitStop = 0.16f;       // 플레이어 큰 한 방 · 적 강한 공격
    [SerializeField] private float lethalHitStop = 0.24f;    // 적 치명 공격
    [SerializeField] private float bigZoom = 1.045f;
    [SerializeField] private float lethalZoom = 1.08f;
    [SerializeField] private float zoomDuration = 0.4f;
    [SerializeField] private float windupTremble = 4f;       // 예비 동작 중 적 떨림 (픽셀)
    [SerializeField] private Color windupShadeColor = new(0.086f, 0.094f, 0.106f, 0.6f); // 가운데는 옅고 가장자리로 갈수록 짙다

    [Header("플레이어 피격 비네트")]
    [SerializeField] private Color vignetteColor = new(0.78f, 0.12f, 0.14f, 0.38f);

    [Header("효과음 (비우면 재생 안 함)")]
    [SerializeField] private AudioClip hitClip;
    [SerializeField] private AudioClip hitMetalClip;
    [SerializeField] private AudioClip enemyBlockClip;
    [SerializeField] private AudioClip heavyHitClip;
    [SerializeField] private AudioClip killClip;
    [SerializeField] private AudioClip playerHitClip;
    [SerializeField] private AudioClip playerBlockClip;
    [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

    private BattleManager _battle;
    [Header("탄착 이펙트 (Resources/BattleFx/HitImpact/<종류>)")]
    [Tooltip("불꽃 · 에너지 계열에 쓰는 가산 재질. 피 · 먼지(Flesh)는 일반 합성")]
    [SerializeField] private Material impactAdditiveMaterial;
    [SerializeField] private float impactSize = 240f;
    [SerializeField] private float heavyImpactSize = 300f;
    [SerializeField] private float fleshImpactSize = 430f;
    [SerializeField] private float blockImpactSize = 260f;
    [SerializeField] private float impactDuration = 0.18f;
    [Header("무기별 탄착 (사격 직후의 피해에만 적용)")]
    [SerializeField] private List<WeaponImpact> weaponImpacts = new();
    [Tooltip("사격 뒤 이 시간(실제 시간, 초) 안에 들어온 피해를 그 총에 맞은 것으로 본다")]
    [SerializeField] private float shotWindow = 0.6f;

    [System.Serializable]
    public class WeaponImpact
    {
        public WeaponData weapon;
        [Tooltip("탄착음. 비우면 공용 탄착음")]
        public AudioClip hitClip;
        [Tooltip("기계 · 중장갑에 맞았을 때. 비우면 hitClip")]
        public AudioClip hitMetalClip;
        [Tooltip("탄착 그림 개수. 산탄은 여러 개를 흩뿌린다")]
        [Min(1)] public int impactCount = 1;
        [Tooltip("탄착 그림 크기 배율")]
        public float impactScale = 1f;
        [Tooltip("흩어지는 범위 (적 그림 크기 대비)")]
        public float spread = 0.12f;
        [Tooltip("Resources/BattleFx/HitImpact/<이름>. 비우면 적 속성에 따른 기본 그림")]
        public string impactKind;
        [Tooltip("impactKind의 낱장을 무작위 한 장이 아니라 이름 순서대로 이어 재생한다 (관통 폭발)")]
        public bool sequence;
        [Tooltip("Resources/BattleFx/Beam/<이름>. 채우면 사격 순간 총구에서 화면 끝까지 빔을 긋는다")]
        public string beamKind;
    }

    private readonly Dictionary<string, Sprite[]> _impactSprites = new();
    // 탄착 그림이 있으면 예전 범용 피격 파티클 대신 이쪽이 그린다 (EnemyView가 확인)
    public static bool DrawsImpacts { get; private set; }

    private RectTransform _root;
    private Image _vignette, _shade;
    private bool _pendingLethal;
    private Tween _windupTimeout;
    private readonly Dictionary<RectTransform, (Tween tween, Vector3 applied, Vector3 baseScale)> _zooms = new();
    private AudioSource _audio;
    private readonly List<RectTransform> _shakeTargets = new();
    private readonly Dictionary<RectTransform, (Tween tween, Vector2 applied)> _offsets = new();
    private readonly HashSet<EnemyInstance> _watched = new();
    private PlayerCombatant _player;
    private Coroutine _stopCo;
    private float _stopTimeScale = -1f; // 히트스톱이 건 값 (다른 연출이 timeScale을 바꿨으면 되돌리지 않는다)
    private float _lastNumberTime;
    private int _stack;

    private void Awake()
    {
        _root = (RectTransform)transform;
        DrawsImpacts = ImpactSprites("Flesh").Length > 0;
        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingOrder;
        if (font == null) font = TMP_Settings.defaultFontAsset;
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _shade = BuildEdgeOverlay("WindupShade", windupShadeColor, MakeVignetteSprite(0.05f, 0.95f));
        _vignette = BuildEdgeOverlay("PlayerHitVignette", vignetteColor, MakeVignetteSprite(0.78f, 0.3f));
    }

    private void Start()
    {
        _battle = BattleManager.Instance;
        CollectShakeTargets();
        MuzzleFlashOverlay.OnShot += HandlePlayerShot;
        if (_battle == null) return;
        _battle.OnBattleStarted += Rewire;
        _battle.OnEnemiesChanged += Rewire;
        _battle.OnEnemyLethalWindup += HandleLethalWindup;
        _battle.OnEnemyAttackLanding += SpawnTargetBlast;
        _battle.OnEnemyActionStarting += HandleEnemyActionStarting;
        Rewire();
    }

    private void OnDestroy()
    {
        MuzzleFlashOverlay.OnShot -= HandlePlayerShot;
        if (_battle != null)
        {
            _battle.OnBattleStarted -= Rewire;
            _battle.OnEnemiesChanged -= Rewire;
            _battle.OnEnemyLethalWindup -= HandleLethalWindup;
            _battle.OnEnemyAttackLanding -= SpawnTargetBlast;
            _battle.OnEnemyActionStarting -= HandleEnemyActionStarting;
        }
        Unwatch();
        RestoreTime();
        foreach (var kv in _offsets) { kv.Value.tween?.Kill(); if (kv.Key != null) kv.Key.anchoredPosition -= kv.Value.applied; }
        _offsets.Clear();
        foreach (var kv in _zooms) { kv.Value.tween?.Kill(); if (kv.Key != null) { kv.Key.localPosition -= kv.Value.applied; if (kv.Value.baseScale != Vector3.zero) kv.Key.localScale = kv.Value.baseScale; } }
        _zooms.Clear();
    }

    private void OnDisable() => RestoreTime();

    // ───────── 이벤트 연결 ─────────

    private void Rewire()
    {
        var state = _battle != null ? _battle.State : null;
        if (state == null) return;

        if (_player != state.Player)
        {
            if (_player != null) { _player.OnDamaged -= HandlePlayerDamaged; _player.OnBlocked -= HandlePlayerBlocked; UnwatchPlayerExtras(_player); }
            _player = state.Player;
            if (_player != null) { _player.OnDamaged += HandlePlayerDamaged; _player.OnBlocked += HandlePlayerBlocked; WatchPlayerExtras(_player); }
        }

        _watched.RemoveWhere(e => !state.Enemies.Contains(e));
        foreach (var enemy in state.Enemies)
        {
            if (enemy == null || !_watched.Add(enemy)) continue;
            var e = enemy;
            e.OnDamaged += amount => HandleEnemyDamaged(e, amount);
            e.OnBlocked += amount => HandleEnemyBlocked(e, amount);
            WatchEnemyExtras(e);
        }
    }

    private void Unwatch()
    {
        if (_player != null) { _player.OnDamaged -= HandlePlayerDamaged; _player.OnBlocked -= HandlePlayerBlocked; UnwatchPlayerExtras(_player); }
        _player = null;
        _watched.Clear(); // 적 인스턴스는 전투마다 새로 만들어지므로 람다 구독은 같이 버려진다
    }

    // ───────── 적 피격 ─────────

    private void HandleEnemyDamaged(EnemyInstance enemy, int amount)
    {
        if (amount <= 0 || !isActiveAndEnabled) return;
        var view = FindView(enemy);
        bool killed = enemy.IsDead;
        bool lastKill = killed && AllEnemiesDead();
        bool big = amount >= bigDamage;

        var shot = ShotImpact();
        if (view != null)
        {
            string kind = shot != null && !string.IsNullOrEmpty(shot.impactKind) && ImpactSprites(shot.impactKind).Length > 0 ? shot.impactKind : ImpactKind(enemy);
            int count = shot != null ? Mathf.Max(1, shot.impactCount) : 1;
            if (shot != null && shot.sequence && kind == shot.impactKind && impactAdditiveMaterial != null)
                SpawnPierce(view, ImpactSprites(kind), shot.impactScale);
            else
                for (int i = 0; i < count; i++)
                    SpawnImpact(view, kind, shot != null ? shot.impactScale : 1f, shot != null ? shot.spread : 0.12f, i * 0.018f);
        }
        if (view != null)
            SpawnNumber(PointAbove(view.SpriteRect), amount.ToString(), big ? bigNumberSize : numberSize, big ? bigNumberColor : numberColor);

        bool huge = amount >= HeavyAttack.PlayerBig;
        if (huge && view != null) Zoom(LocalPoint(view.SpriteRect), bigZoom);
        if (!lastKill)
        {
            if (huge) HitStopFor(bigHitStop + (killed ? hitStopKillBonus : 0f));
            else HitStop(amount, killed);
        }
        if (amount >= shakeThreshold || killed) Shake(amount, killed);
        var shotClip = ShotClipFor(shot, enemy);
        if (shotClip != null)
        {
            // 총마다 다른 탄착음. 처치음은 그 위에 겹친다
            Play(shotClip);
            if (killed) Play(killClip);
        }
        else Play(killed ? (killClip != null ? killClip : heavyHitClip) : big && heavyHitClip != null ? heavyHitClip : HitClipFor(enemy));
    }

    // 방금 쏜 총의 탄착 설정. 사격 직후가 아니거나 등록이 없으면 null (근접 · 상태이상 피해는 공용 연출)
    private WeaponImpact ShotImpact()
    {
        if (weaponImpacts == null || weaponImpacts.Count == 0) return null;
        if (Time.unscaledTime - MuzzleFlashOverlay.LastShotTime > shotWindow) return null;
        var weapon = _battle != null && _battle.State != null ? _battle.State.CurrentWeapon : null;
        if (weapon == null) return null;
        foreach (var w in weaponImpacts) if (w != null && w.weapon == weapon) return w;
        return null;
    }

    private static AudioClip ShotClipFor(WeaponImpact shot, EnemyInstance enemy)
    {
        if (shot == null) return null;
        bool metal = EnemyTraits.HasAny(enemy, EnemyTrait.Machine | EnemyTrait.HeavyArmor);
        return metal && shot.hitMetalClip != null ? shot.hitMetalClip : shot.hitClip;
    }

    // 기계 · 중장갑은 금속성 탄착음, 나머지는 둔탁한 탄착음
    private AudioClip HitClipFor(EnemyInstance enemy)
        => hitMetalClip != null && EnemyTraits.HasAny(enemy, EnemyTrait.Machine | EnemyTrait.HeavyArmor) ? hitMetalClip : hitClip;

    // 적 방어도에 막힘: 작은 숫자와 막힘 소리
    private void HandleEnemyBlocked(EnemyInstance enemy, int absorbed)
    {
        if (absorbed <= 0 || !isActiveAndEnabled) return;
        var view = FindView(enemy);
        if (view != null) SpawnImpact(view, "Block");
        if (view != null) SpawnNumber(PointAbove(view.SpriteRect) + new Vector2(-90f, -30f), $"막음 {absorbed}", numberSize * 0.62f, blockNumberColor);
        Play(enemyBlockClip);
    }

    private bool AllEnemiesDead()
    {
        foreach (var e in _battle.Enemies) if (e != null && !e.IsDead) return false;
        return true;
    }

    // 속성이 여러 개면 눈에 띄는 쪽을 쓴다. 지정이 없으면 피 · 먼지
    private static string ImpactKind(EnemyInstance enemy)
    {
        if (EnemyTraits.HasAny(enemy, EnemyTrait.Dimension)) return "Dimension";
        if (EnemyTraits.HasAny(enemy, EnemyTrait.Mystic)) return "Mystic";
        if (EnemyTraits.HasAny(enemy, EnemyTrait.HeavyArmor)) return "Heavy";
        if (EnemyTraits.HasAny(enemy, EnemyTrait.Machine)) return "Machine";
        return "Flesh";
    }

    private Sprite[] ImpactSprites(string kind)
    {
        if (!_impactSprites.TryGetValue(kind, out var sprites))
        {
            sprites = Resources.LoadAll<Sprite>("BattleFx/HitImpact/" + kind);
            _impactSprites[kind] = sprites;
        }
        return sprites;
    }

    // 맞은 지점에 낱장 하나를 놓고, 조금 돌리거나 뒤집어 커지면서 사라지게 한다. 히트스톱 중에도 움직인다
    private void SpawnImpact(EnemyView view, string kind, float scale = 1f, float spread = 0.12f, float delay = 0f)
    {
        var sprites = ImpactSprites(kind);
        if (sprites.Length == 0) return;

        var corners = new Vector3[4];
        view.SpriteRect.GetWorldCorners(corners);
        Vector2 min = _root.InverseTransformPoint(corners[0]), max = _root.InverseTransformPoint(corners[2]);
        Vector2 size = max - min;
        Vector2 at = (min + max) * 0.5f + new Vector2(Random.Range(-spread, spread) * size.x, (0.06f + Random.Range(-spread, spread)) * size.y);

        var go = new GameObject("HitImpact", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        float side = kind == "Flesh" ? fleshImpactSize : kind == "Heavy" ? heavyImpactSize : kind == "Block" ? blockImpactSize : impactSize;
        rt.sizeDelta = Vector2.one * side * scale;
        rt.anchoredPosition = at;
        rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-14f, 14f)); // 총알이 왼쪽에서 오므로 크게 돌리지 않는다
        float flipY = Random.value < 0.5f ? -1f : 1f;
        rt.localScale = new Vector3(0.72f, 0.72f * flipY, 1f);

        var image = go.GetComponent<Image>();
        image.sprite = sprites[Random.Range(0, sprites.Length)];
        image.raycastTarget = false;
        if (kind != "Flesh" && impactAdditiveMaterial != null) image.material = impactAdditiveMaterial;

        if (delay > 0f) image.color = new Color(1f, 1f, 1f, 0f);
        DOTween.Sequence().SetUpdate(true).SetLink(go)
            .AppendInterval(delay).AppendCallback(() => image.color = Color.white)
            .Append(rt.DOScale(new Vector3(1.12f, 1.12f * flipY, 1f), impactDuration).SetEase(Ease.OutCubic))
            .Join(image.DOFade(0f, impactDuration * 0.6f).SetDelay(impactDuration * 0.4f))
            .OnComplete(() => Destroy(go));
    }

    private static EnemyView FindView(EnemyInstance enemy)
    {
        foreach (var view in FindObjectsByType<EnemyView>(FindObjectsSortMode.None))
            if (view.Instance == enemy) return view;
        return null;
    }

    // ───────── 플레이어 피격 ─────────

    private void HandlePlayerDamaged(int amount)
    {
        if (amount <= 0 || !isActiveAndEnabled) return;
        SpawnNumber(PlayerPoint(), amount.ToString(), amount >= bigDamage ? bigNumberSize : numberSize, playerNumberColor);
        var tier = _pendingLethal ? HeavyAttack.Tier.Lethal : HeavyAttack.Of(amount);
        if (tier == HeavyAttack.Tier.Lethal)
        {
            HitStopFor(lethalHitStop);
            Zoom(PlayerPoint(), lethalZoom);
            Shake(shakeThreshold * 4, true);
        }
        else if (tier == HeavyAttack.Tier.Heavy)
        {
            HitStopFor(bigHitStop);
            Zoom(PlayerPoint(), bigZoom);
            Shake(Mathf.Max(amount, shakeThreshold), false);
        }
        else
        {
            HitStop(amount, false);
            Shake(Mathf.Max(amount, shakeThreshold), false);
        }
        EndWindup();
        FlashVignette(amount);
        Play(playerHitClip);
    }

    // ───────── 치명 공격 예비 동작 ─────────

    private void HandleLethalWindup(EnemyInstance enemy)
    {
        if (!isActiveAndEnabled) return;
        _pendingLethal = true;
        var view = FindView(enemy);
        if (view != null && windupTremble > 0f)
            Offset(view.SpriteRect, 0.55f, t => Random.insideUnitCircle * windupTremble * Mathf.Min(1f, t * 3f));
        if (_shade != null)
        {
            _shade.DOKill();
            _shade.DOFade(windupShadeColor.a, 0.25f).SetUpdate(true).SetLink(_shade.gameObject);
        }
        // 방어도로 전부 막아 피격 이벤트가 오지 않아도 어둠은 걷는다
        _windupTimeout?.Kill();
        _windupTimeout = DOVirtual.DelayedCall(1.6f, EndWindup, true).SetLink(gameObject);
    }

    private void EndWindup()
    {
        _pendingLethal = false;
        _windupTimeout?.Kill();
        _windupTimeout = null;
        if (_shade == null || _shade.color.a <= 0f) return;
        _shade.DOKill();
        _shade.DOFade(0f, 0.35f).SetUpdate(true).SetLink(_shade.gameObject);
    }

    private void HandlePlayerBlocked(int absorbed)
    {
        if (absorbed <= 0 || !isActiveAndEnabled) return;
        SpawnNumber(PlayerPoint() + new Vector2(-110f, -40f), $"막음 {absorbed}", numberSize * 0.62f, blockNumberColor);
        Play(playerBlockClip);
    }

    // ───────── 피해 숫자 ─────────

    private void SpawnNumber(Vector2 at, string text, float size, Color color)
    {
        // 연타는 조금씩 위로 쌓고 좌우로 흩는다
        _stack = Time.unscaledTime - _lastNumberTime < 0.35f ? _stack + 1 : 0;
        _lastNumberTime = Time.unscaledTime;
        at += new Vector2((_stack % 2 == 0 ? -1f : 1f) * 26f + Random.Range(-10f, 10f), _stack * 40f);

        var go = new GameObject("DamageNumber", typeof(RectTransform), typeof(CanvasRenderer));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(300f, 90f);
        rt.anchoredPosition = at;
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;

        rt.localScale = Vector3.one * 1.6f;
        DOTween.Sequence().SetUpdate(true).SetLink(go)
            .Append(rt.DOScale(1f, 0.16f).SetEase(Ease.OutBack))
            .Join(rt.DOAnchorPosY(at.y + 34f, 0.16f).SetEase(Ease.OutQuad))
            .Append(rt.DOAnchorPosY(at.y + 70f, 0.55f).SetEase(Ease.OutCubic))
            .Insert(0.42f, t.DOFade(0f, 0.3f))
            .OnComplete(() => Destroy(go));
    }

    private Vector2 PointAbove(RectTransform target)
    {
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        Vector3 top = (corners[1] + corners[2]) * 0.5f;
        Vector3 center = (corners[0] + corners[2]) * 0.5f;
        Vector3 world = Vector3.Lerp(center, top, 0.55f);
        return (Vector2)_root.InverseTransformPoint(world);
    }

    private RectTransform _playerAnchor;
    private Vector2 PlayerPoint()
    {
        if (_playerAnchor == null)
            _playerAnchor = GetComponentInParent<Canvas>().rootCanvas.transform.Find(playerAnchorName) as RectTransform;
        return _playerAnchor != null ? PointAbove(_playerAnchor) : new Vector2(-560f, 0f);
    }

    // ───────── 착탄 폭발 ─────────

    // 플레이어 발밑에 구덩이 · 먼지 · 파편을 남기고 그 위로 폭발 프레임을 터뜨린다 (EnemyData.targetBlastFrames). 히트스톱 중에도 움직인다
    private void SpawnTargetBlast(EnemyInstance enemy)
    {
        if (DrawsArtillery(enemy)) return; // 곡사 포격 그림이 있으면 포탄 낙하 → 폭발을 따로 그린다 (HandleEnemyActionStarting)
        var frames = enemy?.Data != null ? enemy.Data.targetBlastFrames : null;
        if (frames == null || frames.Length == 0 || !isActiveAndEnabled) return;
        PlayerPoint(); // _playerAnchor를 찾아 둔다
        if (_playerAnchor == null) return;

        var corners = new Vector3[4];
        _playerAnchor.GetWorldCorners(corners);
        Vector3 feet = (corners[0] + corners[3]) * 0.5f;
        var body = _playerAnchor.GetComponentInChildren<Image>();
        if (body != null && BattleUnitLook.TryVisibleFeetWorld(body, out Vector3 visibleFeet)) feet = visibleFeet;

        GroundImpactFx.Play(_root, feet, 1.5f, GroundImpactFx.StageDustColor());

        float side = enemy.Data.targetBlastSize;
        var go = new GameObject("TargetBlast", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.one * side;
        rt.anchoredPosition = (Vector2)_root.InverseTransformPoint(feet) + new Vector2(0f, side * 0.27f);
        rt.localScale = Vector3.one * 0.55f;

        var image = go.GetComponent<Image>();
        image.sprite = frames[0];
        image.raycastTarget = false;

        const float frameTime = 0.075f, fade = 0.32f;
        var seq = DOTween.Sequence().SetUpdate(true).SetLink(go);
        seq.Join(rt.DOScale(1f, 0.1f).SetEase(Ease.OutCubic));
        for (int i = 1; i < frames.Length; i++)
        {
            var sprite = frames[i];
            seq.InsertCallback(i * frameTime, () => image.sprite = sprite);
        }
        float end = frames.Length * frameTime;
        seq.Insert(0.1f, rt.DOScale(1.22f, end + fade - 0.1f).SetEase(Ease.OutQuad));
        seq.Insert(end, image.DOFade(0f, fade).SetEase(Ease.InQuad));
        seq.OnComplete(() => Destroy(go));
    }

    // ───────── 히트스톱 ─────────

    private void HitStop(int amount, bool killed)
        => HitStopFor(Mathf.Min(hitStopMax, hitStopBase + amount * hitStopPerDamage) + (killed ? hitStopKillBonus : 0f));

    private void HitStopFor(float duration)
    {
        if (!hitStop) return;
        if (_stopCo != null) StopCoroutine(_stopCo);
        else if (Time.timeScale < 0.99f) return; // 다른 연출(슬로모션 등)이 시간을 바꿔 둔 상태면 건드리지 않는다
        _stopCo = StartCoroutine(StopRoutine(duration));
    }

    private IEnumerator StopRoutine(float duration)
    {
        _stopTimeScale = hitStopScale;
        Time.timeScale = hitStopScale;
        yield return new WaitForSecondsRealtime(duration);
        RestoreTime();
    }

    private void RestoreTime()
    {
        if (_stopTimeScale >= 0f && Mathf.Approximately(Time.timeScale, _stopTimeScale)) Time.timeScale = 1f;
        _stopTimeScale = -1f;
        _stopCo = null;
    }

    // ───────── 화면 흔들림 ─────────

    private void CollectShakeTargets()
    {
        _shakeTargets.Clear();
        var canvas = GetComponentInParent<Canvas>().rootCanvas.transform;
        foreach (var name in shakeTargetNames)
            if (canvas.Find(name) is RectTransform rt) _shakeTargets.Add(rt);
    }

    private void Shake(int amount, bool killed)
    {
        if (_shakeTargets.Count == 0 || shakeStrength <= 0f) return;
        float strength = Mathf.Min(shakeStrengthMax, shakeStrength * Mathf.Max(1f, (float)amount / Mathf.Max(1, shakeThreshold)) * (killed ? 1.3f : 1f));
        foreach (var rt in _shakeTargets)
        {
            if (rt == null) continue;
            Offset(rt, shakeDuration, t => Random.insideUnitCircle * strength * (1f - t) * (1f - t));
        }
    }

    // 대상 위치에 오프셋을 "더했다 빼는" 방식으로 흔든다. 대상의 다른 트윈(등장·공격 모션)을 끄거나 위치를 덮어쓰지 않는다.
    private void Offset(RectTransform rt, float duration, System.Func<float, Vector2> curve)
    {
        if (_offsets.TryGetValue(rt, out var prev))
        {
            prev.tween?.Kill();
            if (rt != null) rt.anchoredPosition -= prev.applied;
        }
        _offsets[rt] = (null, Vector2.zero);
        var tween = DOVirtual.Float(0f, 1f, duration, t =>
        {
            if (rt == null) return;
            var cur = _offsets[rt];
            Vector2 next = t >= 1f ? Vector2.zero : curve(t);
            rt.anchoredPosition += next - cur.applied;
            _offsets[rt] = (cur.tween, next);
        }).SetUpdate(true).SetEase(Ease.Linear).SetLink(rt.gameObject);
        _offsets[rt] = (tween, _offsets[rt].applied); // 생성 중에 이미 한 번 적용됐을 수 있으니 적용량은 유지
    }

    // ───────── 줌 ─────────

    // 전장(흔들림 대상)만 point를 중심으로 잠깐 확대했다 돌아온다. HUD는 그대로.
    // 흔들림처럼 위치는 "더했다 빼는" 방식이라 다른 트윈과 섞여도 제자리로 돌아온다.
    private void Zoom(Vector2 point, float peak)
    {
        if (peak <= 1f || zoomDuration <= 0f) return;
        foreach (var rt in _shakeTargets)
        {
            if (rt == null) continue;
            // 공격 모션은 그림 크기를 스스로 정한다(재생 중 1.75배 등). 그 값을 기준 크기로 잡으면 모션이 끝나도 커진 채 남으므로 위치만 움직인다
            var pose = rt.GetComponent<PoseSequencePlayer>();
            bool scales = pose == null || !pose.IsPlaying;
            Vector3 baseScale = rt.localScale;
            if (_zooms.TryGetValue(rt, out var prev))
            {
                prev.tween?.Kill();
                rt.localPosition -= prev.applied;
                if (scales && prev.baseScale != Vector3.zero)
                {
                    baseScale = prev.baseScale;
                    rt.localScale = baseScale;
                }
            }
            var target = rt;
            var bs = scales ? baseScale : Vector3.zero; // zero = 크기는 건드리지 않는 줌
            _zooms[rt] = (null, Vector3.zero, bs);
            var tween = DOVirtual.Float(0f, 1f, zoomDuration, t =>
            {
                if (target == null) return;
                // 앞 15%에 확대, 나머지 동안 부드럽게 복귀
                float e = t < 0.15f ? t / 0.15f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.15f) / 0.85f);
                float k = t >= 1f ? 1f : 1f + (peak - 1f) * e;
                var cur = _zooms[target];
                Vector3 basePos = target.localPosition - cur.applied;
                Vector3 next = (Vector3)(((Vector2)basePos - point) * (k - 1f));
                target.localPosition = basePos + next;
                if (scales && (pose == null || !pose.IsPlaying)) target.localScale = bs * k;
                _zooms[target] = (cur.tween, next, bs);
            }).SetUpdate(true).SetEase(Ease.Linear).SetLink(rt.gameObject)
              .OnComplete(() => _zooms.Remove(target)); // 끝난 줌의 기준 크기를 다음 줌이 다시 쓰지 않게
            _zooms[rt] = (tween, _zooms[rt].applied, bs);
        }
    }

    private Vector2 LocalPoint(RectTransform target)
    {
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        return (Vector2)_root.InverseTransformPoint((corners[0] + corners[2]) * 0.5f);
    }

    // ───────── 비네트 ─────────

    // 가장자리만 칠하는 전체 화면 그림 (플레이어 피격 붉은 비네트, 치명 공격 예비 동작의 어둠)
    private Image BuildEdgeOverlay(string name, Color color, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        img.color = new Color(color.r, color.g, color.b, 0f);
        return img;
    }



    // start: 칠하기 시작하는 거리(0 가운데 – 1 가장자리), width: 짙어지는 구간 폭
    private static Sprite MakeVignetteSprite(float start, float width)
    {
        const int w = 128, h = 72;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs(x / (w - 1f) - 0.5f) * 2f, dy = Mathf.Abs(y / (h - 1f) - 0.5f) * 2f;
                float d = Mathf.Clamp01((Mathf.Max(dx, dy) * 0.7f + Mathf.Sqrt(dx * dx + dy * dy) * 0.3f - start) / width);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(d * d * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
    }

    private void FlashVignette(int amount)
    {
        if (_vignette == null) return;
        float peak = vignetteColor.a * Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(1, bigDamage, amount));
        _vignette.DOKill();
        _vignette.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, 0f);
        DOTween.Sequence().SetUpdate(true).SetLink(_vignette.gameObject)
            .Append(_vignette.DOFade(peak, 0.06f))
            .Append(_vignette.DOFade(0f, 0.45f).SetEase(Ease.InQuad));
    }

    // ───────── 효과음 ─────────

    private void Play(AudioClip clip)
    {
        if (clip == null || _audio == null) return;
        _audio.pitch = Random.Range(0.95f, 1.05f);
        _audio.PlayOneShot(clip, volume);
    }
}

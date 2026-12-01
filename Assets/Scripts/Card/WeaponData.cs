using UnityEngine;
using UnityEngine.Serialization;

// 무기고 영구 강화 종류. 연사형(탄약 많음)은 탄창을, 한방형(탄약 적음·한 발이 강함)은 사격 피해를 키운다.
public enum WeaponUpgradeType
{
    None,
    MaxAmmo,    // 최대 탄약 증가 (전투 시작·재장전 탄약도 같이 오른다)
    ShotDamage, // 탄약을 쓰는 공격의 타격마다 피해 증가
}

// 이 총으로 쏜 직후의 피해에 쓰는 탄착 연출 (BattleImpactFx). 기본값 그대로면 공용 연출이다
[System.Serializable]
public class WeaponImpact
{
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

// 무기 하나의 모든 것: 전투 규칙 · 카드 · 탄착 연출 · 로비 표시 · 무기고 강화.
// 에셋을 Assets/Data/Weapons에 만들면 WeaponCatalog에 자동으로 등록된다. 인스펙터 맨 위에 아직 채워야 할 것이 나온다.
// 캐릭터 그림(대기 · 공격)만 캐릭터 쪽(PlayerCharData.weaponVisuals)에 둔다 — 캐릭터마다 다른 그림이기 때문이다.
// 로비 시작 덱(StartingWeaponData)과는 별개다.
[CreateAssetMenu(fileName = "NewWeapon", menuName = "Game Asset/Weapon")]
public class WeaponData : ScriptableObject
{
    [SerializeField] private string weaponName;
    [Tooltip("이 무기를 장착하면 모든 무기 사격 카드를 이 카드의 사본으로 교체합니다.")]
    [SerializeField] private CardData shootingCard;

    [Header("최대 탄약")]
    [Tooltip("재장전 및 총기 전환 시 현재 탄약을 이 수로 채웁니다.")]
    [FormerlySerializedAs("ammoOnEquip")]
    [SerializeField, Min(0)] private int maxAmmo = 3;

    [Header("재장전")]
    [Tooltip("이 무기를 들면 재장전 카드를 이 카드의 사본으로 바꿉니다. 비우면 기본 재장전 카드를 그대로 씁니다.")]
    [SerializeField] private CardData reloadCard;
    [Tooltip("재장전 카드 한 번에 채우는 탄약. 0이면 최대 탄약까지 전부 (산탄총은 1)")]
    [SerializeField, Min(0)] private int reloadAmount;

    [Header("사용 횟수 제한 (충전식 무기)")]
    [Tooltip("한 런에서 이 무기로 사격할 수 있는 횟수. 다 쓰면 기본 무기로 돌아가고 이 무기로 바꾸는 카드는 덱에서 빠집니다. 0이면 제한 없음")]
    [SerializeField, Min(0)] private int shotLimit;

    [Header("조정간 (돌격소총)")]
    [Tooltip("연사 모드일 때 무기 사격 카드를 이 카드의 사본으로 바꿉니다. 비우면 조정간이 없는 무기")]
    [SerializeField] private CardData burstShootingCard;
    [Tooltip("이 무기를 든 동안 매 턴 손패에 넣어 주는 조정간 전환 카드 (휘발성). 비우면 넣지 않습니다")]
    [SerializeField] private CardData fireSelectorCard;

    [Header("초탄 · 막탄")]
    [Tooltip("켜면 재장전 후 처음 탄약을 쓰는 카드(초탄)와 탄창을 비우는 카드(막탄) 판정이 이 무기에 적용됩니다.")]
    [SerializeField] private bool usesAmmoBoundary;

    [Header("탄착 (전투 연출)")]
    [SerializeField] private WeaponImpact impact = new();

    [Header("노출")]
    [Tooltip("훈련장 무기 선택에 나온다")]
    [SerializeField] private bool showInTraining = true;
    [Tooltip("무기고 · 출정 준비의 무기 칸에 나온다. 칸은 카탈로그 순서대로 채운다. 켜려면 아래 로비 그림 두 장이 있어야 한다")]
    [SerializeField] private bool showInLobby;

    [Header("로비 표시 (무기고 · 출정 준비 · 작전 현황)")]
    [Tooltip("먹색 바탕 위에 놓는 밝은 그림 (무기고 목록 칸 · 작전 현황)")]
    [SerializeField] private Sprite lobbyArtLight;
    [Tooltip("회백 바탕 위에 놓는 먹색 그림 (무기고 가운데 판 · 출정 준비)")]
    [SerializeField] private Sprite lobbyArtDark;
    [Tooltip("출정 준비 도면 주석 (예: CAL .357 MAG  ·  CYL 6)")]
    [SerializeField, TextArea(2, 3)] private string blueprintSpec;
    [Tooltip("도면 가로 치수 (예: 318 mm)")]
    [SerializeField] private string blueprintLength;
    [Tooltip("도면 세로 치수")]
    [SerializeField] private string blueprintHeight;

    [Header("무기고 강화")]
    [SerializeField] private WeaponUpgradeType upgradeType;
    [Tooltip("단계별 누적 수치. [1, 2]면 1단계 +1, 2단계 +2. 배열 길이가 최대 단계다.")]
    [SerializeField] private int[] upgradeValues = new int[0];
    [Tooltip("각 단계로 올리는 파츠. 마지막 단계는 무기고 시설 Lv.2가 필요하다 (WeaponUpgrades)")]
    [SerializeField] private int[] upgradeCosts = new int[0];

    public string WeaponName => weaponName;
    public CardData ShootingCard => shootingCard;
    public int MaxAmmo => Mathf.Max(0, maxAmmo);
    public CardData ReloadCard => reloadCard;
    public int ReloadAmount => Mathf.Max(0, reloadAmount);
    public int ShotLimit => Mathf.Max(0, shotLimit);
    public bool UsesAmmoBoundary => usesAmmoBoundary;
    public CardData BurstShootingCard => burstShootingCard;
    public CardData FireSelectorCard => fireSelectorCard;
    public bool HasFireSelector => burstShootingCard != null;
    public bool ShowInTraining => showInTraining;
    public bool ShowInLobby => showInLobby;
    public WeaponImpact Impact => impact;
    public Sprite LobbyArtLight => lobbyArtLight;
    public Sprite LobbyArtDark => lobbyArtDark;
    public string BlueprintSpec => blueprintSpec;
    public string BlueprintLength => blueprintLength;
    public string BlueprintHeight => blueprintHeight;

    public WeaponUpgradeType UpgradeType => upgradeType;
    public int MaxUpgradeLevel => upgradeType == WeaponUpgradeType.None || upgradeValues == null ? 0 : upgradeValues.Length;
    public int UpgradeValueAt(int level)
        => level <= 0 || MaxUpgradeLevel == 0 ? 0 : upgradeValues[Mathf.Min(level, MaxUpgradeLevel) - 1];
    // level 단계로 올리는 비용 (1부터). 비용 표가 없으면 0
    public int UpgradeCostTo(int level)
        => upgradeCosts == null || level <= 0 || level > upgradeCosts.Length ? 0 : upgradeCosts[level - 1];
    public int MaxAmmoBonusAt(int level) => upgradeType == WeaponUpgradeType.MaxAmmo ? UpgradeValueAt(level) : 0;
    public int ShotDamageBonusAt(int level) => upgradeType == WeaponUpgradeType.ShotDamage ? UpgradeValueAt(level) : 0;
}

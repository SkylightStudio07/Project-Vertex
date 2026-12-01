using UnityEngine;
using UnityEngine.Serialization;

// 무기고 영구 강화 종류. 연사형(탄약 많음)은 탄창을, 한방형(탄약 적음·한 발이 강함)은 사격 피해를 키운다.
public enum WeaponUpgradeType
{
    None,
    MaxAmmo,    // 최대 탄약 증가 (전투 시작·재장전 탄약도 같이 오른다)
    ShotDamage, // 탄약을 쓰는 공격의 타격마다 피해 증가
}

// 전투 무기의 정적 정의. 로비 시작 덱(StartingWeaponData)과는 별개다.
// 에셋을 Assets/Data/Weapons에 만들면 WeaponCatalog에 자동으로 등록된다.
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

    [Header("노출")]
    [Tooltip("훈련장 무기 선택에 나온다")]
    [SerializeField] private bool showInTraining = true;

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

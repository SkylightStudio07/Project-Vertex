using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 출정 준비(메뉴 01) 화면 내용: 선택 무기(그림 · 수치) · 무기 칸 4개 · 시작 덱 줄 · 특전 카드 · 진행 중 의뢰.
// 출정·닫기는 TentInteractionHandler가 맡고, 이 컴포넌트는 보여 주기만 한다. 아트: ArtDirection/LoadoutMockup (v3, layout.json 1920×1080)
// 선택 무기는 런 무기(RunLoadout)를 읽는다. 칸을 누르면 시작 무기가 바뀐다 (RunLoadout.Choose). 그 총기로 바꾸는 카드를 한 번이라도 얻어야 풀린다 (WeaponUnlocks) — 잠긴 칸은 자물쇠 표시.
public class LoadoutView : MonoBehaviour
{
    // 무기 칸. 씬에는 칸(UI)만 놓여 있고, 무기는 카탈로그에서 "로비 표시"가 켜진 것을 순서대로 채운다.
    // 그림 · 도면 주석 · 치수는 무기 에셋에 있다 (WeaponData > 로비 표시)
    [System.Serializable]
    public class Slot
    {
        [System.NonSerialized] public WeaponData weapon;
        public Image frame;
        public Image artImage;
        public TextMeshProUGUI nameText;
        public GameObject lockIcon;
        public GameObject costRoot;
        public TextMeshProUGUI costText;
    }

    [Header("무기")]
    [SerializeField] private Image heroArt;
    [SerializeField] private TextMeshProUGUI weaponName;
    [SerializeField] private TextMeshProUGUI weaponSubtitle;
    [SerializeField] private TextMeshProUGUI ammoValue, shotValue, upgradeValue;
    [SerializeField] private TextMeshProUGUI specText;

    [Header("도면 (명일방주 오퍼레이터 파일 느낌)")]
    [SerializeField] private RectTransform dimBottom;        // 가로 치수선 (그려진 무기 폭에 맞춤)
    [SerializeField] private RectTransform dimLeft;          // 세로 치수선
    [SerializeField] private TextMeshProUGUI dimBottomLabel, dimLeftLabel;
    [SerializeField] private float dimGap = 26f;
    [SerializeField] private List<Slot> slots = new();
    [SerializeField] private Sprite slotNormal, slotSelected, slotLocked, slotEmpty;
    [SerializeField] private Color paperColor = new(0.933f, 0.941f, 0.949f, 1f);
    [SerializeField] private Color inkColor = new(0.086f, 0.094f, 0.106f, 1f);

    [Header("무기고로")]
    [SerializeField] private Button armoryLink;
    [SerializeField] private Button closeButton;        // 출정 준비 닫기 (TentInteractionHandler.closeButton)
    [SerializeField] private Button armoryMenuButton;   // 로비 메뉴의 무기고 버튼

    [Header("시작 덱")]
    [SerializeField] private TextMeshProUGUI deckTitle;
    [Tooltip("스크롤 목록 안의 줄 틀 (세로 레이아웃이 줄을 쌓는다. 판은 3줄 높이 고정, 넘치면 스크롤)")]
    [SerializeField] private RectTransform rowTemplate;
    [SerializeField] private Sprite iconAttack, iconDefense, iconReload;

    [Header("진행 중 의뢰")]
    [SerializeField] private TextMeshProUGUI questHeader;
    [SerializeField] private List<GameObject> questRows = new();
    [SerializeField] private List<TextMeshProUGUI> questNames = new();

    private readonly List<GameObject> _rows = new();

    private void Awake()
    {
        rowTemplate.gameObject.SetActive(false);
        AssignSlots();
        foreach (var slot in slots)
        {
            if (slot.frame == null) continue;
            var button = slot.frame.GetComponent<Button>();
            if (button == null) button = slot.frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            var picked = slot;
            button.onClick.AddListener(() => Pick(picked));
        }
        if (armoryLink != null) armoryLink.onClick.AddListener(() =>
        {
            if (closeButton != null) closeButton.onClick.Invoke();
            if (armoryMenuButton != null && armoryMenuButton.interactable) armoryMenuButton.onClick.Invoke();
        });
    }

    // 칸을 누르면 그 무기를 시작 무기로 고른다. 잠긴 무기(전환 카드를 아직 얻지 못함)는 고를 수 없다
    private void Pick(Slot slot)
    {
        if (slot.weapon == null || !RunLoadout.Choose(slot.weapon)) return;
        RefreshWeapon();
    }

    private bool _slotsAssigned;

    // 칸에 무기를 채운다 (카탈로그 순서). 꺼진 채로 Refresh가 먼저 불려도 되도록 한 번만 한다
    private void AssignSlots()
    {
        if (_slotsAssigned) return;
        _slotsAssigned = true;
        var weapons = WeaponCatalog.ForLobby();
        for (int i = 0; i < slots.Count; i++) slots[i].weapon = i < weapons.Count ? weapons[i] : null;
        if (weapons.Count > slots.Count) Debug.LogWarning($"[출정 준비] 로비에 표시할 무기가 {weapons.Count}개인데 칸이 {slots.Count}개입니다. 넘치는 무기는 나오지 않습니다.");
    }

    private void OnEnable()
    {
        if (QuestManager.Instance != null) QuestManager.Instance.OnStateChanged += RefreshQuests;
        Refresh();
    }

    private void OnDisable()
    {
        if (QuestManager.Instance != null) QuestManager.Instance.OnStateChanged -= RefreshQuests;
    }

    public void Refresh()
    {
        RefreshWeapon();
        RefreshDeck();
        RefreshQuests();
    }

    private void RefreshWeapon()
    {
        AssignSlots();
        var w = RunLoadout.Weapon;
        heroArt.sprite = w != null ? w.LobbyArtDark : null;
        heroArt.enabled = heroArt.sprite != null;
        if (w != null)
        {
            int level = WeaponUpgrades.GetLevel(w);
            weaponName.text = w.WeaponName;
            weaponSubtitle.text = w == WeaponCatalog.Default ? "기본 시작 무기" : "시작 무기";
            ammoValue.text = (w.MaxAmmo + w.MaxAmmoBonusAt(level)).ToString();
            int shot = w.ShotDamageBonusAt(level);
            shotValue.text = shot > 0 ? $"+{shot}" : "+0";
            upgradeValue.text = w.MaxUpgradeLevel > 0 ? $"{level} / {w.MaxUpgradeLevel}" : "—";
        }

        if (specText != null) specText.text = w != null ? w.BlueprintSpec : "";
        PlaceDimensions(w);

        foreach (var s in slots)
        {
            bool empty = s.weapon == null;
            bool selected = !empty && s.weapon == w;
            bool locked = !empty && !WeaponUnlocks.IsUnlocked(s.weapon);
            s.frame.sprite = empty ? slotEmpty : selected ? slotSelected : locked ? slotLocked : slotNormal;
            s.artImage.gameObject.SetActive(!empty);
            if (!empty) { s.artImage.sprite = s.weapon.LobbyArtDark; s.artImage.color = locked ? new Color(1f, 1f, 1f, 0.55f) : Color.white; }
            if (s.nameText != null)
            {
                s.nameText.gameObject.SetActive(!empty);
                s.nameText.text = empty ? "" : s.weapon.WeaponName;
                s.nameText.color = selected ? paperColor : inkColor;
                s.nameText.alignment = selected ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            }
            if (s.lockIcon != null) s.lockIcon.SetActive(locked);
            if (s.costRoot != null) s.costRoot.SetActive(false); // 해금은 비용이 아니라 전환 카드 첫 획득으로 풀린다 (WeaponUnlocks)
            if (s.costText != null) s.costText.text = "1";
        }
    }

    // 비율을 지킨 채 그려진 그림의 실제 사각형에 치수선을 붙인다
    private void PlaceDimensions(WeaponData weapon)
    {
        if (dimBottom == null || dimLeft == null || heroArt.sprite == null) return;
        var box = heroArt.rectTransform;
        var spr = heroArt.sprite.rect;
        float scale = Mathf.Min(box.rect.width / spr.width, box.rect.height / spr.height);
        float w = spr.width * scale, h = spr.height * scale;
        Vector2 c = box.anchoredPosition; // 피벗 가운데
        dimBottom.anchoredPosition = new Vector2(c.x - w / 2f, c.y - h / 2f - dimGap);
        dimBottom.sizeDelta = new Vector2(w, dimBottom.sizeDelta.y);
        dimLeft.anchoredPosition = new Vector2(c.x - w / 2f - dimGap, c.y - h / 2f);
        dimLeft.sizeDelta = new Vector2(dimLeft.sizeDelta.x, h);
        if (dimBottomLabel != null) dimBottomLabel.text = weapon != null ? weapon.BlueprintLength : "";
        if (dimLeftLabel != null) dimLeftLabel.text = weapon != null ? weapon.BlueprintHeight : "";
    }

    // 지금 덱(DeckManager)을 카드별로 묶어 한 줄씩. 무기고에서 강화한 카드는 청록 + 표식
    private void RefreshDeck()
    {
        foreach (var r in _rows) if (r != null) Destroy(r);
        _rows.Clear();

        var deck = DeckManager.Instance != null ? DeckManager.Instance.PlayerDeck : null;
        var order = new List<string>();
        var groups = new Dictionary<string, (CardData card, int count)>();
        if (deck != null)
            foreach (var c in deck)
            {
                if (c == null) continue;
                string key = PlayerRecord.KeyOf(c) + (c.isUpgraded ? "+" : "");
                if (groups.TryGetValue(key, out var g)) groups[key] = (g.card, g.count + 1);
                else { groups[key] = (c, 1); order.Add(key); }
            }

        int total = deck?.Count ?? 0;
        deckTitle.text = $"시작 덱 ({total})";
        for (int i = 0; i < order.Count; i++)
        {
            var (card, count) = groups[order[i]];
            var row = Instantiate(rowTemplate, rowTemplate.parent);
            row.gameObject.SetActive(true);
            row.Find("Icon").GetComponent<Image>().sprite = IconOf(card);
            row.Find("Txt_Name").GetComponent<TextMeshProUGUI>().text = card.CardName;
            row.Find("Txt_Effect").GetComponent<TextMeshProUGUI>().text = card.GetDescription(card.isUpgraded).Replace("\n", " ");
            row.Find("Txt_Count").GetComponent<TextMeshProUGUI>().text = $"×{count}";
            row.Find("Mark_Upgraded").gameObject.SetActive(card.isUpgraded);
            _rows.Add(row.gameObject);
        }
    }

    private Sprite IconOf(CardData c)
    {
        if (c.BaseCardName.Contains("재장전")) return iconReload;
        return c.Type == CardData.CardType.Attack ? iconAttack : iconDefense;
    }

    private void RefreshQuests()
    {
        var q = QuestManager.Instance;
        var accepted = q != null ? new List<QuestData>(q.Accepted) : new List<QuestData>();
        questHeader.text = accepted.Count == 0 ? "진행 중 의뢰 없음" : $"진행 중 의뢰  <b>{accepted.Count} / {q.MaxActive}</b>";
        for (int i = 0; i < questRows.Count; i++)
        {
            bool on = i < accepted.Count;
            questRows[i].SetActive(on);
            if (on) questNames[i].text = accepted[i].title;
        }
    }
}

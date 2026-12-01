using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using K = CompanionSkillUIKit;

// 조정간 표시 (단발 / 연사). 기획: Docs/기획/무기_시스템.md 9절
// 조정간이 있는 무기(WeaponData.BurstShootingCard)를 들었을 때만 탄약 칸 옆, 초탄 · 막탄 칩 자리에 나타난다.
// 표시만 한다 — 전환은 매 턴 손패에 들어오는 조정간 카드로 한다 (ToggleFireModeEffect).
// 지금 모양은 코드로 만든 임시 판이다. 그림이 확정되면 스프라이트로 바꾼다 (ArtDirection/BattleHUD/FireSelector_v1).
public class FireSelectorView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private const float SegmentW = 50f, SegmentH = 24f, Gap = 4f;
    private static readonly Color Off = new(0.2f, 0.215f, 0.235f, 1f);

    private RectTransform _rect;
    private CanvasGroup _group;
    private Image _single, _burst;
    private TextMeshProUGUI _singleText, _burstText;
    private int _hash = int.MinValue;
    private bool _hovered;

    // parent: 1920×1080 좌상단 기준으로 배치하는 전투 UI 루트. pos: 표시 왼쪽 위
    public static FireSelectorView Create(RectTransform parent, TMP_FontAsset font, Vector2 pos, int sortingOrder)
    {
        var go = new GameObject("FireSelector", typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var view = go.AddComponent<FireSelectorView>();
        view.Build(font, pos, sortingOrder);
        return view;
    }

    private void Build(TMP_FontAsset font, Vector2 pos, int sortingOrder)
    {
        _rect = (RectTransform)transform;
        K.TopLeft(_rect, pos.x, pos.y, SegmentW * 2f + Gap, SegmentH);

        // 마우스 올림(설명 판)을 받으려면 레이캐스터가 필요하다. 부모 캔버스에 붙이면 칩 · 태그까지 입력을 막을 수 있어 자기 캔버스를 둔다
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingOrder;
        gameObject.AddComponent<GraphicRaycaster>();
        _group = gameObject.AddComponent<CanvasGroup>();

        var hit = K.Pic(transform, "Hit", null, 0, 0, _rect.sizeDelta.x, _rect.sizeDelta.y);
        hit.color = new Color(0f, 0f, 0f, 0f);
        hit.raycastTarget = true;

        _single = K.Pic(transform, "Single", null, 0, 0, SegmentW, SegmentH);
        _singleText = K.Text(_single.transform, "Label", font, 0, 0, SegmentW, SegmentH, 14, K.Paper, TextAlignmentOptions.Center, FontStyles.Bold);
        _singleText.text = "단발";
        _burst = K.Pic(transform, "Burst", null, SegmentW + Gap, 0, SegmentW, SegmentH);
        _burstText = K.Text(_burst.transform, "Label", font, 0, 0, SegmentW, SegmentH, 14, K.Paper, TextAlignmentOptions.Center, FontStyles.Bold);
        _burstText.text = "연사";
        Refresh(true);
    }

    private void Update() => Refresh(false);

    private void Refresh(bool force)
    {
        var battle = BattleManager.Instance;
        var state = battle != null && battle.IsInBattle ? battle.State : null;
        bool visible = state != null && state.HasFireSelector;
        int hash = !visible ? 0 : state.BurstFire ? 2 : 1;
        if (!force && hash == _hash) return;
        bool switched = _hash > 0 && hash > 0;
        _hash = hash;

        _group.alpha = visible ? 1f : 0f;
        _group.blocksRaycasts = visible;
        if (!visible) { if (_hovered) HideTooltip(); return; }

        Paint(_single, _singleText, !state.BurstFire);
        Paint(_burst, _burstText, state.BurstFire);
        if (switched)
        {
            _rect.DOKill(true);
            _rect.DOPunchScale(Vector3.one * 0.1f, 0.18f, 4, 0.5f).SetUpdate(true).SetLink(gameObject);
        }
    }

    private static void Paint(Image back, TextMeshProUGUI text, bool on)
    {
        back.color = on ? K.Paper : Off;
        text.color = on ? K.Ink : K.Muted;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
        var state = BattleManager.Instance != null ? BattleManager.Instance.State : null;
        if (StatusTooltipView.Instance == null || state == null || !state.HasFireSelector) return;
        StatusTooltipView.Instance.ShowNear(_rect, null, "조정간",
            "사격 카드가 단발 또는 연사로 나갑니다.\n매 턴 손패에 들어오는 조정간 카드로 전환합니다.");
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        HideTooltip();
    }

    private static void HideTooltip()
    {
        if (StatusTooltipView.Instance != null) StatusTooltipView.Instance.Hide();
    }
}

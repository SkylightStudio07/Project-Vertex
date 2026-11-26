using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 전투 화면 좌측 하단, HP 바 바로 위에 뽑을 카드 더미 · 버린 카드 더미 · 소멸 더미를 보여 준다.
// 씬에 따로 배치하지 않는다 — PlayerHUDView가 켜질 때 HP 판 아래에 스스로 만들어 붙는다.
// 그림은 Resources/BattleHUD/Piles (분절 원본: ArtDirection/BattleHUD/Piles_v1/Extracted, 2배 PNG).
// 더미는 여러 곳에서 바뀌므로(드로우 · 사용 · 턴 종료 · 카드 효과) 장수는 매 프레임 비교해서 바뀐 때만 갱신한다.
public class PileHudView : MonoBehaviour
{
    private const string Res = "BattleHUD/Piles/";

    // 배치 (HP 판 왼쪽 위 모서리 기준, 캔버스 px). 분절 layout.json 값
    private static readonly Vector2 CanvasSize = new(120f, 130f); // 더미 조각 한 칸 (PNG 240×260)
    private static readonly Vector2 TagSize = new(34f, 26f);

    private Slot _draw, _discard, _exhaust;
    private TMP_FontAsset _font;
    private RectTransform _root;
    private int _lastDraw = -1, _lastDiscard = -1, _lastExhaust = -1;

    public static void Ensure(RectTransform hpPanel, TMP_FontAsset font)
    {
        if (hpPanel == null || hpPanel.GetComponentInChildren<PileHudView>(true) != null) return;
        var go = new GameObject("PileHud", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(hpPanel, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); // HP 판 왼쪽 위 모서리
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        var view = go.AddComponent<PileHudView>();
        view._root = rt;
        view._font = font;
        view.Build();
    }

    private void Build()
    {
        // HP 판이 따로 둔 Canvas면 클릭을 받도록 레이캐스터를 보장한다
        var canvas = GetComponentInParent<Canvas>();
        if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();

        // 위치 = 칸의 왼쪽 아래 모서리 (HP 판 왼쪽 위 기준, 위가 +), 딱지 = 칸 왼쪽 위 기준 (아래가 +)
        _draw = MakeSlot("DrawPile", new Vector2(5f, -2f), new Vector2(76f, 87f), "뽑을 카드 더미",
            "매 턴 시작 시 이곳에서 카드를 뽑습니다.\n클릭하면 카드 목록을 봅니다 (섞여 있음).",
            new[] { "DrawPile_Empty", "DrawPile_Thin", "DrawPile_Mid", "DrawPile_Thick" }, new[] { 1, 4, 9 });
        _discard = MakeSlot("DiscardPile", new Vector2(129f, -2f), new Vector2(66f, 89f), "버린 카드 더미",
            "뽑을 카드 더미가 비면 버린 카드 더미를 섞어 넣습니다.\n클릭하면 카드 목록을 봅니다.",
            new[] { "DiscardPile_Empty", "DiscardPile_One", "DiscardPile_Mid", "DiscardPile_Thick" }, new[] { 1, 3, 7 });
        _exhaust = MakeSlot("ExhaustPile", new Vector2(253f, 2f), new Vector2(69f, 94f), "소멸 더미",
            "이번 전투에서 소멸한 카드입니다.\n클릭하면 카드 목록을 봅니다.",
            new[] { null, "ExhaustPile", "ExhaustPile", "ExhaustPile" }, new[] { 1, 2, 3 });
    }

    // sprites: [빈 상태, 적음, 중간, 많음], steps: 각 단계가 시작되는 장수
    private Slot MakeSlot(string name, Vector2 pos, Vector2 tagOffset, string title, string body, string[] sprites, int[] steps)
    {
        var slot = new Slot { title = title, body = body, steps = steps, sprites = new Sprite[sprites.Length] };
        for (int i = 0; i < sprites.Length; i++)
            slot.sprites[i] = sprites[i] != null ? Resources.Load<Sprite>(Res + sprites[i]) : null;
        Vector2 size = CanvasSize;

        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        slot.rect = (RectTransform)go.transform;
        slot.rect.SetParent(_root, false);
        slot.rect.anchorMin = slot.rect.anchorMax = slot.rect.pivot = Vector2.zero;
        slot.rect.anchoredPosition = pos;
        slot.rect.sizeDelta = size;
        slot.image = go.GetComponent<Image>();
        slot.image.preserveAspect = true;
        slot.image.raycastTarget = true;
        slot.image.alphaHitTestMinimumThreshold = 0f;

        // 숫자 딱지: 더미 오른쪽 아래
        var tagSprite = Resources.Load<Sprite>(Res + "Pile_CountTag");
        var tagGo = new GameObject("Count", typeof(RectTransform), typeof(Image));
        var tag = (RectTransform)tagGo.transform;
        tag.SetParent(slot.rect, false);
        tag.anchorMin = tag.anchorMax = tag.pivot = new Vector2(0f, 1f);
        tag.anchoredPosition = new Vector2(tagOffset.x, -tagOffset.y);
        tag.sizeDelta = TagSize;
        slot.tag = tagGo.GetComponent<Image>();
        slot.tag.sprite = tagSprite;
        slot.tag.color = tagSprite != null ? Color.white : new Color(0.08f, 0.09f, 0.1f, 0.95f);
        slot.tag.raycastTarget = false;

        var markSprite = Resources.Load<Sprite>(Res + "Pile_HoverMark");
        var markGo = new GameObject("Hover", typeof(RectTransform), typeof(Image));
        var mark = (RectTransform)markGo.transform;
        mark.SetParent(tag, false);
        mark.anchorMin = Vector2.zero; mark.anchorMax = Vector2.one; mark.offsetMin = mark.offsetMax = Vector2.zero;
        slot.hover = markGo.GetComponent<Image>();
        slot.hover.sprite = markSprite;
        slot.hover.raycastTarget = false;
        slot.hover.enabled = false;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        var trt = (RectTransform)textGo.transform;
        trt.SetParent(tag, false);
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8f, 0f); trt.offsetMax = Vector2.zero; // 왼쪽이 비스듬히 잘린 판이라 숫자는 조금 오른쪽으로
        slot.text = textGo.GetComponent<TextMeshProUGUI>();
        if (_font != null) slot.text.font = _font;
        slot.text.fontSize = 20f;
        slot.text.enableWordWrapping = false;
        slot.text.fontStyle = FontStyles.Bold;
        slot.text.alignment = TextAlignmentOptions.Center;
        slot.text.color = new Color(0.96f, 0.95f, 0.92f);
        slot.text.raycastTarget = false;

        var hit = go.AddComponent<PileHit>();
        hit.owner = this; hit.slot = slot;
        return slot;
    }

    private void Update()
    {
        var state = BattleManager.Instance != null ? BattleManager.Instance.State : null;
        if (state == null) return;
        int draw = state.DrawPile.Count, discard = state.DiscardPile.Count, exhaust = state.ExhaustPile.Count;

        // 버린 더미가 통째로 뽑을 더미로 넘어갔으면 섞는 순간
        if (_lastDiscard > 0 && discard == 0 && draw > _lastDraw && _lastDraw >= 0) PlayShuffle(Mathf.Min(_lastDiscard, 5));

        if (draw != _lastDraw) { Apply(_draw, draw, _lastDraw); _lastDraw = draw; }
        if (discard != _lastDiscard) { Apply(_discard, discard, _lastDiscard); _lastDiscard = discard; }
        if (exhaust != _lastExhaust)
        {
            _exhaust.rect.gameObject.SetActive(exhaust > 0); // 소멸 더미는 한 장이라도 있을 때만
            Apply(_exhaust, exhaust, _lastExhaust); _lastExhaust = exhaust;
        }
    }

    private void Apply(Slot slot, int count, int before)
    {
        int level = count < slot.steps[0] ? 0 : count < slot.steps[1] ? 1 : count < slot.steps[2] ? 2 : 3;
        var sprite = slot.sprites[level];
        slot.image.sprite = sprite;
        slot.image.color = sprite != null ? Color.white : new Color(1f, 1f, 1f, 0f);
        slot.text.text = count.ToString();
        float dim = count == 0 ? 0.6f : 1f; // 빈 더미는 딱지를 조금 흐리게
        var c = slot.text.color; c.a = dim; slot.text.color = c;
        var t = slot.tag.color; t.a = slot.tag.sprite != null ? dim : 0.95f * dim; slot.tag.color = t;
        if (before >= 0 && count > before && slot.rect.gameObject.activeInHierarchy)
        {
            slot.rect.DOKill(true);
            slot.rect.DOPunchScale(Vector3.one * 0.08f, 0.18f, 4, 0.5f).SetUpdate(true).SetLink(slot.rect.gameObject);
        }
    }

    // 버린 더미에서 뽑을 더미로 카드 몇 장이 날아간다
    private void PlayShuffle(int cards)
    {
        var sprite = Resources.Load<Sprite>(Res + "Pile_FlyCard");
        if (sprite == null) return;
        Vector2 size = sprite.rect.size * 0.5f;
        Vector2 from = _discard.rect.anchoredPosition + _discard.rect.sizeDelta * 0.5f;
        Vector2 to = _draw.rect.anchoredPosition + _draw.rect.sizeDelta * 0.5f;
        for (int i = 0; i < cards; i++)
        {
            var go = new GameObject("FlyCard", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_root, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = from;
            rt.localEulerAngles = new Vector3(0f, 0f, Random.Range(-30f, 30f));
            var img = go.GetComponent<Image>();
            img.sprite = sprite; img.raycastTarget = false;
            float delay = i * 0.05f;
            DOTween.Sequence().SetUpdate(true).SetLink(go)
                .AppendInterval(delay)
                .Append(rt.DOAnchorPos(to + new Vector2(0f, 26f), 0.16f).SetEase(Ease.OutQuad))
                .Join(rt.DORotate(new Vector3(0f, 0f, Random.Range(-8f, 8f)), 0.16f))
                .Append(rt.DOAnchorPos(to, 0.1f).SetEase(Ease.InQuad))
                .Join(img.DOFade(0f, 0.1f))
                .OnComplete(() => Destroy(go));
        }
    }

    private void Hover(Slot slot, bool on)
    {
        slot.hover.enabled = on && slot.hover.sprite != null;
        if (StatusTooltipView.Instance == null) return;
        if (on) StatusTooltipView.Instance.ShowNear(slot.rect, null, slot.title, slot.body, placeRight: true);
        else StatusTooltipView.Instance.Hide();
    }

    private void Click(Slot slot)
    {
        var state = BattleManager.Instance != null ? BattleManager.Instance.State : null;
        if (state == null || CardListView.Instance == null || CardListView.Instance.IsOpen) return;
        List<CardData> cards = slot == _draw ? state.DrawPile : slot == _discard ? state.DiscardPile : state.ExhaustPile;
        // 뽑을 더미는 순서를 알려 주지 않는다 — 이름순으로 보여 준다
        var shown = slot == _draw ? cards.Where(c => c != null).OrderBy(c => c.CardName, System.StringComparer.Ordinal).ToList() : cards.ToList();
        Hover(slot, false);
        CardListView.Instance.OpenAsViewer($"{slot.title} ({shown.Count})", shown);
    }

    private class Slot
    {
        public RectTransform rect;
        public Image image, tag, hover;
        public TextMeshProUGUI text;
        public Sprite[] sprites;
        public int[] steps;
        public string title, body;
    }

    private class PileHit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public PileHudView owner;
        public Slot slot;
        public void OnPointerEnter(PointerEventData e) => owner.Hover(slot, true);
        public void OnPointerExit(PointerEventData e) => owner.Hover(slot, false);
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) owner.Click(slot); }
        private void OnDisable() { if (owner != null) owner.Hover(slot, false); }
    }
}

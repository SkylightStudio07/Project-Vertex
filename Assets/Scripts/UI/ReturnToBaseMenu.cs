using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using K = CompanionSkillUIKit;

// 훈련 · 런 도중에 기지로 돌아가는 메뉴. ESC 또는 왼쪽 위 "귀환" 버튼 → 확인 창 → RunClearView.Retreat.
// 훈련은 바로 기지로, 실전은 패배와 같이 정산(의뢰 · 탈린 · 플레이 기록)한 뒤 결과 화면을 거친다.
// RunClearView가 있는 씬(런 씬)에서만 만들어진다. UI는 코드로 만든다 (1920×1080 기준).
public class ReturnToBaseMenu : MonoBehaviour
{
    private RunClearView _result;
    private GameObject _panel, _chip;
    private TextMeshProUGUI _body;

    public static ReturnToBaseMenu Create(RunClearView result, TMP_FontAsset font)
    {
        var go = new GameObject("ReturnToBaseMenu", typeof(RectTransform));
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900; // 전투 UI · 결과 화면 위, 씬 전환 막(1000) 아래
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        var menu = go.AddComponent<ReturnToBaseMenu>();
        menu._result = result;
        menu.Build(font != null ? font : TMP_Settings.defaultFontAsset);
        return menu;
    }

    private void Build(TMP_FontAsset font)
    {
        // 왼쪽 위 작은 버튼
        var chip = K.Pic(transform, "ReturnChip", null, 14f, 14f, 104f, 34f);
        chip.color = new Color(K.Ink.r, K.Ink.g, K.Ink.b, 0.88f);
        chip.raycastTarget = true;
        var chipText = K.Text(chip.transform, "Label", font, 0, 0, 104f, 34f, 15, K.Paper, TextAlignmentOptions.Center, FontStyles.Bold);
        chipText.text = "ESC  귀환";
        chip.gameObject.AddComponent<Button>().onClick.AddListener(Open);
        _chip = chip.gameObject;

        // 확인 창
        var root = K.Group("Panel", transform);
        _panel = root.gameObject;
        var dim = K.Pic(root, "Dim", null, 0, 0, 0, 0);
        dim.rectTransform.anchorMin = Vector2.zero; dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.offsetMin = Vector2.zero; dim.rectTransform.offsetMax = Vector2.zero;
        dim.color = new Color(0f, 0f, 0f, 0.62f);
        dim.raycastTarget = true; // 뒤쪽 입력을 막는다

        const float w = 600f, h = 270f;
        var box = K.Group("Box", root, stretch: false);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(w, h);
        box.anchoredPosition = Vector2.zero;
        K.Pic(box, "Back", null, 0, 0, w, h).color = K.Ink;
        K.Pic(box, "Line", null, 0, 0, w, 3f).color = K.Paper;
        var title = K.Text(box, "Title", font, 40f, 34f, w - 80f, 44f, 32, K.Paper, TextAlignmentOptions.Left, FontStyles.Bold);
        title.text = "기지로 귀환";
        _body = K.Text(box, "Body", font, 40f, 92f, w - 80f, 80f, 20, K.Muted, TextAlignmentOptions.TopLeft);
        _body.textWrappingMode = TextWrappingModes.Normal;

        MakeButton(box, font, "계속하기", 40f, h - 78f, 250f, K.Paper, K.Ink, Close);
        MakeButton(box, font, "귀환한다", w - 290f, h - 78f, 250f, new Color(0.2f, 0.215f, 0.235f, 1f), K.Paper, Confirm);
        _panel.SetActive(false);
    }

    private static void MakeButton(Transform parent, TMP_FontAsset font, string label, float x, float y, float w, Color back, Color text, UnityEngine.Events.UnityAction onClick)
    {
        var img = K.Pic(parent, "Button_" + label, null, x, y, w, 48f);
        img.color = back;
        img.raycastTarget = true;
        K.Text(img.transform, "Label", font, 0, 0, w, 48f, 20, text, TextAlignmentOptions.Center, FontStyles.Bold).text = label;
        img.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
    }

    private bool Blocked => _result == null || _result.IsOpen || SceneTransition.IsTransitioning;

    private void Update()
    {
        if (_chip.activeSelf == Blocked) _chip.SetActive(!Blocked);
        if (Blocked) { if (_panel.activeSelf) _panel.SetActive(false); return; }
        if (Keyboard.current != null && Keyboard.current[Key.Escape].wasPressedThisFrame)
        {
            if (_panel.activeSelf) Close(); else Open();
        }
    }

    private void Open()
    {
        if (Blocked) return;
        _body.text = TrainingSession.IsActive
            ? "훈련을 끝내고 기지로 돌아갑니다."
            : "작전을 중단하고 기지로 돌아갑니다.\n이번 작전의 진행은 사라지고, 패배와 같이 정산됩니다.";
        _panel.SetActive(true);
    }

    private void Close() => _panel.SetActive(false);

    private void Confirm()
    {
        _panel.SetActive(false);
        if (_result != null) _result.Retreat();
    }
}

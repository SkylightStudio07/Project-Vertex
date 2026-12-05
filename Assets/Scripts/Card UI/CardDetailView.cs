using System;
using System.Runtime.Serialization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 카드 상세 UI.
// 카드 우클릭 시 띄워지는 뷰와 확인 모드(제거/강화) 두 가지
public class CardDetailView : MonoBehaviour
{
    public static CardDetailView Instance { get; private set; }

    [SerializeField] private GameObject panel;
    [SerializeField] private CardView detailCardView;
    [SerializeField] private Button backdropButton; // 바깥 클릭 시 닫기

    [Header("확인 모드")]
    [SerializeField] private GameObject actionButtonGroup; // 확인/취소 버튼 묶음
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button cancelButton;
    [SerializeField] private TextMeshProUGUI confirmLabelText;

    [Header("강화 전/후 비교")]
    [Tooltip("강화 확인 모드에서만 켜진다. 누를 때마다 강화 전/후 카드를 번갈아 보여준다")]
    [SerializeField] private Button showUpgradeVersionButton;
    [SerializeField] private TextMeshProUGUI showUpgradeVersionLabel; // 비워두면 버튼 자식에서 찾는다

    [Tooltip("확인/취소 버튼을 v3 래스터 조각(Resources/UIButtons)으로 바꿔 입힌다. 판 크기에 곱하는 배율")]
    [SerializeField] private bool useV3Buttons = true;
    [SerializeField] private float v3ButtonScale = 0.8f;

    private bool isConfirmMode = false;
    private Action onConfirm;
    private Action onCancel;
    private TextMeshProUGUI confirmEyebrow; // v3 확정 버튼 영문 소제목 (REMOVE · UPGRADE …)

    // 강화 비교용. 둘 다 있을 때만 토글 버튼이 동작한다
    private CardData beforeUpgradeCard;
    private CardData afterUpgradeCard;
    private bool isShowingUpgraded;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        if (useV3Buttons)
        {
            confirmEyebrow = UIButtonSkinV3.Apply(confirmButton, confirmLabelText, UIButtonSkinV3.Kind.Primary, v3ButtonScale);
            UIButtonSkinV3.Apply(cancelButton, cancelButton != null ? cancelButton.GetComponentInChildren<TextMeshProUGUI>(true) : null,
                UIButtonSkinV3.Kind.Cancel, v3ButtonScale);
        }

        if (backdropButton != null) backdropButton.onClick.AddListener(HandleBackdropClicked);
        if(confirmButton != null) confirmButton.onClick.AddListener(Confirm);
        if(cancelButton != null) cancelButton.onClick.AddListener(Cancel);
        if (showUpgradeVersionButton != null)
        {
            showUpgradeVersionButton.onClick.AddListener(ToggleUpgradeVersion);
            if (showUpgradeVersionLabel == null)
                showUpgradeVersionLabel = showUpgradeVersionButton.GetComponentInChildren<TextMeshProUGUI>(true);
        }
        if (panel != null) panel.SetActive(false);
    }

    // 보기 전용 - 카드 상세 UI
    public void Show(CardData card)
    {
        if (!SetCard(card)) 
        { 
            Debug.LogWarning("CardDetailView.Show called with null card.");
            return;
        }

        isConfirmMode = false;
        onConfirm = null;
        onCancel = null;
        SetUpgradeCompare(null, null);
        if (actionButtonGroup != null) actionButtonGroup.SetActive(false);
    }

    // 확인 모드 - 확인 버튼 클릭 시 onConfirm 호출, 취소 버튼 클릭 시 onCancel 호출
    // 바깥 배경 클릭 시에도 여전히 취소 처리
    // beforeUpgrade를 넘기면(강화 확인) card를 강화 후 카드로 보고, 강화 전/후 토글 버튼을 켠다
    public void ShowWithConfirmation(CardData card, string confirmLabel, Action onConfirm, Action onCancel = null,
        CardData beforeUpgrade = null)
    {
        if (!SetCard(card)) return;

        isConfirmMode = true;
        this.onConfirm = onConfirm;
        this.onCancel = onCancel;
        SetUpgradeCompare(beforeUpgrade, beforeUpgrade != null ? card : null);

        if(actionButtonGroup != null) actionButtonGroup.SetActive(true);
        if (confirmLabelText != null) confirmLabelText.text = confirmLabel;
        if (confirmEyebrow != null) confirmEyebrow.text = UIButtonSkinV3.EnglishFor(confirmLabel);
    }

    public void Hide()
    {
        isConfirmMode = false;
        onConfirm = null;
        onCancel = null;
        SetUpgradeCompare(null, null);
        if (panel != null) panel.SetActive(false);
    }

    // 강화 전/후 비교 대상을 정한다. 처음에는 강화 후 카드를 보여준다
    private void SetUpgradeCompare(CardData before, CardData after)
    {
        beforeUpgradeCard = before;
        afterUpgradeCard = after;
        isShowingUpgraded = true;

        bool canCompare = before != null && after != null;
        if (showUpgradeVersionButton != null) showUpgradeVersionButton.gameObject.SetActive(canCompare);
        RefreshUpgradeVersionLabel();
    }

    // 토글 버튼: 지금 보이는 쪽의 반대 버전으로 카드를 다시 그린다.
    // CardView는 card.isUpgraded로 이름·코스트 색·설명(CardEvaluation.GetDescription)을 정하므로 카드만 바꿔 넘긴다
    private void ToggleUpgradeVersion()
    {
        if (beforeUpgradeCard == null || afterUpgradeCard == null) return;

        isShowingUpgraded = !isShowingUpgraded;
        detailCardView.SetCard(isShowingUpgraded ? afterUpgradeCard : beforeUpgradeCard);
        RefreshUpgradeVersionLabel();
    }

    // 버튼에는 누르면 보게 될 쪽을 적는다
    private void RefreshUpgradeVersionLabel()
    {
        if (showUpgradeVersionLabel != null)
            showUpgradeVersionLabel.text = isShowingUpgraded ? "강화 전 보기" : "강화 후 보기";
    }

    private void Confirm()
    {
        var callback = onConfirm;
        Hide();
        callback?.Invoke();
    }
    private void Cancel()
    {
        var callback = onCancel;
        Hide();
        callback?.Invoke();
    }
    // 확인 모드에서 바깥 클릭은 '취소'로 처리한다
    private void HandleBackdropClicked()
    {
        if (isConfirmMode) Cancel();
        else Hide();
    }

    private bool SetCard(CardData card)
    {
        if (card == null || panel == null) return false;

        detailCardView.SetCard(card);
        panel.SetActive(true);
        return true;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
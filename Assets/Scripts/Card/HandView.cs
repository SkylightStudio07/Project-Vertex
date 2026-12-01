// ============================================================
// filename   : HandView.cs
// description   : BattleManager.Hand 보고 그대로 CardView 인스턴스를 생성/갱신.
//             씬에 하나만 존재하는 손패 컨테이너 오브젝트에 부착.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 재장전 완료 시 손패 설명 갱신 구독 추가.
// 현재 BattleState의 OnAmmoReloaded를 구독하여 초탄·막탄 피해 보정이 재장전 직후 설명에 반영되도록 함.
// 전투 교체와 OnDestroy에서 기존 상태·재장전 구독을 해제하여 이전 전투의 알림이 남지 않도록 함.
// ============================================================

using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Serialization;

public class HandView : MonoBehaviour
{
    [FormerlySerializedAs("cardPrefab")]
    [SerializeField] private CardView _cardPrefab; // 카드 UI를 새로 만들 때 사용할 프리팹.
    [FormerlySerializedAs("cardContainer")]
    [SerializeField] private RectTransform _cardContainer; // 카드 UI들이 배치될 부모 RectTransform.
    // 부채꼴 배치 담당. 비워두면 카드가 부모의 기본 배치(레이아웃 그룹 등)를 그대로 따름.
    [FormerlySerializedAs("fanLayout")]
    [SerializeField] private HandFanLayout _fanLayout; // 손패 카드들의 최종 위치와 회전을 계산하는 레이아웃.

    [Header("Draw In Animation")]
    [FormerlySerializedAs("playDrawInAnimation")]
    [SerializeField] private bool _playDrawInAnimation = true; // 새 카드 진입 애니메이션 사용 여부.
    [FormerlySerializedAs("drawStartPoint")]
    [SerializeField] private RectTransform _drawStartPoint; // 새 카드들이 출발 대기할 UI 기준점.
    [FormerlySerializedAs("drawInDuration")]
    [SerializeField] private float _drawInDuration = 0.25f; // 카드 한 장이 손패 위치까지 이동하는 시간.
    [FormerlySerializedAs("drawInStaggerDelay")]
    [SerializeField] private float _drawInStaggerDelay = 0.04f; // 다음 카드 이동을 시작하기 전 대기 시간.
    [Tooltip("손패에 놓인 카드의 정렬 순서 시작값. 0이면 전투 배경 앞쪽 레이어(기본 캔버스 0번)와 겹쳐 맨 왼쪽 카드가 소품 밑에 깔린다")]
    [SerializeField] private int _restingSortingOrderBase = 6;
    [FormerlySerializedAs("drawInSortingOrderBase")]
    [SerializeField] private int _drawInSortingOrderBase = 200; // 드로우 중 카드가 손패 카드보다 앞에 보이도록 하는 기준 순서.

    [Header("Discard Out Animation")]
    [SerializeField] private bool _playDiscardOutAnimation = true; // 턴 종료 시 손패 퇴장 애니메이션 사용 여부.
    [SerializeField] private RectTransform _discardEndPoint; // 턴 종료 카드들이 도착할 UI 기준점.
    [SerializeField] private float _discardOutDuration = 0.25f; // 카드 한 장이 EndPoint까지 이동하는 시간.
    [SerializeField] private float _discardOutStaggerDelay = 0.04f; // 다음 카드 퇴장을 시작하기 전 대기 시간.
    [SerializeField] private int _discardOutSortingOrderBase = 200; // 퇴장 중 카드가 손패 카드보다 앞에 보이도록 하는 기준 순서.

    [Header("Exhaust Animation")]
    // 소멸 카드는 버린 카드 더미로 날아가지 않고 제자리에서 위로 뜨며 디졸브된다 (UIDissolve).
    [FormerlySerializedAs("exhaustNoise")]
    [SerializeField] private Texture _exhaustNoise; // 디졸브 노이즈 텍스처. 비우면 페이드로 대체.
    [FormerlySerializedAs("exhaustDuration")]
    [SerializeField] private float _exhaustDuration = 0.5f; // 소멸 연출 시간.

    [Header("Hover Spread")]
    // 카드를 호버하면 양옆 카드가 가로로 비켜나 커진 카드에 가려지지 않게 한다 (STS 방식).
    [SerializeField] private float _hoverSpreadNear = 80f; // 바로 옆 카드가 비켜나는 거리.
    [SerializeField] private float _hoverSpreadFar = 40f; // 그보다 먼 카드가 비켜나는 거리.
    [SerializeField] private float _hoverSpreadDuration = 0.15f;

    private readonly HashSet<CardData> _currentHandCards = new(); // 현재 BattleManager.Hand에 들어 있는 카드 참조 집합.
    private readonly List<CardView> _cardViews = new(); // 현재 화면에서 생존 중인 카드 UI 목록.
    public IReadOnlyList<CardView> CardViews => _cardViews; // 손패 카드 표시 (초탄·막탄 태그 등 AmmoBoundaryView가 읽는다)
    private readonly List<CardInteractionView> _layoutInteractionViews = new(); // 현재 손패 배치에 사용할 카드 상호작용 뷰 목록.
    private readonly List<CardInteractionView> _newInteractionViews = new(); // 이번 Refresh에서 새로 들어온 카드 뷰 재사용 목록.
    private readonly List<CardInteractionView> _discardInteractionViews = new(); // 턴 종료 시 퇴장할 카드 뷰 재사용 목록.
    private readonly List<CardView> _discardCardViews = new(); // 턴 종료 시 추적에서 제거할 카드 UI 재사용 목록.
    private readonly Dictionary<CardData, CardView> _cardViewByCard = new(); // CardData 참조로 현재 CardView를 찾기 위한 재사용 맵.
    private readonly Dictionary<CardData, CardInteractionView> _interactionViewByCard = new(); // CardData 참조로 현재 CardInteractionView를 찾기 위한 재사용 맵.
    private readonly HashSet<CardData> _discardPileCards = new(); // 현재 DiscardPile에 들어 있는 카드 참조 집합.
    private WaitForSeconds _drawInDurationWait; // 카드 한 장의 진입 완료 대기에 재사용할 대기 객체.
    private WaitForSeconds _drawInStaggerWait; // 카드별 순차 지연에 재사용할 대기 객체.
    private WaitForSeconds _discardOutStaggerWait; // 카드별 퇴장 지연에 재사용할 대기 객체.
    private Coroutine _drawInRoutine; // 현재 실행 중인 손패 진입 애니메이션 코루틴.
    private Coroutine _discardOutRoutine; // 현재 실행 중인 손패 퇴장 애니메이션 코루틴.

    // 순차 드로우 애니메이션에서 반복 사용할 대기 객체를 준비한다.
    private void Awake()
    {
        _drawInDurationWait = new WaitForSeconds(_drawInDuration);
        _drawInStaggerWait = new WaitForSeconds(_drawInStaggerDelay);
        _discardOutStaggerWait = new WaitForSeconds(_discardOutStaggerDelay);
    }

    private void Start()
    {
        BattleManager.Instance.OnHandChanged += Refresh;
        BattleManager.Instance.OnHandExitAnimationRequested += PlayHandExitAnimation;
        // 손패 선택 모드 진입/종료 시 대상 아닌 카드의 흐림 표시를 갱신한다
        HandCardSelector.OnSelectionModeChanged += Refresh;
        CardInteractionView.HoverChanged += ApplyHoverSpread;
        BattleManager.Instance.OnBattleStarted += WatchBattleState;
        WatchBattleState();
        Refresh();
    }

    // 힘·죄와 벌·민첩 등 플레이어 상태가 바뀌면 손패 설명의 보정 수치(색 표시 포함)를 다시 그린다.
    private StatusContainer _watchedStatuses;
    private BattleState _watchedBattleState;

    private void WatchBattleState()
    {
        if (_watchedStatuses != null) _watchedStatuses.OnChanged -= RefreshHandDescriptions;
        if (_watchedBattleState != null) _watchedBattleState.OnAmmoReloaded -= RefreshHandDescriptions;
        _watchedBattleState = BattleManager.Instance?.State;
        _watchedStatuses = _watchedBattleState?.Player?.Statuses;
        if (_watchedStatuses != null) _watchedStatuses.OnChanged += RefreshHandDescriptions;
        if (_watchedBattleState != null) _watchedBattleState.OnAmmoReloaded += RefreshHandDescriptions;
    }

    private void RefreshHandDescriptions()
    {
        foreach (var view in _cardViews)
            if (view != null) view.RefreshDescription();
    }

    // 호버된 카드를 기준으로 좌우 카드를 바깥쪽으로 밀고, 호버가 풀리면(null) 모두 제자리로 돌린다.
    private void ApplyHoverSpread(CardInteractionView hovered)
    {
        int hoveredIndex = hovered != null ? _layoutInteractionViews.IndexOf(hovered) : -1;
        for (int i = 0; i < _layoutInteractionViews.Count; i++)
        {
            var view = _layoutInteractionViews[i];
            if (view == null) continue;

            float dx = 0f;
            if (hoveredIndex >= 0 && i != hoveredIndex)
            {
                float distance = Mathf.Abs(i - hoveredIndex) == 1 ? _hoverSpreadNear : _hoverSpreadFar;
                dx = Mathf.Sign(view.RestingPosition.x - hovered.RestingPosition.x) * distance;
            }
            view.SetHoverShift(dx, _hoverSpreadDuration);
        }
    }

    private void OnDestroy()
    {
        if (BattleManager.Instance != null)
        {
            BattleManager.Instance.OnHandChanged -= Refresh;
            BattleManager.Instance.OnHandExitAnimationRequested -= PlayHandExitAnimation;
        }
        HandCardSelector.OnSelectionModeChanged -= Refresh;
        CardInteractionView.HoverChanged -= ApplyHoverSpread;
        if (BattleManager.Instance != null) BattleManager.Instance.OnBattleStarted -= WatchBattleState;
        if (_watchedStatuses != null) _watchedStatuses.OnChanged -= RefreshHandDescriptions;
        if (_watchedBattleState != null) _watchedBattleState.OnAmmoReloaded -= RefreshHandDescriptions;

        if (_drawInRoutine != null)
            StopCoroutine(_drawInRoutine);
        if (_discardOutRoutine != null)
            StopCoroutine(_discardOutRoutine);
    }

    // BattleManager의 손패 데이터를 기준으로 카드 UI를 다시 만들고 배치한다.
    private void Refresh()
    {
        if (_drawInRoutine != null)
        {
            StopCoroutine(_drawInRoutine);
            _drawInRoutine = null;
            CancelHandAnimations();
        }
        if (_discardOutRoutine != null)
        {
            StopCoroutine(_discardOutRoutine);
            _discardOutRoutine = null;
        }

        IReadOnlyList<CardData> hand = BattleManager.Instance.Hand;
        CacheCurrentHandCards(hand);
        CacheDiscardPileCards();
        RemoveMissingCardViews();
        _layoutInteractionViews.Clear();
        _newInteractionViews.Clear();

        for (int i = 0; i < hand.Count; i++)
        {
            CardData card = hand[i]; // 현재 손패 순서에서 표시할 카드 데이터.
            CardView view = GetOrCreateCardView(card); // 재사용하거나 새로 생성한 카드 UI.
            if (view == null) continue;

            view.SetCard(card);
            view.transform.SetSiblingIndex(i);
            ApplySelectionAlpha(view, card);

            if (!_interactionViewByCard.TryGetValue(card, out CardInteractionView interactionView)) continue;
            interactionView.SetRestingSortingOrder(_restingSortingOrderBase + i);
            interactionView.SetTargetingAnchor(_cardContainer);
            _layoutInteractionViews.Add(interactionView);
        }

        if (_playDrawInAnimation && _drawStartPoint != null &&
            _fanLayout != null && _newInteractionViews.Count > 0)
        {
            _drawInRoutine = StartCoroutine(
                PlayDrawInRoutine(_layoutInteractionViews, _newInteractionViews));
        }
        else if (_fanLayout != null)
        {
            _fanLayout.Arrange(_layoutInteractionViews);
        }
    }

    // 현재 손패에 없는 카드 UI만 퇴장 애니메이션 후 제거한다.
    private void RemoveMissingCardViews()
    {
        for (int i = _cardViews.Count - 1; i >= 0; i--)
        {
            CardView view = _cardViews[i]; // 현재 생존 카드 UI 목록에서 검사할 항목.
            if (view == null || view.Data == null)
            {
                _cardViews.RemoveAt(i);
                continue;
            }

            CardData card = view.Data; // 현재 카드 UI가 표시 중인 카드 데이터.
            if (_currentHandCards.Contains(card)) continue;

            RemoveCardViewTracking(card, view);
            PlayOrDestroyLeavingCardView(view, _discardOutSortingOrderBase);
        }
    }

    // 현재 손패에 들어 있는 카드 참조를 재사용 HashSet에 기록한다.
    private void CacheCurrentHandCards(IReadOnlyList<CardData> hand)
    {
        _currentHandCards.Clear();
        for (int i = 0; i < hand.Count; i++)
            if (hand[i] != null)
                _currentHandCards.Add(hand[i]);
    }

    // 현재 DiscardPile에 들어 있는 카드 참조를 재사용 HashSet에 기록한다.
    private void CacheDiscardPileCards()
    {
        _discardPileCards.Clear();
        IReadOnlyList<CardData> discardPile = BattleManager.Instance.State?.DiscardPile; // 버린 카드 더미의 현재 카드 목록.
        if (discardPile == null) return;

        for (int i = 0; i < discardPile.Count; i++)
            if (discardPile[i] != null)
                _discardPileCards.Add(discardPile[i]);
    }

    // 카드 데이터에 해당하는 기존 UI를 찾거나 없으면 새로 만든다.
    private CardView GetOrCreateCardView(CardData card)
    {
        if (card == null || _cardPrefab == null || _cardContainer == null) return null;
        if (_cardViewByCard.TryGetValue(card, out CardView existingView) && existingView != null)
            return existingView;

        CardView view = Instantiate(_cardPrefab, _cardContainer); // 새 손패 카드 UI 인스턴스.
        CardInteractionView interactionView = view.GetComponent<CardInteractionView>(); // 새 카드 UI의 상호작용 표현 컴포넌트.

        _cardViews.Add(view);
        _cardViewByCard[card] = view;
        if (interactionView != null)
        {
            _interactionViewByCard[card] = interactionView;
            _newInteractionViews.Add(interactionView);
        }

        return view;
    }

    // 선택 모드 상태에 따라 카드 UI의 투명도를 갱신한다.
    private void ApplySelectionAlpha(CardView view, CardData card)
    {
        bool shouldDim = HandCardSelector.IsSelecting && HandCardSelector.Instance != null &&
                         !HandCardSelector.Instance.IsSelectable(card); // 선택 불가능한 카드라 흐리게 표시해야 하는지 저장한다.
        CanvasGroup group = view.GetComponent<CanvasGroup>(); // 카드 투명도를 제어할 CanvasGroup 컴포넌트.

        if (shouldDim)
        {
            if (group == null) group = view.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0.4f;
        }
        else if (group != null)
        {
            group.alpha = 1f;
        }
    }

    // 현재 손패에서 빠진 카드 UI 추적 정보를 제거한다.
    private void RemoveCardViewTracking(CardData card, CardView view)
    {
        _cardViews.Remove(view);
        if (card == null) return;

        _cardViewByCard.Remove(card);
        _interactionViewByCard.Remove(card);
    }

    // 카드 UI를 EndPoint까지 이동시킨 뒤 제거하거나, 애니메이션 없이 즉시 제거한다.
    private void PlayOrDestroyLeavingCardView(CardView view, int sortingOrder)
    {
        if (view == null) return;
        if (IsExhausted(view.Data))
        {
            PlayExhaust(view);
            return;
        }
        if (!_discardPileCards.Contains(view.Data) || !_playDiscardOutAnimation || _discardEndPoint == null ||
            !view.TryGetComponent(out CardInteractionView interactionView))
        {
            Destroy(view.gameObject);
            return;
        }

        Vector2 endPosition = GetDiscardEndPosition(); // 퇴장 카드가 도착할 cardContainer 기준 좌표.
        interactionView.PlayDiscardOut(endPosition, _discardOutDuration, sortingOrder, DestroyDiscardedCardView);
    }

    // 턴 종료 시 현재 손패에서 빠져나간 카드 UI를 EndPoint까지 이동시킨다.
    private float PlayHandExitAnimation()
    {
        if (!_playDiscardOutAnimation || _discardEndPoint == null || BattleManager.Instance == null)
            return 0f;

        if (_drawInRoutine != null)
        {
            StopCoroutine(_drawInRoutine);
            _drawInRoutine = null;
            CancelHandAnimations();
        }

        if (_discardOutRoutine != null)
        {
            StopCoroutine(_discardOutRoutine);
            _discardOutRoutine = null;
        }

        CacheCurrentHandCards(BattleManager.Instance.Hand);
        CacheDiscardPileCards();
        _discardInteractionViews.Clear();
        _discardCardViews.Clear();

        for (int i = 0; i < _cardViews.Count; i++)
        {
            CardView view = _cardViews[i]; // 턴 종료 직전 화면에 살아 있는 카드 UI.
            if (view == null || view.Data == null)
                continue;

            CardData card = view.Data; // 현재 카드 UI가 표시 중인 카드 데이터.
            if (_currentHandCards.Contains(card)) continue;

            if (_discardPileCards.Contains(card) &&
                _interactionViewByCard.TryGetValue(card, out CardInteractionView interactionView))
            {
                _discardInteractionViews.Add(interactionView);
            }
            else if (IsExhausted(card))
            {
                PlayExhaust(view); // 턴 종료 시 소멸(휘발성 등)
            }
            else
            {
                Destroy(view.gameObject);
            }
            _discardCardViews.Add(view);
        }

        if (_discardCardViews.Count == 0)
            return 0f;

        for (int i = 0; i < _discardCardViews.Count; i++)
        {
            CardView view = _discardCardViews[i]; // 퇴장 대상으로 확정되어 추적에서 제거할 카드 UI.
            RemoveCardViewTracking(view.Data, view);
        }

        if (_discardInteractionViews.Count == 0)
            return 0f;

        _discardOutRoutine = StartCoroutine(PlayDiscardOutRoutine(_discardInteractionViews));
        return GetSequentialAnimationDuration(_discardInteractionViews.Count, _discardOutDuration, _discardOutStaggerDelay);
    }

    // 퇴장 대상 카드들을 현재 위치에서 EndPoint까지 순서대로 이동시킨다.
    private IEnumerator PlayDiscardOutRoutine(IReadOnlyList<CardInteractionView> cards)
    {
        Vector2 endPosition = GetDiscardEndPosition(); // 퇴장 카드들이 도착할 cardContainer 기준 좌표.

        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i] != null)
            {
                int sortingOrder = _discardOutSortingOrderBase + cards.Count - i; // 먼저 나가는 카드가 앞에 보이도록 계산한 임시 순서.
                cards[i].PlayDiscardOut(endPosition, _discardOutDuration, sortingOrder, DestroyDiscardedCardView);
            }

            if (_discardOutStaggerDelay > 0f)
                yield return _discardOutStaggerWait;
        }

        _discardOutRoutine = null;
    }

    private static bool IsExhausted(CardData card)
    {
        var exhaustPile = BattleManager.Instance != null ? BattleManager.Instance.State?.ExhaustPile : null;
        return card != null && exhaustPile != null && exhaustPile.Contains(card);
    }

    // 소멸 카드는 손패 컨테이너 밖으로 빼서 제자리에서 디졸브한 뒤 제거한다.
    private void PlayExhaust(CardView view)
    {
        GameObject go = view.gameObject; // 소멸 연출이 끝나면 제거할 카드 UI.
        foreach (var handler in go.GetComponents<CardHandler>()) handler.enabled = false; // 더 이상 드래그·호버 안 받게
        go.transform.SetParent(_cardContainer.parent != null ? _cardContainer.parent : transform, true);

        UIDissolve.Out(go, _exhaustNoise, _exhaustDuration, UIDissolve.DefaultEdge)
                  .Join(go.transform.DOBlendableLocalMoveBy(new Vector3(0f, 40f, 0f), _exhaustDuration))
                  .OnComplete(() => Destroy(go));
    }

    // 퇴장 애니메이션이 끝난 카드 UI만 제거한다.
    private void DestroyDiscardedCardView(CardInteractionView interactionView)
    {
        if (interactionView == null) return;
        Destroy(interactionView.gameObject);
    }

    // 카드 수와 순차 지연을 기준으로 전체 애니메이션 예상 시간을 계산한다.
    private float GetSequentialAnimationDuration(int count, float duration, float staggerDelay)
    {
        if (count <= 0) return 0f;
        return Mathf.Max(0f, duration) + Mathf.Max(0f, staggerDelay) * (count - 1);
    }

    // 중단된 드로우에 참여하던 카드들의 이동 상태와 입력 잠금을 정리한다.
    private void CancelHandAnimations()
    {
        for (int i = 0; i < _layoutInteractionViews.Count; i++)
        {
            if (_layoutInteractionViews[i] != null)
                _layoutInteractionViews[i].CancelHandAnimation();
        }
    }

    // 새 카드가 들어올 때마다 현재 카드 전체를 다음 패 개수의 자세로 재배치한다.
    private IEnumerator PlayDrawInRoutine(
        IReadOnlyList<CardInteractionView> allCards,
        IReadOnlyList<CardInteractionView> newCards)
    {
        Vector2 startPosition = GetDrawStartPosition(); // 진입 카드들이 대기할 cardContainer 기준 좌표.
        int existingCount = allCards.Count - newCards.Count; // 이번 드로우 전에 이미 표시 중이던 카드 수.

        for (int i = 0; i < allCards.Count; i++)
        {
            if (allCards[i] != null)
                allCards[i].SetHandAnimationLocked(true);
        }

        for (int i = 0; i < newCards.Count; i++)
        {
            if (newCards[i] == null) continue;

            int sortingOrder = _drawInSortingOrderBase + newCards.Count - i; // 먼저 나오는 카드가 앞에 보이도록 계산한 임시 순서.
            newCards[i].PrepareDrawIn(startPosition, sortingOrder);
        }

        for (int newIndex = 0; newIndex < newCards.Count; newIndex++)
        {
            int activeCount = existingCount + newIndex + 1; // 현재 화면에 표시할 손패 수.
            CardInteractionView incomingCard = newCards[newIndex]; // 이번 단계에서 새로 들어오는 카드.

            for (int cardIndex = 0; cardIndex < activeCount; cardIndex++)
            {
                CardInteractionView card = allCards[cardIndex]; // 이번 단계에서 재배치할 카드.
                if (card == null) continue;

                HandFanLayout.HandPose pose =
                    _fanLayout.GetPose(cardIndex, activeCount); // 현재 패 개수와 순서에 대응하는 목표 자세.

                if (card == incomingCard)
                {
                    int sortingOrder =
                        _drawInSortingOrderBase + newCards.Count - newIndex; // 진입 중인 카드의 임시 표시 순서.
                    card.SetRestingPose(pose.Position, pose.RotationZ);
                    card.PrepareDrawIn(startPosition, sortingOrder);
                    card.PlayPreparedDrawIn(_drawInDuration);
                }
                else
                {
                    card.PlayLayoutTransition(pose.Position, pose.RotationZ, _drawInDuration);
                }
            }

            if (_drawInDuration > 0f)
                yield return _drawInDurationWait;

            if (_drawInStaggerDelay > 0f)
                yield return _drawInStaggerWait;
        }

        for (int i = 0; i < allCards.Count; i++)
        {
            if (allCards[i] != null)
                allCards[i].SetHandAnimationLocked(false);
        }

        _drawInRoutine = null;
    }

    // drawStartPoint의 화면 위치를 cardContainer의 anchoredPosition 좌표로 변환한다.
    private Vector2 GetDrawStartPosition()
    {
        Vector3 worldPosition = _drawStartPoint.TransformPoint(_drawStartPoint.rect.center); // drawStartPoint 중심의 월드 좌표.
        Vector2 localPosition = _cardContainer.InverseTransformPoint(worldPosition); // cardContainer 기준 로컬 좌표.
        return localPosition - _cardContainer.rect.center;
    }

    // discardEndPoint의 화면 위치를 cardContainer의 anchoredPosition 좌표로 변환한다.
    private Vector2 GetDiscardEndPosition()
    {
        Vector3 worldPosition = _discardEndPoint.TransformPoint(_discardEndPoint.rect.center); // discardEndPoint 중심의 월드 좌표.
        Vector2 localPosition = _cardContainer.InverseTransformPoint(worldPosition); // cardContainer 기준 로컬 좌표.
        return localPosition - _cardContainer.rect.center;
    }
}

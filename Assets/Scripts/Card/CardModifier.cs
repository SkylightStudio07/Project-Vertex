// ============================================================
// filename   : CardModifier.cs
// 작성자    : Bai Kyungmin
// 작성일    : 2026-11-30
// description   : 상태가 제공하는 카드 사용 방식·효과 대상·피해 배율 변경 규칙의 기반 클래스.
// ============================================================
// 업데이트 로그
// ------------------------------------------------------------
// 2026-12-01 | 배경민 | 카드 변경 규칙의 공통 확장 지점 추가.
// ModifyUseMode·ModifyTargetMode·DamageMultiplier를 재정의해 새 상태를 추가할 수 있도록 구성.
// 기본 구현은 원래 값을 반환하며, 공통 평가 코드에 상태 종류별 조건문을 추가하지 않도록 함.
// ============================================================

// 상태가 카드에 제공하는 변경 규칙. 생성 시 값을 확정하며 상태의 수명을 참조하지 않는다.
public abstract class CardModifier
{
    public virtual int Priority => 0;
    public virtual CardData.CardUseMode ModifyUseMode(CardData.CardUseMode current) => current;
    public virtual EffectTargetMode ModifyTargetMode(EffectTargetMode current) => current;
    public virtual float DamageMultiplier => 1f;
}

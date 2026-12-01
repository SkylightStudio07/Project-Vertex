using System.Collections.Generic;
using UnityEditor;

// 무기 하나에 아직 빠진 것을 찾는다. 무기 인스펙터 맨 위(WeaponDataEditor)와 테스트(WeaponCatalogTests)가 같이 쓴다.
// 새 검사는 여기에 한 줄 더하면 두 곳에 함께 나온다.
public static class WeaponValidation
{
    public const string PlayerCharPath = "Assets/Data/Player/PlayerChar.asset";

    // 비어 있으면 바로 쓸 수 있는 무기다
    public static List<string> Problems(WeaponData w)
    {
        var problems = new List<string>();
        if (w == null) { problems.Add("무기 에셋이 없음"); return problems; }

        if (!WeaponCatalog.Contains(w))
            problems.Add($"카탈로그에 없음 — 에셋을 {WeaponCatalogSync.WeaponFolder}에 두거나 Tools > Vertex > 무기 카탈로그 동기화");

        // 전투 규칙
        if (string.IsNullOrEmpty(w.WeaponName)) problems.Add("이름 없음");
        if (w.MaxAmmo <= 0) problems.Add("최대 탄약 0");
        if (w.ShootingCard == null) problems.Add("사격 카드 없음 (장착할 수 없는 무기)");
        else if (w.ShootingCard.GetAmmoCost(false) > w.MaxAmmo) problems.Add("사격 카드 탄약 비용이 탄창보다 큼");

        // 조정간: 연사 카드와 전환 카드는 짝으로 있어야 한다
        if (w.HasFireSelector)
        {
            if (w.FireSelectorCard == null) problems.Add("연사 카드는 있는데 조정간 카드가 없음 (전환할 방법이 없음)");
            else if (!BattleState.IsFireSelectorCard(w.FireSelectorCard)) problems.Add("조정간 카드에 ToggleFireModeEffect가 없음");
            if (w.BurstShootingCard.GetAmmoCost(false) > w.MaxAmmo) problems.Add("연사 카드 탄약 비용이 탄창보다 큼");
        }
        else if (w.FireSelectorCard != null) problems.Add("조정간 카드는 있는데 연사 카드가 없음");

        // 로비 표시
        if (w.ShowInLobby)
        {
            if (w.LobbyArtLight == null) problems.Add("로비 표시가 켜져 있는데 밝은 로비 그림이 없음");
            if (w.LobbyArtDark == null) problems.Add("로비 표시가 켜져 있는데 먹색 로비 그림이 없음");
        }

        // 캐릭터 그림 (캐릭터 쪽 에셋에 있다)
        var player = AssetDatabase.LoadAssetAtPath<PlayerCharData>(PlayerCharPath);
        if (player == null) problems.Add($"{PlayerCharPath}를 찾을 수 없음");
        else
        {
            var set = player.weaponVisuals.Find(v => v != null && v.weapon == w);
            if (set == null) problems.Add("PlayerChar.asset > weaponVisuals에 이 무기가 없음 (기본 그림으로 조용히 대체됨)");
            else
            {
                bool idle = set.standingSprite != null || (set.idleFrames != null && set.idleFrames.Length > 0);
                bool attack = (set.attackFrames != null && set.attackFrames.Length > 0)
                              || (set.attackClips != null && set.attackClips.Length > 0)
                              || (set.attackSequence != null && set.attackSequence.Length > 0);
                if (!idle) problems.Add("PlayerChar.asset > weaponVisuals: 대기 그림 없음");
                if (!attack) problems.Add("PlayerChar.asset > weaponVisuals: 공격 그림 없음");
            }
        }
        return problems;
    }
}

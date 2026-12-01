using UnityEditor;

// 무기 인스펙터 맨 위에 "아직 채워야 할 것"을 보여 준다 (WeaponValidation).
// 새 무기를 만들면 이 목록이 빌 때까지 채우면 된다.
[CustomEditor(typeof(WeaponData))]
public class WeaponDataEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var problems = WeaponValidation.Problems((WeaponData)target);
        if (problems.Count == 0)
            EditorGUILayout.HelpBox("빠진 것 없음. 바로 쓸 수 있는 무기입니다.", MessageType.Info);
        else
            EditorGUILayout.HelpBox("채워야 할 것:\n• " + string.Join("\n• ", problems), MessageType.Warning);
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }
}

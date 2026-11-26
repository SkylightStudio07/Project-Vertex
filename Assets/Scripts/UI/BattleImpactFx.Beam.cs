using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// BattleImpactFx 중 관통 빔 (레일건).
//   - 사격 순간 총구에서 화면 오른쪽 끝까지 빔을 긋는다. 빔 몸통은 가로 띠 한 장을 늘려 그리고, 프레임 사이를 겹쳐 넘긴다
//   - 빔에 맞은 적 몸통에는 관통 폭발 연속 프레임을 순서대로 재생한다
// 그림: Resources/BattleFx/Beam/<종류>/ (띠, 이름 순서 = 시간 순서), Resources/BattleFx/HitImpact/<종류>/ (관통 폭발)
// 원본: ArtDirection/BattleFxMockup/RailgunBeam. 검정 바탕 그림이라 가산 재질(impactAdditiveMaterial)이 있어야 한다.
public partial class BattleImpactFx
{
    [Header("관통 빔")]
    [Tooltip("빔 띠의 화면 높이 (1920×1080 기준 px). 빛 번짐까지 포함한 띠 전체 높이다")]
    [SerializeField] private float beamHeight = 190f;
    [Tooltip("빔 낱장 하나를 보여주는 시간 (초). 다음 장과 겹쳐 넘어간다")]
    [SerializeField] private float beamFrameTime = 0.055f;
    [Tooltip("번개 줄기가 흐르는 속도 (띠 길이 대비, 초당)")]
    [SerializeField] private float beamScroll = 1.4f;
    [Tooltip("총구에서 이만큼 앞에서 빔이 시작한다 (px). 총구 플라스마는 캐릭터 시트에 그려져 있다")]
    [SerializeField] private float beamStartOffset = 10f;
    [Tooltip("관통 폭발 한 변의 화면 크기 (px)")]
    [SerializeField] private float pierceSize = 540f;
    [SerializeField] private float pierceFrameTime = 0.05f;

    private readonly Dictionary<string, Texture2D[]> _beamTextures = new();
    private float _beamY;          // 마지막 빔의 높이 (_root 기준). 관통 폭발을 같은 높이에 놓는다
    private float _beamTime = -10f;

    private Texture2D[] BeamTextures(string kind)
    {
        if (!_beamTextures.TryGetValue(kind, out var textures))
        {
            textures = Resources.LoadAll<Texture2D>("BattleFx/Beam/" + kind);
            System.Array.Sort(textures, (a, b) => string.CompareOrdinal(a.name, b.name));
            _beamTextures[kind] = textures;
        }
        return textures;
    }

    // 총구 섬광이 터지는 순간 (MuzzleFlashOverlay). 방금 쏜 총에 빔이 등록돼 있으면 긋는다
    private void HandlePlayerShot(Vector3 worldMuzzle)
    {
        if (!isActiveAndEnabled || impactAdditiveMaterial == null) return;
        var shot = ShotImpact();
        if (shot == null || string.IsNullOrEmpty(shot.beamKind)) return;
        var textures = BeamTextures(shot.beamKind);
        if (textures.Length == 0) return;
        Vector2 start = _root.InverseTransformPoint(worldMuzzle);
        _beamY = start.y;
        _beamTime = Time.unscaledTime;
        StartCoroutine(PlayBeam(textures, start + new Vector2(beamStartOffset, 0f)));
    }

    private RawImage NewBeamLayer(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var raw = go.GetComponent<RawImage>();
        raw.raycastTarget = false;
        raw.material = impactAdditiveMaterial;
        return raw;
    }

    // 히트스톱(timeScale) 중에도 흐르도록 실제 시간으로 돌린다
    private IEnumerator PlayBeam(Texture2D[] frames, Vector2 start)
    {
        float length = _root.rect.xMax - start.x + 60f;
        if (length <= 0f) yield break;

        var go = new GameObject("PierceBeam", typeof(RectTransform));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(length, beamHeight);
        rt.anchoredPosition = start;

        var a = NewBeamLayer(rt, "A");
        var b = NewBeamLayer(rt, "B");
        // 띠의 가로세로 비를 지켜 늘린다 (늘어난 만큼 무늬가 반복된다)
        float aspect = frames[0].height > 0 ? (float)frames[0].width / frames[0].height : 8f;
        float uvWidth = length / (beamHeight * aspect);
        float scroll = Random.value;

        for (int i = 0; i < frames.Length; i++)
        {
            a.texture = frames[i];
            bool hasNext = i + 1 < frames.Length;
            b.texture = hasNext ? frames[i + 1] : frames[i];
            float t = 0f;
            while (t < beamFrameTime)
            {
                float p = Mathf.Clamp01(t / beamFrameTime);
                scroll -= beamScroll * Time.unscaledDeltaTime;
                // 서로 다른 속도로 흘려 두 장의 번개 무늬가 겹치지 않게 한다
                a.uvRect = new Rect(scroll, 0f, uvWidth, 1f);
                b.uvRect = new Rect(scroll * 1.15f + 0.37f, 0f, uvWidth, 1f);
                a.color = new Color(1f, 1f, 1f, 1f - p);
                b.color = new Color(1f, 1f, 1f, hasNext ? p : 0f);
                yield return null;
                t += Time.unscaledDeltaTime;
            }
        }
        Destroy(go);
    }

    // 관통 폭발: 낱장을 이름 순서대로 겹쳐 넘기며 재생한다. 맞은 지점은 그림의 가로 40% · 세로 50%
    private void SpawnPierce(EnemyView view, Sprite[] sprites, float scale)
    {
        var frames = (Sprite[])sprites.Clone();
        System.Array.Sort(frames, (x, y) => string.CompareOrdinal(x.name, y.name));
        Vector2 at = LocalPoint(view.SpriteRect);
        if (Time.unscaledTime - _beamTime < shotWindow) at.y = _beamY; // 빔이 지나간 높이에 맞춘다
        StartCoroutine(PlayPierce(frames, at, pierceSize * Mathf.Max(0.1f, scale)));
    }

    private Image NewPierceLayer(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        image.material = impactAdditiveMaterial;
        return image;
    }

    private IEnumerator PlayPierce(Sprite[] frames, Vector2 at, float size)
    {
        var go = new GameObject("PierceBurst", typeof(RectTransform));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.4f, 0.5f);
        rt.sizeDelta = Vector2.one * size;
        rt.anchoredPosition = at;

        var a = NewPierceLayer(rt, "A");
        var b = NewPierceLayer(rt, "B");
        for (int i = 0; i < frames.Length; i++)
        {
            a.sprite = frames[i];
            bool hasNext = i + 1 < frames.Length;
            b.sprite = hasNext ? frames[i + 1] : frames[i];
            float t = 0f;
            while (t < pierceFrameTime)
            {
                float p = Mathf.Clamp01(t / pierceFrameTime);
                a.color = new Color(1f, 1f, 1f, 1f - p);
                b.color = new Color(1f, 1f, 1f, hasNext ? p : 0f);
                yield return null;
                t += Time.unscaledDeltaTime;
            }
        }
        Destroy(go);
    }
}

using UnityEditor;
using UnityEngine;

// 캐릭터 스프라이트 시트를 임포트할 때, 압축 직전에 빈 영역의 숨은 색을 비운다.
//
// 왜 필요한가: alphaIsTransparency가 켜져 있으면 유니티가 투명 영역 전체에 스프라이트 색을 번지게 채운다.
// BC7은 그 색을 맞추느라 알파를 정확히 0으로 저장하지 못해, 빈 영역에 알파 1~4짜리 밝은 선 · 점 무늬가 남는다.
// (어두운 배경 위의 밝은 캐릭터에서 눈에 보인다.) 윤곽 근처 2픽셀만 색을 남기고 나머지를 (0,0,0,0)으로 만들면
// 블록 전체가 같은 값이 되어 알파가 정확히 0으로 저장된다.
public class CharacterSheetAlphaCleaner : AssetPostprocessor
{
    private const string Root = "Assets/Art/Characters/";
    private const int KeepRadius = 2;   // 윤곽 바깥으로 색을 남겨 둘 거리. 바이리니어 필터가 읽는 범위.

    public override uint GetVersion() => 1;

    private void OnPostprocessTexture(Texture2D texture)
    {
        if (!assetPath.StartsWith(Root)) return;
        var importer = (TextureImporter)assetImporter;
        if (importer.textureType != TextureImporterType.Sprite) return;
        if (importer.textureCompression == TextureImporterCompression.Uncompressed) return;
        if (!importer.DoesSourceTextureHaveAlpha()) return;

        int w = texture.width, h = texture.height;
        var pixels = texture.GetPixels32();
        var keep = new bool[pixels.Length];
        var row = new bool[pixels.Length];

        // 가로로 KeepRadius만큼 넓힌 뒤 세로로 넓힌다 (정사각형 팽창).
        for (int y = 0; y < h; y++)
        {
            int o = y * w, last = int.MinValue / 2;
            for (int x = 0; x < w; x++) { if (pixels[o + x].a != 0) last = x; row[o + x] = x - last <= KeepRadius; }
            last = int.MaxValue / 2;
            for (int x = w - 1; x >= 0; x--) { if (pixels[o + x].a != 0) last = x; if (last - x <= KeepRadius) row[o + x] = true; }
        }
        for (int x = 0; x < w; x++)
        {
            int last = int.MinValue / 2;
            for (int y = 0; y < h; y++) { int i = y * w + x; if (row[i]) last = y; keep[i] = y - last <= KeepRadius; }
            last = int.MaxValue / 2;
            for (int y = h - 1; y >= 0; y--) { int i = y * w + x; if (row[i]) last = y; if (last - y <= KeepRadius) keep[i] = true; }
        }

        bool changed = false;
        var clear = new Color32(0, 0, 0, 0);
        for (int i = 0; i < pixels.Length; i++)
        {
            if (keep[i]) continue;
            var p = pixels[i];
            if (p.r == 0 && p.g == 0 && p.b == 0) continue;
            pixels[i] = clear;
            changed = true;
        }
        if (!changed) return;

        texture.SetPixels32(pixels);
        texture.Apply(texture.mipmapCount > 1);
    }
}

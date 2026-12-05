using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Night backdrop for everything outside Brawler.unity's arena (the street art covers x -10..10, y -6..6).
// Normal play never shows it (the camera is clamped to the arena); the boss intro's rooftop shot does.
//  Backdrop_Sky       unlit: sky gradient with red city haze, stars, moon, far skyline with tiny windows
//  Backdrop_Buildings lit:   the next block's rooftops and facades, so they dim with the scene
//  Backdrop_Glow      unlit: lit windows, antenna beacons
// Re-runnable: Backdrop.All()
public static class Backdrop
{
    const string Dir = "Assets/Sprites/Stage";
    const int PPU = 32;
    // World rectangle covered: x -14..16, y -7..12.
    const float X0 = -14f, Y0 = -7f, WU = 30f, HU = 19f;
    static readonly int W = (int)(WU * PPU), H = (int)(HU * PPU);

    static float WX(int px) => X0 + (px + 0.5f) / PPU;
    static float WY(int py) => Y0 + (py + 0.5f) / PPU;
    static int PX(float wx) => Mathf.RoundToInt((wx - X0) * PPU);
    static int PY(float wy) => Mathf.RoundToInt((wy - Y0) * PPU);

    static uint Hash(int x, int y, int s = 0) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041); h = (h ^ (h >> 13)) * 1274126177; return h ^ (h >> 16); } }
    static float Rand(int x, int y, int s = 0) => (Hash(x, y, s) & 0xFFFFFF) / (float)0x1000000;
    static Color32 C(int r, int g, int b, int a = 255) => new((byte)r, (byte)g, (byte)b, (byte)a);
    static Color32 Add(Color32 c, int d) => C(Mathf.Clamp(c.r + d, 0, 255), Mathf.Clamp(c.g + d, 0, 255), Mathf.Clamp(c.b + d, 0, 255), c.a);
    static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));

    // The next block, left to right: (left, right, roof height, base colour, roof prop, base height).
    // They stand on the far side of the street, so their walls start at the street art's top edge (y 6).
    // Gaps: the cross-street runs on north between -3.25 and 1.45; behind the statue (3.6..7.4) only the corner
    // building's rear parapet and the distant skyline, so the gargoyle reads against the sky and moon.
    const float StreetTop = 6f;
    static readonly (float l, float r, float top, Color32 col, string prop)[] Near =
    {
        (-14f, -9f, 8.6f, C(58, 40, 46), "tank"), (-9f, -6.2f, 7.4f, C(52, 50, 60), ""), (-6.2f, -3.25f, 8.0f, C(66, 46, 42), "ac"),
        (1.45f, 3.6f, 6.9f, C(62, 42, 44), "antenna"),
        (7.4f, 9.6f, 6.8f, C(64, 48, 46), "ac"), (9.6f, 13f, 7.35f, C(56, 42, 50), "tank"), (13f, 16f, 8.2f, C(60, 52, 58), ""),
    };
    // The cross-street (StreetStage: CrossLeft -3.2 .. CrossRight 0.95 in the street frame, tilted 0.04).
    const float Tilt = 0.04f, CrossL = -3.2f, CrossR = 0.95f, GapL = -3.25f, GapR = 1.45f, StreetEnd = 6.85f;
    // The corner building's flat roof ends at the street art's top edge; its rear parapet closes it off.
    const float RoofL = 1f + 275f / 140f, RoofR = 10.2f, ParapetH = 0.16f;
    static readonly Vector2 Moon = new(5.4f, 6.86f);   // just above the statue's head in the boss intro's rooftop shot
    const float MoonR = 0.42f;

    public static string All()
    {
        var sky = new Color32[W * H]; var bld = new Color32[W * H]; var glow = new Color32[W * H];
        PaintSky(sky);
        PaintCrossStreet(bld, glow);
        PaintNear(bld, glow);
        PaintParapet(bld);
        Write("Backdrop_Sky", sky); Write("Backdrop_Buildings", bld); Write("Backdrop_Glow", glow);
        return Scene();
    }

    static void PaintSky(Color32[] o)
    {
        Color32 top = C(12, 10, 26), mid = C(30, 18, 40), haze = C(58, 24, 40);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float wy = WY(y), t = Mathf.InverseLerp(6f, 10.5f, wy);
            var c = t < 0.35f ? Mix(haze, mid, t / 0.35f) : Mix(mid, top, (t - 0.35f) / 0.65f);
            if ((x + y) % 2 == 0 && t > 0.2f && t < 0.5f && Rand(x, y, 9) < 0.5f) c = Add(c, -3);   // dithered band
            float r = Rand(x, y, 1);
            if (wy > 6.9f && r < 0.0035f) c = r < 0.001f ? C(225, 215, 235) : C(130, 120, 160);       // stars
            o[y * W + x] = c;
        }
        // Moon: halo, disc lit from the upper left, a few craters.
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            var d = new Vector2(WX(x), WY(y)) - Moon; float dist = d.magnitude;
            int i = y * W + x;
            if (dist < MoonR * 2.6f && dist >= MoonR) o[i] = Mix(o[i], C(120, 90, 110), 0.35f * (1f - (dist - MoonR) / (MoonR * 1.6f)));
            if (dist >= MoonR) continue;
            float shade = Vector2.Dot(d / MoonR, new Vector2(0.6f, -0.55f));
            var c = Mix(C(238, 228, 206), C(170, 150, 150), Mathf.Clamp01(shade * 0.9f + 0.2f));
            foreach (var (cx, cy, cr) in new[] { (-0.12f, 0.1f, 0.1f), (0.15f, -0.08f, 0.08f), (0.02f, -0.22f, 0.06f), (0.2f, 0.18f, 0.05f) })
                if ((d - new Vector2(cx, cy)).magnitude < cr) c = Add(c, -26);
            if (dist > MoonR - 1.2f / PPU) c = Add(c, -18);
            o[i] = c;
        }
        // Far skyline: flat silhouettes in front of the haze, a scatter of dim windows, antennas with red beacons.
        Color32 far = C(30, 20, 36), farEdge = C(40, 26, 44);
        int px = 0, seg = 0;
        while (px < W)
        {
            int w = 14 + (int)(Rand(seg, 0, 3) * 50);
            float farTop = 6.55f + Rand(seg, 1, 3) * 1.15f;
            float segL = WX(px), segR = WX(px + w);
            if (segR > Moon.x - MoonR * 1.6f && segL < Moon.x + MoonR * 1.6f) farTop = Mathf.Min(farTop, Moon.y - MoonR - 0.05f);   // keep the moon clear
            int ty = PY(farTop);
            for (int x = px; x < Mathf.Min(W, px + w); x++)
                for (int y = 0; y <= ty; y++)
                {
                    var c = y == ty ? farEdge : far;
                    if (y < ty - 3 && (x - px) % 4 == 2 && y % 5 == 1 && Rand(x, y, 4) < 0.12f) c = C(110, 70, 52);
                    o[y * W + x] = c;
                }
            if (Rand(seg, 2, 3) < 0.3f)
            {
                int ax = px + w / 2, h = 8 + (int)(Rand(seg, 3, 3) * 10);
                for (int y = ty; y < ty + h; y++) o[y * W + ax] = far;
                o[(ty + h) * W + ax] = C(200, 40, 40);
            }
            px += w; seg++;
        }
    }

    static void PaintNear(Color32[] o, Color32[] g)
    {
        var black = C(14, 10, 16);
        for (int b = 0; b < Near.Length; b++)
        {
            var (l, r, top, col, prop) = Near[b];
            int x0 = PX(l), x1 = Mathf.Min(W, PX(r)), ty = PY(top);
            for (int x = x0; x < x1; x++) for (int y = 0; y <= ty + 1; y++)
            {
                int lx = x - x0, fromTop = ty - y;
                Color32 c;
                float wyy = WY(y);
                if (y == ty + 1) c = black;                                         // roofline outline
                else if (WX(x) < 10f && wyy < StreetTop + 0.05f) c = C(20, 14, 20);   // contact shadow where the wall meets the pavement
                else if (WX(x) < 10f && wyy < StreetTop + 0.2f) c = wyy > StreetTop + 0.17f ? Add(col, 10) : Add(col, -24);   // plinth with a ledge
                else if (fromTop < 3) c = fromTop == 0 ? Add(col, 30) : Add(col, 14);  // parapet cap
                else
                {
                    c = col;
                    bool row = y % 4 == 0, joint = (lx + (y / 4 % 2) * 4) % 8 == 0;
                    if (row || joint) c = Add(c, -9);                                // brick courses
                    c = Add(c, (int)(Rand(x, y, b) * 6) - 3);
                    if (lx == 0 || x == x1 - 1) c = Add(col, -22);                   // corner between buildings
                }
                o[y * W + x] = c;
            }
            // Windows on a grid hanging from the roof.
            for (int wy = ty - 12; wy > 0; wy -= 16)
                for (int wx = x0 + 5; wx + 5 < x1 - 3; wx += 12)
                {
                    if (WX(wx) < 10f && wy - 8 <= PY(StreetTop + 0.3f)) continue;   // over the street: no windows at pavement level
                    float roll = Rand(wx, wy, 7 + b);
                    Color32 lit = roll < 0.18f ? C(255, 196, 120) : roll < 0.26f ? C(232, 72, 56) : roll < 0.3f ? C(130, 160, 235) : C(0, 0, 0, 0);
                    for (int y = wy - 7; y < wy; y++) for (int x = wx; x < wx + 5; x++)
                    {
                        int i = y * W + x; if (y < 0) continue;
                        bool frame = y == wy - 7 || x == wx || x == wx + 4;
                        o[i] = frame ? Add(col, -26) : C(24, 20, 30);
                        if (lit.a > 0 && !frame) g[i] = y >= wy - 3 ? Add(lit, -40) : lit;   // lower half dimmer: a curtain/sill
                    }
                    for (int x = wx - 1; x < wx + 6; x++) if (wy - 8 >= 0) o[(wy - 8) * W + x] = Add(col, 18);   // sill
                }
            // Roof props.
            int mx = (x0 + x1) / 2;
            if (prop == "tank")
            {
                for (int y = ty + 2; y < ty + 20; y++) for (int x = mx - 9; x <= mx + 9; x++)
                {
                    bool legs = y < ty + 7 && (x == mx - 7 || x == mx + 7 || x == mx);
                    bool body = y >= ty + 7 && y < ty + 18 && x > mx - 9 && x < mx + 9;
                    bool cap = y >= ty + 18 && Mathf.Abs(x - mx) < 9 - (y - ty - 18) * 3;
                    if (legs) o[y * W + x] = C(30, 22, 26);
                    else if (body) o[y * W + x] = (y - ty) % 3 == 0 ? C(52, 38, 34) : C(70, 50, 42);
                    else if (cap) o[y * W + x] = C(44, 32, 30);
                }
            }
            else if (prop == "ac")
                for (int y = ty + 2; y < ty + 9; y++) for (int x = mx + 4; x < mx + 16; x++)
                    o[y * W + x] = y == ty + 8 ? C(92, 88, 100) : (x - mx) % 3 == 0 ? C(44, 42, 52) : C(66, 64, 76);
            else if (prop == "antenna")
            {
                int ax = x0 + 10;
                for (int y = ty + 2; y < ty + 30; y++) o[y * W + ax] = C(36, 30, 40);
                for (int k = 0; k < 3; k++) for (int x = ax - 4 + k; x <= ax + 4 - k; x++) o[(ty + 14 + k * 6) * W + x] = C(36, 30, 40);
                g[(ty + 30) * W + ax] = C(255, 60, 50);
            }
        }
    }

    // The cross-street running on north into the distance: it narrows and darkens toward a building closing its far end.
    static void PaintCrossStreet(Color32[] o, Color32[] g)
    {
        Color32 asphalt = C(37, 32, 41), slab = C(58, 43, 48), kerb = C(122, 96, 90), dark = C(16, 12, 18), white = C(150, 140, 136);
        int x0 = PX(GapL), x1 = PX(GapR), yTop = PY(StreetEnd);
        for (int y = PY(StreetTop - 0.3f); y < yTop; y++)
        {
            float wy = WY(y), t = Mathf.Clamp01((wy - StreetTop) / (StreetEnd - StreetTop)), squeeze = 1f - 0.45f * t;
            float shift = Tilt * wy;   // the street frame is tilted
            float mid = (CrossL + CrossR) * 0.5f + shift, half = (CrossR - CrossL) * 0.5f * squeeze;
            float walk = 0.42f * squeeze;
            for (int x = x0; x < x1; x++)
            {
                float wx = WX(x), dx = Mathf.Abs(wx - mid);
                Color32 c;
                if (dx < half - 1.5f / PPU)
                {
                    c = Add(asphalt, (int)(Rand(x, y, 40) * 6) - 3);
                    bool dash = Mathf.Repeat((wy - StreetTop) / squeeze, 0.5f) < 0.28f;
                    if (dx < 0.05f * squeeze && dash) c = white;                     // the centre line, continued
                }
                else if (dx < half) c = kerb;
                else if (dx < half + walk)
                {
                    c = Add(slab, (int)(Rand(x, y, 41) * 8) - 4);
                    if (y % 6 == 0 || (x + (y / 6 % 2) * 5) % 10 == 0) c = Add(c, -12);
                }
                else c = C(28, 20, 26);                                              // the far-side base band, as in the street art
                o[y * W + x] = Mix(c, dark, t * 0.75f);                              // distance haze
            }
        }
        // The building closing off the far end: lower contrast and darker, so it reads as further away.
        Color32 far = C(40, 32, 44);
        int top = PY(8.3f);
        for (int y = yTop; y <= top + 1; y++) for (int x = x0; x < x1; x++)
        {
            Color32 c = y == top + 1 ? C(14, 10, 16) : y >= top - 2 ? Add(far, 12) : y < yTop + 2 ? C(18, 13, 20) : Add(far, (y % 4 == 0) ? -6 : 0);
            o[y * W + x] = c;
        }
        for (int wy = top - 10; wy - 6 > yTop + 3; wy -= 12)
            for (int wx = x0 + 4; wx + 4 < x1 - 2; wx += 9)
                for (int y = wy - 5; y < wy; y++) for (int x = wx; x < wx + 3; x++)
                {
                    o[y * W + x] = C(22, 18, 28);
                    float roll = Rand(wx, wy, 77);
                    if (roll < 0.25f) g[y * W + x] = roll < 0.18f ? C(200, 150, 96) : C(180, 60, 50);   // dimmer: further away
                }
        // Sidewalk corners: the near buildings' side walls step back from the gap.
        for (int y = PY(StreetTop); y < yTop; y++)
        {
            float t = Mathf.Clamp01((WY(y) - StreetTop) / (StreetEnd - StreetTop));
            int inset = Mathf.RoundToInt(t * 0.55f * PPU);
            for (int k = 0; k < inset; k++)
            {
                if (x0 + k < W) o[y * W + x0 + k] = Mix(C(46, 34, 40), C(16, 12, 18), t * 0.6f);
                if (x1 - 1 - k >= 0) o[y * W + x1 - 1 - k] = Mix(C(40, 30, 38), C(16, 12, 18), t * 0.6f);
            }
        }
    }

    // The corner building's rear parapet along the top of its roof, in front of whatever stands behind.
    static void PaintParapet(Color32[] o)
    {
        int x0 = PX(RoofL), x1 = Mathf.Min(W, PX(RoofR)), y0 = PY(StreetTop - 0.3f), y1 = PY(StreetTop + ParapetH);
        for (int y = y0; y <= y1 + 1; y++) for (int x = x0; x < x1; x++)
        {
            Color32 c = y == y1 + 1 ? C(14, 10, 16) : y >= y1 - 1 ? C(104, 82, 82) : Add(C(72, 56, 60), (int)(Rand(x, y, 50) * 6) - 3);
            if (y < PY(StreetTop) + 1) c = C(24, 18, 24);   // its shadow on the roof
            o[y * W + x] = c;
        }
    }

    static void Write(string name, Color32[] topUp)
    {
        string path = $"{Dir}/{name}.png";
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false); t.SetPixels32(topUp);   // already bottom-up
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = PPU;
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Center; s.spriteMeshType = SpriteMeshType.FullRect; imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed; imp.maxTextureSize = 2048;
        imp.SaveAndReimport();
    }

    static string Scene()
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.path.EndsWith("Brawler.unity")) return "open Brawler.unity first";
        var arena = scene.GetRootGameObjects().First(go => go.name == "Arena").transform;
        for (Transform t; (t = arena.Find("Backdrop")) != null;) Object.DestroyImmediate(t.gameObject);
        var root = new GameObject("Backdrop").transform;
        root.SetParent(arena, false);
        root.position = new Vector3(X0 + WU / 2f, Y0 + HU / 2f, 0f);
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Sprite-Unlit-Default t:Material").First()));
        foreach (var (name, order, lit) in new[] { ("Backdrop_Sky", -1300, false), ("Backdrop_Buildings", -1200, true), ("Backdrop_Glow", -1100, false) })
        {
            var r = new GameObject(name.Replace("Backdrop_", "")).AddComponent<SpriteRenderer>();
            r.transform.SetParent(root, false);
            r.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Dir}/{name}.png");
            r.sortingOrder = order;   // all behind the street (-1000)
            if (!lit) r.sharedMaterial = unlit;
        }
        root.SetSiblingIndex(0);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"backdrop {W}x{H}px covering x {X0}..{X0 + WU}, y {Y0}..{Y0 + HU}; scene saved";
    }
}

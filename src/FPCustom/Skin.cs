using System;
using System.Collections.Generic;
using FPModOption;
using UnityEngine;

namespace FPCustom
{
    // 無料モデルの部品に、その銃自身の材質（テクスチャ・凹凸・金属感・色）を貼って、銃と同じ仕上げに見せる。
    //   ・材質は銃の描画物の材質を複製する（シェーダー・ノーマル・マスクもそのまま）
    //   ・部品の UV は箱の投影（各面の向きで 2 軸を選ぶ）で作り直し、銃のテクスチャの「無地の金属」の窓に収める
    //     （窓：縮小したテクスチャで、銃の主な色に近く、模様の境目が少なく、木などの色の付いていない所を探す）
    public static class Skin
    {
        public enum Role { Body, Barrel, Grip }

        // 部品の見た目の 1 辺（m）を窓の 1 辺に合わせる。これより大きい部品は窓の中で縮める
        const float WindowMeters = 0.12f;
        // テクスチャの画素を普通の配列に一度だけ写す（IL2CPP の配列を 1 画素ずつ読むと非常に遅く、ボット戦で数秒固まっていた）
        static Color[] Px(Texture2D t) { var a = t.GetPixels(); var r = new Color[a.Length]; a.AsSpan().CopyTo(r); return r; }
        static Color32[] Px32(Texture2D t) { var a = t.GetPixels32(); var r = new Color32[a.Length]; a.AsSpan().CopyTo(r); return r; }
        public static readonly Dictionary<string, double> ProfMs = new();
        static void P(string k, System.Diagnostics.Stopwatch s) { ProfMs[k] = (ProfMs.TryGetValue(k, out var a) ? a : 0) + s.Elapsed.TotalMilliseconds; }
        public static string ProfDump() { var s = string.Join(" ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(ProfMs, kv => kv.Value >= 5), kv => $"{kv.Key} {kv.Value:0}")); ProfMs.Clear(); return s; }
        const int Probe = 128, Win = 14;   // 縮小したテクスチャの大きさ・窓の大きさ（画素）

        static readonly Dictionary<(IntPtr, int), Vector4> _window = new();   // （テクスチャ, 窓の大きさ）→ 窓 (x0, y0, w, h)（UV）
        // 覚えておく目印は Unity の固有番号（起動中ずっと同じで、使い回されない）。
        //   前はメモリの番地：ゲームは使っていない入れ物を片付けて番地を使い回すので、長く遊ぶと別の絵の色を取り違えた（MOE ストックがクリーム色に光った。2027-01-01 ユーザー指摘）
        public static bool OldKeysForTest;
        static IntPtr K(UnityEngine.Object o) => OldKeysForTest ? o.Pointer : (IntPtr)o.GetInstanceID();
        public static void PoisonForTest(Transform gun) { foreach (var q in gun.GetComponentsInChildren<Renderer>(true)) if (q.sharedMaterial is { } m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") is Texture x) { Window(x); _greyFrac[K(x)] = 0f; } }
        public static void ForgetForTest() { _window.Clear(); _greyFrac.Clear(); _domColor.Clear(); _patches.Clear(); _patchMean.Clear(); _stripe.Clear(); _woodWindow.Clear(); _matched.Clear(); _finish.Clear(); _owned.Clear(); _gunGloss.Clear(); _mats.Clear(); _tinted.Clear(); }
        static readonly Dictionary<IntPtr, float> _greyFrac = new();
        static readonly Dictionary<IntPtr, Color> _domColor = new();      // テクスチャ → 主な色（sRGB。木・色付きの所を除いた灰色・黒の中央）      // テクスチャ → 色の付いていない（金属・黒の樹脂の）画素の割合
        static readonly Dictionary<string, Material> _mats = new();        // 材質の複製（元の材質＋窓＋大きさ）
        static readonly Dictionary<IntPtr, Mesh> _boxMeshes = new();       // 元のメッシュ → 箱の投影の UV のメッシュ

        // part の描画物（keepSubs のサブメッシュはそのまま）に銃の材質を貼る。gun：武器の実体の根元
        public static void Apply(GameObject part, Transform gun, Role role, params int[] keepSubs)
        {
            if (part == null || gun == null) return;
            try
            {
                var src = Source(gun, role, Lab.MeshBounds(part.transform, gun));
                if (src == null) { Main.Log($"[skin] no source material on {gun.name}"); return; }
                ApplyFrom(part, gun, src, role, keepSubs);
            }
            catch (Exception e) { Main.Log($"[skin] failed on {part.name}: {e.Message}"); }
        }

        // part の描画物に src の材質（の無地の窓）を貼る。銃の色に関係なく同じ仕上げにしたい部品用
        public static void ApplyFrom(GameObject part, Transform gun, Material src, Role role, params int[] keepSubs)
        {
            if (part == null || gun == null || src == null) return;
            try
            {
                foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                    var box = BoxMesh(mf.sharedMesh);
                    mf.sharedMesh = box;
                    float size = Mathf.Max(box.bounds.size.x, box.bounds.size.y, box.bounds.size.z) * MaxScale(mr.transform, gun);
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (Array.IndexOf(keepSubs, i) < 0) mats[i] = Skinned(src, size, MaxScale(mr.transform, gun), role);
                    mr.sharedMaterials = mats;
                }
            }
            catch (Exception e) { Main.Log($"[skin] failed on {part.name}: {e.Message}"); }
        }

        // アタッチメントの材質（ゲームのハンドガン用レーザーサイト）。銃の色に関係なく、ほかの部品と同じ灰色の金属の仕上げ
        static Material _partMat;
        public static Material PartMaterial()
        {
            if (_partMat != null) return _partMat;
            var d = LaserLab.Pistol;
            var root = Tracker.ItemById(d.WeaponId)?.Weapon?.transform.Find(d.Path);
            if (root == null) { Main.Log("[skin] part material: laser not found"); return null; }
            float best = 0f;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null || !m.HasProperty("_BaseMap") || m.GetTexture("_BaseMap") == null) continue;
                var b = r.bounds.size; float size = b.x + b.y + b.z;
                if (size > best) { best = size; _partMat = m; }
            }
            Main.Log($"[skin] part material: '{_partMat?.name}'");
            return _partMat;
        }

        // 足した部品（ストック・ハンドガード・レール）：ほかのアタッチメント（レーザーサイト）と同じ質感。見つからなければ銃の材質
        public static void ApplyPart(GameObject part, Transform gun, Role role, params int[] keepSubs)
        {
            if (Own(part, gun, metal: PartMaterial())) return;
            if (PartMaterial() is { } pm) ApplyTiled(part, gun, pm, role, keepSubs);
            else Apply(part, gun, role, keepSubs);
        }

        // ほかのアタッチメントと同じ質感で貼る：src のテクスチャ（色・凹凸・つや・陰）から、汚れの付いた無地の所（PatchWin）を切り出し、
        //   実物と同じくらいの細かさ（1 枚 PatchMeters）で繰り返す（折り返しで継ぎ目を目立たせない）。つやは src のまま
        //   （窓を部品全体に引き伸ばすと細かい汚れ・凹凸が消えて、のっぺりした樹脂のように見える）
        const int PatchWin = 12, PatchPx = 256;
        const float PatchMeters = 0.03f;
        // 模様 1 枚の大きさ（m）。広い平らな面（樹脂のストック）は、細かい繰り返しが目立つので大きくして貼る。使ったら PatchMeters に戻す
        public static float TileMeters = PatchMeters;
        public static void ApplyPartWide(GameObject part, Transform gun, Role role, float meters, params int[] keepSubs)
        {
            TileMeters = meters;
            try { ApplyPart(part, gun, role, keepSubs); } finally { TileMeters = PatchMeters; }
        }
        // レーザーサイトのテクスチャで切り出す所（UV）：傷・汚れだけの無地の黒い金属の面（枠・文字・色の付いた所を避けて選んだ）
        static readonly Vector4 PartPatch = new(0.40f, 0.46f, 0.085f, 0.085f);
        static readonly string[] PatchMaps = { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap" };
        static readonly Dictionary<(IntPtr, int), Texture2D> _patches = new();
        static readonly Dictionary<string, Material> _tiled = new();

        public static void ApplyTiled(GameObject part, Transform gun, Material src, Role role, params int[] keepSubs)
        {
            if (part == null || gun == null || src == null) return;
            try
            {
                foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                    mf.sharedMesh = BoxMesh(mf.sharedMesh);
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (Array.IndexOf(keepSubs, i) < 0) mats[i] = Tiled(src, MaxScale(mr.transform, gun), role);
                    mr.sharedMaterials = mats;
                }
            }
            catch (Exception e) { Main.Log($"[skin] tiled failed on {part.name}: {e.Message}"); }
        }

        static Material Tiled(Material src, float scale, Role role)
        {
            float uvPerUnit = scale / TileMeters;   // メッシュの 1 単位 = 実物の scale m
            string key = $"{K(src)}_{uvPerUnit:F2}_{role}";
            if (_tiled.TryGetValue(key, out var m) && m != null) return m;
            var baseTex = src.GetTexture("_BaseMap") ?? src.GetTexture("_MainTex");
            if (baseTex == null) return src;
            var w = src == _partMat ? PartPatch : Window(baseTex, PatchWin);
            m = new Material(src) { name = Mount.Prefix + "tiled_" + src.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            foreach (var p in PatchMaps)
            {
                if (!m.HasProperty(p) || m.GetTexture(p) is not Texture t) continue;
                bool colour = p == "_BaseMap" || p == "_MainTex";
                m.SetTexture(p, Patch(t, w, !colour));
                m.SetTextureScale(p, new Vector2(uvPerUnit, uvPerUnit));
                m.SetTextureOffset(p, Vector2.zero);
            }
            // ゴムの当て板（Grip）はつやを抑えて少し暗く
            if (role == Role.Grip)
            {
                foreach (var p in new[] { "_Smoothness", "_GlossMapScale", "_Glossiness" }) if (m.HasProperty(p)) m.SetFloat(p, m.GetFloat(p) * 0.5f);
                foreach (var p in new[] { "_Metallic" }) if (m.HasProperty(p)) m.SetFloat(p, 0f);
                foreach (var p in new[] { "_BaseColor", "_Color" })
                    if (m.HasProperty(p)) { var c = m.GetColor(p); m.SetColor(p, new Color(c.r * 0.8f, c.g * 0.8f, c.b * 0.8f, c.a)); }
            }
            Main.Log($"[skin] tiled from '{src.name}' ({baseTex.name}) patch=({w.x:F3},{w.y:F3},{w.z:F3}) uv/unit={uvPerUnit:F1} {role}");
            return _tiled[key] = m;
        }

        // テクスチャの窓 w の所を切り出した、繰り返し用のテクスチャ（折り返し・ミップ付き）。linear：凹凸・つや・陰のマップ（色の変換をしない）
        static readonly Dictionary<IntPtr, Color> _patchMean = new();

        // ほかのアタッチメントと同じ質感・つや（ApplyPart）のまま、色合いだけ target（sRGB の平均の色）に合わせる
        public static void ApplyPartTint(GameObject part, Transform gun, Role role, Color target)
        {
            if (Own(part, gun, tint: target)) return;
            ApplyPart(part, gun, role);
            try
            {
                foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null || !m.HasProperty("_BaseMap") || m.GetTexture("_BaseMap") is not Texture tex || !_patchMean.TryGetValue(K(tex), out var mean)) continue;
                        string key = $"tint_{K(m)}_{target}";
                        if (!_mats.TryGetValue(key, out var tm) || tm == null)
                        {
                            tm = new Material(m) { name = m.name + "_tint", hideFlags = HideFlags.DontUnloadUnusedAsset };
                            var bc = m.GetColor("_BaseColor");
                            static float F(float t, float a) => Mathf.LinearToGammaSpace(Mathf.GammaToLinearSpace(t) / Mathf.Max(0.004f, Mathf.GammaToLinearSpace(a)));
                            var k = new Color(F(target.r, mean.r), F(target.g, mean.g), F(target.b, mean.b));
                            tm.SetColor("_BaseColor", new Color(bc.r * k.r, bc.g * k.g, bc.b * k.b, bc.a));
                            _mats[key] = tm;
                            Main.Log($"[skin] tint {m.name}: patch mean {mean} -> {target} (x{k})");
                        }
                        mats[i] = tm;
                    }
                    mr.sharedMaterials = mats;
                }
            }
            catch (Exception e) { Main.Log($"[skin] tint failed on {part.name}: {e.Message}"); }
        }

        static Texture2D Patch(Texture src, Vector4 w, bool linear)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return PatchInner(src, w, linear); } finally { P("Patch", sw); }
        }
        static Texture2D PatchInner(Texture src, Vector4 w, bool linear)
        {
            if (_patches.TryGetValue((K(src), PatchWin), out var t) && t != null) return t;
            var rt = RenderTexture.GetTemporary(PatchPx, PatchPx, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt, new Vector2(w.z, w.w), new Vector2(w.x, w.y));
            var prev = RenderTexture.active; RenderTexture.active = rt;
            t = new Texture2D(PatchPx, PatchPx, TextureFormat.RGBA32, true, linear) { name = Mount.Prefix + "patch_" + src.name };
            t.ReadPixels(new Rect(0, 0, PatchPx, PatchPx), 0, 0);
            Despeckle(t);
            _stripe[K(src)] = Anisotropy(t);
            if (!linear)
            {
                // 色の平均（sRGB）。色合いを合わせる部品（ワイヤーストック）用
                var px = Px32(t); double r = 0, g = 0, b = 0;
                foreach (var c in px) { r += c.r; g += c.g; b += c.b; }
                _patchMean[K(t)] = new Color((float)(r / px.Length / 255.0), (float)(g / px.Length / 255.0), (float)(b / px.Length / 255.0));
            }
            t.Apply(true, true);
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            t.wrapMode = TextureWrapMode.Mirror; t.filterMode = FilterMode.Trilinear; t.anisoLevel = 4;
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _patches[(K(src), PatchWin)] = t;
        }

        // 筋の強さ：横向きと縦向きの隣の画素との差の比（1 = 向きなし。リブ・溝の筋の模様は大きい）
        static readonly Dictionary<IntPtr, float> _stripe = new();
        static float Anisotropy(Texture2D t)
        {
            int W = t.width, H = t.height; var px = Px(t);
            var lum = new float[px.Length]; for (int i = 0; i < px.Length; i++) { var c = px[i]; lum[i] = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; }
            double dx = 0, dy = 0;
            for (int y = 0; y < H - 1; y++) for (int x = 0; x < W - 1; x++)
            {
                float v = lum[y * W + x];
                dx += Math.Abs(lum[y * W + x + 1] - v); dy += Math.Abs(lum[(y + 1) * W + x] - v);
            }
            return (float)(Math.Max(dx, dy) / Math.Max(1e-6, Math.Min(dx, dy)));
        }
        // 材質の繰り返し用の切れ端が筋の模様か（ストックの元にしない）
        public const float StripeMax = 1.5f;
        public static float Stripiness(Material m)
        {
            var tex = m?.GetTexture("_BaseMap"); if (tex == null) return 1f;
            if (!_stripe.TryGetValue(K(tex), out var a)) { Patch(tex, Window(tex, PatchWin), false); a = _stripe.TryGetValue(K(tex), out var b) ? b : 1f; }
            return a;
        }

        // 繰り返すと目立つ点（ねじ穴・傷・汚れの粒）を消す：周り（半径 R）の平均からの差が大きい画素を、差 1.5σ までに抑える
        public static int DespeckledForTest;
        static void Despeckle(Texture2D t)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { DespeckleInner(t); } finally { P("Despeckle", sw); }
        }
        // ※ Unity の Color の演算・Mathf は IL2CPP の関数呼び出しになり非常に遅いので、ここでは float と System.Math だけで計算する
        static void DespeckleInner(Texture2D t)
        {
            const int R = 12;
            int W = t.width, H = t.height, N = W * H;
            var px = Px(t);
            var c = new float[4][]; for (int ch = 0; ch < 4; ch++) c[ch] = new float[N];
            for (int i = 0; i < N; i++) { var p = px[i]; c[0][i] = p.r; c[1][i] = p.g; c[2][i] = p.b; c[3][i] = p.a; }
            var mean = new float[4][];
            float inv = 1f / (2 * R + 1);
            for (int ch = 0; ch < 4; ch++)
            {
                var a = c[ch]; var tmp = new float[N]; var m = mean[ch] = new float[N];
                for (int y = 0; y < H; y++)
                {
                    float s = 0f;
                    for (int k = -R; k <= R; k++) s += a[y * W + ((k % W) + W) % W];
                    for (int x = 0; x < W; x++) { tmp[y * W + x] = s * inv; s += a[y * W + (x + R + 1) % W] - a[y * W + ((x - R) % W + W) % W]; }
                }
                for (int x = 0; x < W; x++)
                {
                    float s = 0f;
                    for (int k = -R; k <= R; k++) s += tmp[(((k % H) + H) % H) * W + x];
                    for (int y = 0; y < H; y++) { m[y * W + x] = s * inv; s += tmp[((y + R + 1) % H) * W + x] - tmp[(((y - R) % H + H) % H) * W + x]; }
                }
            }
            float D(int i) { double s = 0; for (int ch = 0; ch < 4; ch++) { double d = c[ch][i] - mean[ch][i]; s += d * d; } return (float)Math.Sqrt(s); }
            double v = 0; for (int i = 0; i < N; i++) { float d = D(i); v += d * d; }
            float lim = 1.5f * (float)Math.Sqrt(v / N), n = 0;
            for (int i = 0; i < N; i++)
            {
                float d = D(i);
                if (d > lim && d > 0.0001f) { float k = lim / d; for (int ch = 0; ch < 4; ch++) c[ch][i] = mean[ch][i] + (c[ch][i] - mean[ch][i]) * k; n++; }
            }
            // 大きなむら（帯・明暗の差）も消す：周りの平均を全体の平均に置き換える（細かな粒・凹凸だけ残す）→ 繰り返しの継ぎ目・帯が見えない
            var g = new float[4];
            for (int ch = 0; ch < 4; ch++) { double s = 0; foreach (var x in mean[ch]) s += x; g[ch] = (float)(s / N); }
            static float C01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
            for (int i = 0; i < N; i++) { Color o = px[i]; o.r = C01(c[0][i] - mean[0][i] + g[0]); o.g = C01(c[1][i] - mean[1][i] + g[1]); o.b = C01(c[2][i] - mean[2][i] + g[2]); o.a = C01(c[3][i] - mean[3][i] + g[3]); px[i] = o; }
            t.SetPixels(px);
            DespeckledForTest = (int)n;
        }

        // 木の部分（subs のサブメッシュ）に、ゲームの木の材質（AKSU の木のハンドガード）を貼る。木目は部品の前後方向
        const int WoodDonor = 11;
        const string WoodPath = "1/handguard_aks74u_izhmash_aks74u_std_wood_LOD0_0";
        static readonly Color WoodTint = new(0.44f, 0.30f, 0.21f);   // 木の色を暗く・少し赤茶に
        const int WoodWin = 40;           // 木の窓（縮小したテクスチャの画素）。金属の窓より大きく取って木目を見せる
        public static void ApplyWood(GameObject part, Transform gun, params int[] subs)
        {
            if (part == null || gun == null) return;
            try
            {
                var src = Tracker.ItemById(WoodDonor)?.Weapon?.transform.Find(WoodPath)?.GetComponent<Renderer>()?.sharedMaterial;
                if (src == null || src.GetTexture("_BaseMap") == null) { Main.Log("[skin] wood material not found"); return; }
                foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                    var box = mf.sharedMesh.name.EndsWith("_box") ? mf.sharedMesh : BoxMesh(mf.sharedMesh);
                    mf.sharedMesh = box;
                    float scale = MaxScale(mr.transform, gun);
                    float size = Mathf.Max(box.bounds.size.x, box.bounds.size.y, box.bounds.size.z) * scale;
                    var mats = mr.sharedMaterials;
                    foreach (var i in subs) if (i < mats.Length) mats[i] = Wooded(src, size, scale);
                    mr.sharedMaterials = mats;
                }
            }
            catch (Exception e) { Main.Log($"[skin] wood failed on {part.name}: {e.Message}"); }
        }

        static Material Wooded(Material src, float sizeMeters, float scale)
        {
            var tex = src.GetTexture("_BaseMap");
            var w = WoodWindow(tex);
            float uvPerUnit = w.z / Mathf.Max(0.05f, sizeMeters) * scale;
            string key = $"wood_{K(src)}_{uvPerUnit:F3}";
            if (_mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(src) { name = Mount.Prefix + "wood_" + src.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            var st = new Vector4(uvPerUnit, uvPerUnit * w.w / w.z, w.x, w.y);
            foreach (var p in new[] { "_BaseMap", "_MainTex" })
                if (m.HasProperty(p)) { m.SetTextureScale(p, new Vector2(st.x, st.y)); m.SetTextureOffset(p, new Vector2(st.z, st.w)); }
            // 暗めの使い込んだ木の色に（AKSU の木は明るすぎる）。つやも少し落とす
            foreach (var p in new[] { "_BaseColor", "_Color" })
                if (m.HasProperty(p)) { var c = m.GetColor(p); m.SetColor(p, new Color(c.r * WoodTint.r, c.g * WoodTint.g, c.b * WoodTint.b, c.a)); }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", m.GetFloat("_Smoothness") * 0.7f);
            _mats[key] = m;
            Main.Log($"[skin] wood from '{src.name}' ({tex.name}) window=({w.x:F3},{w.y:F3},{w.z:F3},{w.w:F3}) size={sizeMeters:F3}m");
            return m;
        }

        // 木の窓：色の付いた（木の）画素が多く、境目（UV の島の端・金具）が少ない所
        static readonly Dictionary<IntPtr, Vector4> _woodWindow = new();
        static Vector4 WoodWindow(Texture tex)
        {
            if (_woodWindow.TryGetValue(K(tex), out var v)) return v;
            v = new Vector4(0.3f, 0.3f, WoodWin / (float)Probe, WoodWin / (float)Probe);
            Texture2D t = null;
            try
            {
                t = SkinLab.Readable(tex, Probe);
                int W = t.width, H = t.height;
                var px = Px(t);
                var lum = new float[W * H]; var wood = new float[W * H];
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i];
                    float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                    lum[i] = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
                    wood[i] = mx > 0.05f && (mx - mn) / mx > 0.25f && c.r >= c.g && c.g >= c.b * 0.8f ? 1f : 0f;   // 赤み・黄みのある画素
                }
                float best = float.MaxValue;
                for (int y = 0; y + WoodWin <= H; y += 2)
                    for (int x = 0; x + WoodWin <= W; x += 2)
                    {
                        float wsum = 0f, edge = 0f; int n = 0;
                        for (int j = y; j < y + WoodWin; j++)
                            for (int i = x; i < x + WoodWin; i++)
                            {
                                int k = j * W + i; wsum += wood[k]; n++;
                                if (i + 1 < x + WoodWin) edge += Mathf.Abs(lum[k] - lum[k + 1]) > 0.12f ? 1f : 0f;
                                if (j + 1 < y + WoodWin) edge += Mathf.Abs(lum[k] - lum[k + W]) > 0.12f ? 1f : 0f;
                            }
                        float score = (1f - wsum / n) * 4f + edge / n * 3f;
                        if (score < best) { best = score; v = new Vector4(x / (float)W, y / (float)H, WoodWin / (float)W, WoodWin / (float)H); }
                    }
                Main.Log($"[skin] wood window {tex.name}: best={best:F3} at ({v.x:F3},{v.y:F3})");
            }
            catch (Exception e) { Main.Log($"[skin] wood window {tex?.name} failed: {e.Message}"); }
            if (t != null) UnityEngine.Object.Destroy(t);
            return _woodWindow[K(tex)] = v;
        }

        // 銃の描画物の中から材質の元を選ぶ：部品のすぐ近くにある、ある程度大きな描画物（銃口の部品は銃身・スライドを優先）
        static Material Source(Transform gun, Role role, Bounds part)
        {
            Renderer best = null; float bestScore = float.MaxValue;
            string[] keys = role == Role.Barrel ? new[] { "barrel", "muzzle", "cannon", "slide", "slider" } : Array.Empty<string>();
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true))
            {
                // 表示の判定は銃の中だけで（カスタマイズ画面の複製は、非表示の親の下で組み立てる）
                if (!r.enabled || !ActiveUnder(r.transform, gun) || !SightLab.IsMesh(r)) continue;
                bool ours = false;
                for (var t = r.transform; t != null && t != gun; t = t.parent) if (t.name.StartsWith(Mount.Prefix) || t.name.StartsWith("FPR_")) { ours = true; break; }
                if (ours) continue;
                var m = r.sharedMaterial;
                if (m == null || !m.HasProperty("_BaseMap") || m.GetTexture("_BaseMap") == null || m.shader == null || !m.shader.name.Contains("Lit")) continue;
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) continue;   // 透明は除く
                var b = SightLab.LocalBounds(r, gun);
                float size = b.size.x + b.size.y + b.size.z;
                if (size < 0.06f) continue;   // ねじ・小さな部品は除く
                var tex = m.GetTexture("_BaseMap");
                Window(tex);
                if (_greyFrac.TryGetValue(K(tex), out var gf) && gf < 0.5f) continue;   // 木・色付きの樹脂が主のテクスチャは除く
                // 部品の範囲との距離（重なっていれば 0）
                var d = Vector3.Max(Vector3.zero, Vector3.Max(b.min - part.max, part.min - b.max)).magnitude;
                float score = d - Mathf.Min(size, 0.6f) * 0.05f;
                var n = r.name.ToLowerInvariant();
                foreach (var k in keys) if (n.Contains(k)) { score -= 0.05f; break; }
                if (score < bestScore) { bestScore = score; best = r; }
            }
            if (best != null) Main.Log($"[skin] source for {role}: '{best.name}' mat='{best.sharedMaterial.name}'");
            return best?.sharedMaterial;
        }

        // 自前の絵（無彩色の下地。削り目・擦れ・煤）の部品を、付けた銃の銃身・スライドの色とつやに合わせる（2026-12-26 ユーザー指摘：マズルの色が銃から浮く）
        //   下地の平均（tools/make_muzzles.py）：色はリニアで MatchBase、滑らかさは MatchSmooth
        const float MatchBase = 0.235f, MatchSmooth = 0.52f;
        // 傷んだ見た目の銃：部品も使い込んだ版の絵（tex_*_w。tools/make_parts2.py・worn_tex.py）にする。部品だけ新品に見えないように（2026-12-28 ユーザー指示）
        static readonly HashSet<int> WornGuns = new() { 1, 4, 5, 8, 10, 11, 12, 19, 22, 25 };
        public static int GunId = -1;   // いま組み立てている銃（Mount.Apply が入れる）
        static bool Worn => WornGuns.Contains(GunId);
        static readonly Dictionary<string, Texture2D> _wornTex = new();
        static void UseWorn(Material m, string model)
        {
            foreach (var (prop, linear) in new[] { ("_BaseMap", false), ("_MetallicGlossMap", true) })
            {
                var cur = m.GetTexture(prop); if (cur == null || !cur.name.StartsWith("FPR_")) continue;
                var f = cur.name.Substring(4); var path = System.IO.Path.Combine(ModelLoader.Resolve(System.IO.Path.Combine(Guards.ModelDir, model)), System.IO.Path.GetFileNameWithoutExtension(f) + "_w" + System.IO.Path.GetExtension(f));
                if (!_wornTex.TryGetValue(path, out var t) || t == null)
                {
                    if (!ModelLoader.FileExists(path)) { Main.Log("[skin] no worn texture " + path); continue; }
                    t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = cur.name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4, hideFlags = HideFlags.DontUnloadUnusedAsset };
                    ImageConversion.LoadImage(t, ModelLoader.ReadBytes(path), false); _wornTex[path] = t;
                }
                m.SetTexture(prop, t);
            }
        }
        static readonly Dictionary<(IntPtr, IntPtr, bool, bool), Material> _matched = new();
        static readonly Dictionary<IntPtr, (Vector3 F0, float Smooth)> _finish = new();
        public static void MatchGun(GameObject part, Transform gun, bool grip = false)   // grip：黒い仕上げのグリップ（ゲームのグリップと同じく、銃身より暗く・つやを抑える）
        {
            try
            {
                var src = Source(gun, Role.Barrel, Lab.MeshBounds(part.transform, gun)) ?? PartMaterial(); if (src == null) return;
                if (!_finish.TryGetValue(K(src), out var f)) _finish[K(src)] = f = Finish(src);
                foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null) continue;
                        if (!_matched.TryGetValue((K(mats[i]), K(src), grip, Worn), out var m) || m == null)
                        {
                            m = new Material(mats[i]) { name = Mount.Prefix + "match_" + src.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                            static float G(float v) => Mathf.LinearToGammaSpace(v / MatchBase);
                            float F(float v) => grip ? Mathf.Clamp(v * 0.8f, 0.024f, 0.045f) : v;
                            m.SetColor("_BaseColor", new Color(G(F(f.F0.x)), G(F(f.F0.y)), G(F(f.F0.z)), 1f));
                            float s = grip ? 0.95f : Mathf.Clamp(f.Smooth / MatchSmooth, 0.85f, 1.35f);
                            foreach (var p in new[] { "_Smoothness", "_GlossMapScale" }) if (m.HasProperty(p)) m.SetFloat(p, s);
                            if (Worn && mats[i].name.StartsWith("FPR_")) UseWorn(m, mats[i].name.Substring(4));
                            _matched[(K(mats[i]), K(src), grip, Worn)] = m;
                        }
                        mats[i] = m;
                    }
                    mr.sharedMaterials = mats;
                }
            }
            catch (Exception e) { Main.Log($"[skin] match failed on {part.name}: {e.Message}"); }
        }
        // 絵を焼き込んだ部品（tools/make_parts2.py、材質の名前が own_）：銃の色とつやに合わせる。付いていなければ false
        //   own_m_：金属（metal の材質、無ければ銃身。tint＝決まった色）。own_p_：樹脂（poly の材質の色、無ければ黒いグリップの明るさ）。own_c_：絵の色のまま（木）
        const string OwnTag = "FPR_own_"; const float PolyBase = 0.19f, PolySmooth = 0.48f;
        static readonly Dictionary<(IntPtr, IntPtr, IntPtr, Color, bool), Material> _owned = new();
        public static bool Own(GameObject part, Transform gun, Material poly = null, Material metal = null, Color tint = default)
        {
            bool any = false; Material src = metal;
            foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = mr.sharedMaterials; bool hit = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var o = mats[i]; if (o == null) continue;
                    if (o.name.StartsWith(Mount.Prefix + "own_")) { any = true; continue; }   // もう合わせてある
                    if (!o.name.StartsWith(OwnTag)) continue;
                    any = true; char t = o.name[OwnTag.Length]; string model = o.name.Substring(OwnTag.Length + 2);
                    if (t == 'c')   // 木：絵の色のまま。傷んだ銃では使い込んだ版
                    {
                        if (!Worn) continue; var ck = (K(o), IntPtr.Zero, IntPtr.Zero, default(Color), true);
                        if (!_owned.TryGetValue(ck, out var wm) || wm == null) { wm = new Material(o) { name = Mount.Prefix + "own_" + model, hideFlags = HideFlags.DontUnloadUnusedAsset }; UseWorn(wm, model); _owned[ck] = wm; }
                        mats[i] = wm; hit = true; continue;
                    }
                    if (src == null) src = Source(gun, Role.Barrel, Lab.MeshBounds(part.transform, gun)) ?? PartMaterial();
                    if (src == null) continue;
                    var key = (K(o), K(src), poly != null ? K(poly) : IntPtr.Zero, tint, Worn);
                    if (!_owned.TryGetValue(key, out var m) || m == null)
                    {
                        if (!_finish.TryGetValue(K(src), out var f)) _finish[K(src)] = f = Finish(src);
                        var c = f.F0; float s = Mathf.Clamp(f.Smooth / MatchSmooth, 0.85f, 1.3f), b = MatchBase;
                        if (t == 'p')
                        {
                            b = PolyBase;
                            if (poly != null) { var d = DomColor(poly).linear; c = new Vector3(d.r, d.g, d.b); s = 1f; }
                            else { for (int k = 0; k < 3; k++) c[k] = Mathf.Clamp(c[k] * 0.7f, 0.020f, 0.036f); s = 1.05f; }
                        }
                        else if (tint.a > 0f) { var d = tint.linear; c = new Vector3(d.r, d.g, d.b) * 2.2f; s = 1f; }   // 金属は拡散の色が無いので、同じ見た目の明るさには濃いめに
                        else { for (int k = 0; k < 3; k++) c[k] = Mathf.Clamp(c[k] * 1.35f, 0.046f, 0.42f); s = Mathf.Min(s, 1.05f); }
                        m = new Material(o) { name = Mount.Prefix + "own_" + src.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                        m.SetColor("_BaseColor", new Color(Mathf.LinearToGammaSpace(c.x / b), Mathf.LinearToGammaSpace(c.y / b), Mathf.LinearToGammaSpace(c.z / b), 1f));
                        foreach (var p in new[] { "_Smoothness", "_GlossMapScale" }) if (m.HasProperty(p)) m.SetFloat(p, s);
                        if (Worn) UseWorn(m, model);
                        Main.Log($"[skin] own {o.name}{(Worn ? " worn" : "")}: {c.ToString("F3")} smooth x{s:F2}");
                        _owned[key] = m;
                    }
                    mats[i] = m; hit = true;
                }
                if (hit) mr.sharedMaterials = mats;
            }
            return any;
        }
        // 材質の無地の所の、金属として見たときの色（反射の色＋拡散の分）と滑らかさ
        static (Vector3, float) Finish(Material src)
        {
            var tex = src.GetTexture("_BaseMap"); var w = src == _partMat ? PartPatch : Window(tex);
            var a = MeanLinear(tex, w); var bc = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor").linear : Color.white;
            var c = new Vector3(a.x * bc.r, a.y * bc.g, a.z * bc.b);
            float metal = src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f, smooth = src.HasProperty("_Smoothness") ? src.GetFloat("_Smoothness") : 0.5f;
            var ms = src.HasProperty("_MetallicGlossMap") ? src.GetTexture("_MetallicGlossMap") : null;
            if (ms != null) { var q = MeanLinear(ms, w); metal = q.x; smooth *= q.w; }
            var f0 = (Vector3.Lerp(Vector3.one * 0.03f, c, metal) + c * ((1f - metal) * 0.6f)) * 0.88f;
            f0 = Vector3.Lerp(Vector3.one * (0.2126f * f0.x + 0.7152f * f0.y + 0.0722f * f0.z), f0, 0.2f);   // 銃口の部品は鋼：塗装の色み（Hunter の茶色）は明るさだけ合わせる
            f0 = new Vector3(Mathf.Clamp(f0.x, 0.02f, 0.42f), Mathf.Clamp(f0.y, 0.02f, 0.42f), Mathf.Clamp(f0.z, 0.02f, 0.42f));
            Main.Log($"[skin] finish of '{src.name}' ({tex.name}): colour {c.ToString("F3")} metal {metal:F2} smooth {smooth:F2} -> {f0.ToString("F3")}");
            return (f0, smooth);
        }
        static Vector4 MeanLinear(Texture t, Vector4 w)
        {
            const int N = 16;
            var rt = RenderTexture.GetTemporary(N, N, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt, new Vector2(w.z, w.w), new Vector2(w.x, w.y));
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var r = new Texture2D(N, N, TextureFormat.RGBAHalf, false, true); r.ReadPixels(new Rect(0, 0, N, N), 0, 0); r.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = Px(r); UnityEngine.Object.Destroy(r); var s = Vector4.zero;
            foreach (var c in px) { s.x += c.r; s.y += c.g; s.z += c.b; s.w += c.a; }
            return s / px.Length;
        }

        // 部品の近くの銃の本体の材質（Body の元）
        public static Material BodySource(Transform gun, Bounds near) => Source(gun, Role.Body, near);

        // 材質の見た目の主な色（sRGB）：テクスチャの主な色 × 材質の色
        public static Color DomColor(Material m)
        {
            var tex = m?.GetTexture("_BaseMap");
            if (tex == null) return new Color(0.2f, 0.2f, 0.2f);
            Window(tex);
            var d = _domColor.TryGetValue(K(tex), out var c) ? c : new Color(0.2f, 0.2f, 0.2f);
            var bc = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            return new Color(d.r * bc.r, d.g * bc.g, d.b * bc.b);
        }

        static bool ActiveUnder(Transform t, Transform gun)
        {
            for (; t != null && t != gun; t = t.parent) if (!t.gameObject.activeSelf) return false;
            return t == null || t.gameObject.activeSelf;
        }

        static float MaxScale(Transform t, Transform gun)
        {
            var a = t.lossyScale; var g = gun.lossyScale;
            return Mathf.Max(Mathf.Abs(a.x / g.x), Mathf.Abs(a.y / g.y), Mathf.Abs(a.z / g.z));
        }

        // 銃の本体のつや（0〜1）：材質の滑らかさ × つやのテクスチャ（A）の平均
        static readonly Dictionary<IntPtr, float> _gunGloss = new();
        public static float GunGloss(Transform gun)
        {
            var m = Source(gun, Role.Body, new Bounds(Vector3.zero, Vector3.one * 0.3f));
            if (m == null) return 0.5f;
            if (_gunGloss.TryGetValue(K(m), out var g)) return g;
            g = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.5f;
            var map = m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null;
            if (map != null && m.IsKeywordEnabled("_METALLICSPECGLOSSMAP")) g *= MeanAlpha(map);
            Main.Log($"[skin] gun gloss {gun.name}: {g:F2} (mat '{m.name}')");
            return _gunGloss[K(m)] = g;
        }

        public static float MeanAlpha(Texture tex)
        {
            var rt = RenderTexture.GetTemporary(32, 32, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var t = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, 32, 32), 0, 0); t.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            float s = 0f; var px = Px(t);
            foreach (var p in px) s += p.a;
            UnityEngine.Object.Destroy(t);
            return px.Length > 0 ? s / px.Length : 1f;
        }

        // 仕上げの調整（光沢・明るさの倍率）。窓の無地の所は、銃の汚れ・影（焼き込み）が無いぶん明るく、光沢も強く見えるので抑える
        static (float gloss, float tint) Finish(Role r) => r switch
        {
            Role.Body => (0.55f, 0.86f),     // ハンドガード・レール・台・ストック
            Role.Barrel => (0.70f, 0.92f),   // 銃口の部品・サイトのレール
            _ => (0.60f, 0.90f),             // グリップ（樹脂）
        };

        static Material Skinned(Material src, float sizeMeters, float scale, Role role)
        {
            var tex = src.GetTexture("_BaseMap");
            var w = Window(tex);
            // 部品のメッシュの UV（メッシュの単位）→ 窓：1 辺 WindowMeters（実際の大きさ）を窓の 1 辺に。大きすぎる部品は窓に収める
            float span = Mathf.Max(WindowMeters, sizeMeters);
            float uvPerUnit = w.z / span * scale;   // メッシュの 1 単位 = 実物の scale m
            string key = $"{K(src)}_{uvPerUnit:F3}_{role}";
            if (_mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(src) { name = Mount.Prefix + "skin_" + src.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            // UV は 0 から始まる（BoxMesh で最小の角を 0 に）
            var st = new Vector4(uvPerUnit, uvPerUnit * w.w / w.z, w.x, w.y);
            foreach (var p in new[] { "_BaseMap", "_MainTex" })
                if (m.HasProperty(p)) { m.SetTextureScale(p, new Vector2(st.x, st.y)); m.SetTextureOffset(p, new Vector2(st.z, st.w)); }
            var (gloss, tint) = Finish(role);
            foreach (var p in new[] { "_Smoothness", "_GlossMapScale", "_Glossiness" })
                if (m.HasProperty(p)) m.SetFloat(p, m.GetFloat(p) * gloss);
            foreach (var p in new[] { "_BaseColor", "_Color" })
                if (m.HasProperty(p)) { var c = m.GetColor(p); m.SetColor(p, new Color(c.r * tint, c.g * tint, c.b * tint, c.a)); }
            _mats[key] = m;
            Main.Log($"[skin] material from '{src.name}' ({tex.name}) window=({w.x:F3},{w.y:F3},{w.z:F3}) size={sizeMeters:F3}m");
            return m;
        }

        // 無地の金属の窓（UV）。銃の主な色（彩度の低い画素の明るさの中央値）に近く、境目（隣の画素との差）が少ない所
        public static Vector4 Window(Texture tex) => Window(tex, Win);
        public static Vector4 Window(Texture tex, int win)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return WindowInner(tex, win); } finally { P("Window", sw); }
        }
        public static Vector4 WindowInner(Texture tex, int win)
        {
            if (_window.TryGetValue((K(tex), win), out var v)) return v;
            v = new Vector4(0.4f, 0.4f, win / (float)Probe, win / (float)Probe);
            Texture2D t = null;
            try
            {
                t = SkinLab.Readable(tex, Probe);
                int W = t.width, H = t.height;
                var px = Px(t);
                int N = W * H;
                var lum = new float[N]; var sat = new float[N]; var pr = new float[N]; var pg = new float[N]; var pb = new float[N];
                var grey = new List<float>();
                var cols = new List<int>();
                for (int i = 0; i < N; i++)
                {
                    var c = px[i]; float r = c.r, g = c.g, bl = c.b; pr[i] = r; pg[i] = g; pb[i] = bl;
                    float mx = Math.Max(r, Math.Max(g, bl)), mn = Math.Min(r, Math.Min(g, bl));
                    lum[i] = 0.3f * r + 0.59f * g + 0.11f * bl;
                    sat[i] = mx > 0.02f ? (mx - mn) / mx : 0f;
                    if (sat[i] < 0.35f && lum[i] > 0.03f) { grey.Add(lum[i]); cols.Add(i); }
                }
                _greyFrac[K(tex)] = grey.Count / (float)N;
                var sorted = new List<float>(grey); sorted.Sort();
                float dom = sorted.Count > 0 ? sorted[sorted.Count / 2] : 0.3f;
                // 主な色：明るさが中央値の近くの画素の平均（色味も合わせる）
                Color domC = new(dom, dom, dom); int dn = 0; float sr = 0, sg = 0, sb = 0;
                for (int i = 0; i < cols.Count; i++) if (Math.Abs(grey[i] - dom) < 0.06f) { int k = cols[i]; sr += pr[k]; sg += pg[k]; sb += pb[k]; dn++; }
                if (dn > 0) domC = new Color(sr / dn, sg / dn, sb / dn);
                _domColor[K(tex)] = domC;
                int wh = win, ww = Math.Max(4, win * W / Probe);
                // 窓の中の合計を、累積の表（summed-area table）で一度に求める
                double[] Table(Func<int, int, float> f)
                {
                    var s = new double[(W + 1) * (H + 1)];
                    for (int y = 0; y < H; y++) { double row = 0; for (int x = 0; x < W; x++) { row += f(x, y); s[(y + 1) * (W + 1) + x + 1] = s[y * (W + 1) + x + 1] + row; } }
                    return s;
                }
                double Sum(double[] s, int x0, int y0, int x1, int y1) => x1 < x0 || y1 < y0 ? 0 : s[(y1 + 1) * (W + 1) + x1 + 1] - s[y0 * (W + 1) + x1 + 1] - s[(y1 + 1) * (W + 1) + x0] + s[y0 * (W + 1) + x0];
                var sL = Table((x, y) => lum[y * W + x]); var sS = Table((x, y) => sat[y * W + x]);
                var sR = Table((x, y) => pr[y * W + x]); var sG = Table((x, y) => pg[y * W + x]); var sB = Table((x, y) => pb[y * W + x]);
                var sEh = Table((x, y) => x + 1 < W ? Math.Abs(lum[y * W + x] - lum[y * W + x + 1]) : 0f);
                var sEv = Table((x, y) => y + 1 < H ? Math.Abs(lum[y * W + x] - lum[(y + 1) * W + x]) : 0f);
                double dR = domC.r, dG = domC.g, dB = domC.b;
                float best = float.MaxValue;
                for (int y = 0; y + wh <= H; y += 2)
                    for (int x = 0; x + ww <= W; x += 2)
                    {
                        int x1 = x + ww - 1, y1 = y + wh - 1; double n = ww * wh;
                        double ml = Sum(sL, x, y, x1, y1) / n, ms = Sum(sS, x, y, x1, y1) / n;
                        double edge = Sum(sEh, x, y, x1 - 1, y1) + Sum(sEv, x, y, x1, y1 - 1);
                        double dc = Math.Abs(Sum(sR, x, y, x1, y1) / n - dR) + Math.Abs(Sum(sG, x, y, x1, y1) / n - dG) + Math.Abs(Sum(sB, x, y, x1, y1) / n - dB);
                        float score = (float)(Math.Abs(ml - dom) * 3.0 + dc * 2.0 + edge / n * 6.0 + Math.Max(0.0, ms - 0.25) * 4.0);
                        if (score < best) { best = score; v = new Vector4(x / (float)W, y / (float)H, ww / (float)W, wh / (float)H); }
                    }
                Main.Log($"[skin] window {tex.name}: dom={dom:F2} color=({domC.r:F2},{domC.g:F2},{domC.b:F2}) best={best:F3} at ({v.x:F3},{v.y:F3})");
            }
            catch (Exception e) { Main.Log($"[skin] window {tex?.name} failed: {e.Message}"); }
            if (t != null) UnityEngine.Object.Destroy(t);
            return _window[(K(tex), win)] = v;
        }

        // 銃の樹脂（ストック・グリップ・ハンドガード）の材質：まず元のストック（hidePaths。隠してあっても材質は使える）、
        //   次に銃の中の名前が stock / butt / grip / handguard の灰色の描画物。木・色付きは除く。無ければ null
        public static Material FurnitureSource(Transform gun, string[] hidePaths)
        {
            static bool Usable(Material m)
            {
                if (m == null || !m.HasProperty("_BaseMap") || m.GetTexture("_BaseMap") is not Texture tex || m.shader == null || !m.shader.name.Contains("Lit")) return false;
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) return false;
                Window(tex);
                return !_greyFrac.TryGetValue(K(tex), out var gf) || gf >= 0.5f;
            }
            var cands = new List<(int rank, float size, Renderer r)>();
            if (hidePaths != null)
                foreach (var p in hidePaths)
                    if (gun.Find(p)?.GetComponent<Renderer>() is { } hr) cands.Add((-1, 0f, hr));
            string[] keys = { "stock", "butt", "grip", "handguard" };
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true))
            {
                if (!SightLab.IsMesh(r)) continue;
                bool ours = false;
                for (var t = r.transform; t != null && t != gun; t = t.parent) if (t.name.StartsWith(Mount.Prefix) || t.name.StartsWith("FPR_")) { ours = true; break; }
                if (ours) continue;
                var n = r.name.ToLowerInvariant();
                int rank = Array.FindIndex(keys, k => n.Contains(k));
                if (rank < 0) continue;
                var b = SightLab.LocalBounds(r, gun); float size = b.size.x + b.size.y + b.size.z;
                if (size >= 0.08f) cands.Add((rank, size, r));
            }
            cands.Sort((x, y) => x.rank != y.rank ? x.rank.CompareTo(y.rank) : y.size.CompareTo(x.size));
            foreach (var (_, _, r) in cands)
            {
                var m = r.sharedMaterial;
                if (!Usable(m)) continue;
                float st = Stripiness(m);
                if (st > StripeMax) { Main.Log($"[skin] furniture: skip '{r.name}' mat='{m.name}' (striped {st:F2})"); continue; }
                Main.Log($"[skin] furniture: '{r.name}' mat='{m.name}' (stripe {st:F2})");
                return m;
            }
            return null;
        }

        // サブメッシュごとに、銃の材質の無地の所を実物の細かさで繰り返して貼る。pick(i) → (元の材質, 役, 色の倍率（リニア）)
        static readonly Dictionary<string, Material> _tinted = new();
        public static void TileSubs(MeshRenderer mr, Transform gun, Func<int, (Material src, Role role, Color mult)> pick)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            mf.sharedMesh = BoxMesh(mf.sharedMesh);
            float scale = MaxScale(mr.transform, gun);
            var mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var (src, role, mult) = pick(i);
                if (src == null) continue;
                var m = Tiled(src, scale, role);
                if (mult != Color.white && m.HasProperty("_BaseColor"))
                {
                    string key = $"{K(m)}_{mult.r:F3}_{mult.g:F3}_{mult.b:F3}";
                    if (!_tinted.TryGetValue(key, out var tm) || tm == null)
                    {
                        tm = new Material(m) { name = m.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                        var c = m.GetColor("_BaseColor");
                        tm.SetColor("_BaseColor", new Color(Mathf.LinearToGammaSpace(Mathf.GammaToLinearSpace(c.r) * mult.r), Mathf.LinearToGammaSpace(Mathf.GammaToLinearSpace(c.g) * mult.g), Mathf.LinearToGammaSpace(Mathf.GammaToLinearSpace(c.b) * mult.b), c.a));
                        _tinted[key] = tm;
                    }
                    m = tm;
                }
                mats[i] = m;
            }
            mr.sharedMaterials = mats;
        }

        // 箱の投影の UV：面の向きで一番近い軸を捨て、残りの 2 軸の位置（最小の角を 0）を UV に
        static Mesh BoxMesh(Mesh src)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return BoxMeshInner(src); } finally { P("BoxMesh", sw); }
        }
        static Mesh BoxMeshInner(Mesh src)
        {
            if (_boxMeshes.TryGetValue(K(src), out var m) && m != null) return m;
            m = UnityEngine.Object.Instantiate(src);
            m.name = src.name + "_box";
            var vs = m.vertices; var ns = m.normals;
            var mn = m.bounds.min;
            var uv = new Vector2[vs.Length];
            for (int i = 0; i < vs.Length; i++)
            {
                var p = vs[i] - mn; var n = ns.Length == vs.Length ? ns[i] : Vector3.up;
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                uv[i] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.z, p.x) : new Vector2(p.x, p.y);
            }
            m.uv = uv;
            m.RecalculateTangents();
            m.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _boxMeshes[K(src)] = m;
        }
    }
}

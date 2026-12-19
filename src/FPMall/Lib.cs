using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Il2CppDungeonArchitect.Builders.Snap;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 見た目の部品：素材（CC0 のテクスチャ）・形（実物の大きさで模様が並ぶ箱）・ゲームの小物の複製
    //   素材の置き場：環境変数 FP_MALL_ASSETS（開発中）か UserData/FPMall/tex。tex.json に各素材の実物の大きさ（m）
    public static class Lib
    {
        static string _dir;
        // 素材の場所（部品を作る前でも使える：カードキー）
        public static string AssetDir() { var d = Environment.GetEnvironmentVariable("FP_MALL_ASSETS"); if (string.IsNullOrEmpty(d) && !string.IsNullOrEmpty(Config.AssetsOverride)) d = Config.AssetsOverride; return string.IsNullOrEmpty(d) || !Directory.Exists(d) ? Path.Combine(Config.Dir, "models") : d; }
        static Material _tpl, _glassTpl;
        static readonly Dictionary<string, Vector2> _size = new();
        static readonly Dictionary<string, Texture2D> _tex = new();
        static readonly Dictionary<string, Material> _mats = new();
        public static int Textures, Materials, Meshes, Props, PropMiss;
        public static readonly List<string> Missing = new();

        public static void Init(Material tpl, Material glass)
        {
            // play4：本編の材質をそのまま型にしていたため、ハブへ戻ると消えて 2 回目のランで「Value cannot be null」→ 敵・漁る物の処理が止まった → 写しを持つ
            if (_tpl == null && tpl != null) _tpl = new Material(tpl) { name = "FPMall template", hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (_glassTpl == null && glass != null) _glassTpl = new Material(glass) { name = "FPMall glass template", hideFlags = HideFlags.DontUnloadUnusedAsset };
            try { foreach (var (nm, t) in new[] { ("tpl", tpl), ("glass", glass) }) if (t != null) Main.Log($"[mat] {nm} {t.shader?.name}: kw {string.Join(",", t.shaderKeywords)}, workflow {(t.HasProperty("_WorkflowMode") ? t.GetFloat("_WorkflowMode") : -1)}, spec {(t.HasProperty("_SpecColor") ? t.GetColor("_SpecColor").ToString() : "-")}, metal {(t.HasProperty("_Metallic") ? t.GetFloat("_Metallic") : -1)}"); } catch (Exception e_) { Main.Log("[mat] diag " + e_.Message); }
            InitFiles();
        }
        // 素材の場所・暗号化した素材・大きさの表（材質の型が要らない分。拠点での先読みでも使う）
        static bool _filesReady;
        public static void InitFiles()
        {
            if (_filesReady) return; _filesReady = true;
            _dir = Environment.GetEnvironmentVariable("FP_MALL_ASSETS");
            if (string.IsNullOrEmpty(_dir) && !string.IsNullOrEmpty(Config.AssetsOverride)) _dir = Config.AssetsOverride;   // デバッグモード
            if (string.IsNullOrEmpty(_dir) || !Directory.Exists(_dir)) _dir = Path.Combine(Config.Dir, "models");   // インストーラーが UserData の <mod>/models を入れるので同じ名前にする
            MallPack.Load();   // 暗号化して DLL に入れた素材（再配布できない無料素材。ファイルとしては置かない）
            var pj = PkRead("tex.json");
            if (pj != null) ParseSize(System.Text.Encoding.UTF8.GetString(pj));
            var j = Path.Combine(_dir, "tex.json");
            if (!File.Exists(j)) { Main.Log("textures: tex.json not found in " + _dir + " (plain colors)"); return; }
            ParseSize(File.ReadAllText(j));
            Main.Log($"textures: {_size.Count} in {_dir}, packed files {_pk.Count}");
        }
        // "slug": { "size_m": [a, b], ...
        static void ParseSize(string json)
        {
            foreach (Match m in Regex.Matches(json, "\"([A-Za-z0-9_]+)\"\\s*:\\s*\\{\\s*\"size_m\"\\s*:\\s*\\[\\s*([0-9.]+)\\s*,\\s*([0-9.]+)"))
                _size[m.Groups[1].Value] = new Vector2(F(m.Groups[2].Value), F(m.Groups[3].Value));
        }
        // ---------- メモリの中だけにある素材（MallPack が入れる）。キー：素材フォルダからの相対パス（/ 区切り・小文字） ----------
        static readonly Dictionary<string, byte[]> _pk = new();
        static string PkKey(string rel) => rel.Replace("\\", "/").ToLowerInvariant();
        public static void AddPacked(string rel, byte[] data)
        {
            var k = PkKey(rel); _pk[k] = data;
            if (k.EndsWith(".fpm")) FPModOption.ModelLoader.AddPacked("fpmall/" + k, data);
        }
        static byte[] PkRead(string rel) => _pk.TryGetValue(PkKey(rel), out var b) ? b : null;
        public static bool PkHas(string rel) => _pk.ContainsKey(PkKey(rel));
        // 貼り物の候補（Fab の水漏れの染み）：有れば半分の確率でそちら
        public static string AltDecal(string fab, string cc0, System.Random r) => PkHas(fab + "/decal.png") && r.Next(2) == 0 ? fab : cc0;
        // 面の素材の候補 "ms_x|y"：暗号化した素材（Fab）があればそちら、無ければ CC0
        public static string Alt(string s)
        {
            var ws = s.Split('|');
            foreach (var w in ws) if (PkHas(w + "/base.jpg") || File.Exists(Path.Combine(_dir ?? "", w, "base.jpg"))) return w;
            return ws[ws.Length - 1];
        }
        // 部品が使えるか（"ms_" = 暗号化した素材。公開のソースから作った DLL には無い → 次の候補へ）
        public static bool PartAvailable(string what)
        {
            if (IsPacked(what)) return PkHas("props/" + what + "/model.fpm");
            if (what.StartsWith("ph_") || what.StartsWith("bl2_")) return File.Exists(Path.Combine(_dir ?? "", "props", what, "model.fpm"));
            return true;
        }
        // 暗号化した素材の名前："ms_"（Quixel Megascans）・"fab_"（Fab のその他の無料素材）。対応表：config/megascans_wishlist.json
        public static bool IsPacked(string what) => what.StartsWith("ms_") || what.StartsWith("fab_");
        public static int PackedUsed;
        // 候補を順に（"ms_x|ph_y"）。最初に使える物。どれも無ければ null
        public static string Pick(string what)
        {
            if (!what.Contains('|')) return PartAvailable(what) ? what : null;
            foreach (var w in what.Split('|')) if (PartAvailable(w)) return w;
            return null;
        }
        static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        public static Vector2 Size(string slug) => slug != null && _size.TryGetValue(slug, out var v) ? v : new Vector2(2f, 2f);

        // 作る時間の内訳（最初のモールの階が遅い件 2026-12-14）
        public static readonly System.Diagnostics.Stopwatch TexWatch = new(), MeshWatch = new();
        static Texture2D Tex(string slug, string map, bool linear)
        {
            var p = Path.Combine(_dir ?? "", slug, map);
            if (_tex.TryGetValue(p, out var t)) return t;
            t = null;
            var pk = PkRead(slug + "/" + map);
            if (pk != null || File.Exists(p))
            {
                TexWatch.Start();
                t = pk == null ? TexCache.Load(p, linear) : null;   // 前に変換した物があれば読むだけ（暗号化した素材は保存しない）
                if (t == null)
                {
                    t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
                    ImageConversion.LoadImage(t, pk ?? File.ReadAllBytes(p), false);
                    bool comp = false; try { t.Compress(true); comp = true; } catch { }
                    if (pk == null && comp) TexCache.Store(p, t, linear);
                }
                t.name = "FPMall " + slug + " " + map; t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = 8;
                t.Apply(false, true);
                TexWatch.Stop();
                t.hideFlags = HideFlags.DontUnloadUnusedAsset;
                Textures++;
            }
            _tex[p] = t; return t;
        }

        internal static bool DecalsReady => _tpl != null;
        static Material NewMat(string name, bool glass = false)
        {
            var m = new Material(glass && _glassTpl != null ? _glassTpl : _tpl) { name = "FPMall " + name };
            foreach (var p in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap", "_DetailAlbedoMap", "_DetailNormalMap", "_DetailMask", "_ParallaxMap", "_SpecGlossMap" }) if (m.HasProperty(p)) m.SetTexture(p, null);
            foreach (var k in new[] { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_OCCLUSIONMAP", "_EMISSION", "_DETAIL_MULX2", "_DETAIL_SCALED", "_PARALLAXMAP", "_SPECGLOSSMAP" }) m.DisableKeyword(k);
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", Vector2.one);
            m.hideFlags = HideFlags.DontUnloadUnusedAsset; Materials++;
            return m;
        }

        // CC0 の素材。tint は色の掛け算、smooth はなめらかさの倍率（模様の粗さに掛ける）、bump は凹凸の強さ
        public static Material M(string slug, Color? tint = null, float smooth = 1f, float bump = 1f, float metal = 0f)
        {
            var c = tint ?? Color.white;
            var key = $"{slug}|{c}|{smooth}|{bump}|{metal}";
            if (_mats.TryGetValue(key, out var m)) return m;
            m = NewMat(slug);
            var b = Tex(slug, "base.jpg", false);
            if (b == null) { Missing.Add(slug); b = null; }
            m.SetTexture("_BaseMap", b); m.SetColor("_BaseColor", c);
            var n = Tex(slug, "nor.jpg", true);
            if (n != null) { m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
            // 金属・なめらかさの画像（ms.png）はゲームの中で鏡のようになったので使わない（一定の値にする）
            Texture2D ms = null;
            if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.SetFloat("_Smoothness", Mathf.Clamp01(smooth)); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            else { m.SetFloat("_Metallic", Mathf.Max(0f, metal)); m.SetFloat("_Smoothness", Mathf.Clamp01(0.35f * smooth)); }
            var ao = Tex(slug, "ao.jpg", true);
            if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 0.8f); m.EnableKeyword("_OCCLUSIONMAP"); }
            var e = Tex(slug, "emis.jpg", false);
            if (e != null) { m.SetTexture("_EmissionMap", e); m.SetColor("_EmissionColor", Color.white * 2.2f * GlowK); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            _mats[key] = m; return m;
        }
        public static Material Plain(string key, Color c, float smooth = 0.3f, float metal = 0f)
        {
            // 部屋パターン：素材のない単色の物をなくす（REBUILD_REQUEST 3）。色はそのままに、細かい汚れのある素材を下に敷く
            if (Kit.Patterns) return M("grey_plaster", c, smooth / 0.3f * 0.6f, 0.6f, metal);
            key = "plain " + key;
            if (_mats.TryGetValue(key, out var m)) return m;
            m = NewMat(key); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            _mats[key] = m; return m;
        }
        // 2026-12-17（play7、ユーザー指摘）：光を放つ物が少し強く、光が少し暖色すぎる → 光る面 30% 減・本編の小物（自販機など）は 55% 減・灯り 12% 減、暖色は白へ 60% 寄せる（天窓・非常灯の緑・警告の赤はそのままの色）
        static readonly bool LightOld = Environment.GetEnvironmentVariable("FP_MALL_LIGHTOLD") == "1";   // 試験用：直す前の光
        static readonly float GlowK = LightOld ? 1f : 0.70f, LampK = LightOld ? 1f : 0.88f, CoolK = LightOld ? 0f : 0.60f, PropK = LightOld ? 1f : 0.45f;
        public static float LampScale => LampK;
        // 弱める前の強さ（補助の灯りを足すかどうかは、弱める前の明るさで決める。弱めた値で数えると、その分だけ灯りが増えてしまった）
        static readonly Dictionary<int, float> _orig = new();
        public static float Orig(Light l) => _orig.TryGetValue(l.GetInstanceID(), out var v) ? v : l.name == "FPMall light" ? l.intensity / LampK : l.intensity;
        static bool IsWarm(Color c) => c.r >= c.g && c.g >= c.b && c.r > 0.01f && c.g / c.r > 0.55f && c.b / c.r > 0.3f && c.b / c.r < 0.95f;
        static Color Cool(Color c) => IsWarm(c) ? new Color(c.r, Mathf.Lerp(c.g, c.r * 0.985f, CoolK), Mathf.Lerp(c.b, c.r * 0.96f, CoolK), c.a) : c;
        // 本編の小物の光る材料（自販機の表示など）：写しを作って弱める（本編の材料は変えない）
        static readonly Dictionary<int, Material> _dimmed = new(); public static int DimmedMats;
        static void DimGlow(GameObject g)
        {
            if (LightOld) return; bool vm = g.name.StartsWith("VendingMachine"); float pk = vm ? 0.2f : PropK, lk = vm ? 0.5f : LampK * 0.8f;   // 自販機は画面の上で明るさが詰まっていて、半分では 1 割弱しか暗く見えなかった（実測）
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i]; if (m == null || !m.HasProperty("_EmissionColor") || !m.IsKeywordEnabled("_EMISSION")) continue; var e = m.GetColor("_EmissionColor"); if (e.maxColorComponent < 0.05f) continue;
                    if (!_dimmed.TryGetValue(m.GetInstanceID(), out var q) || q == null)
                    {
                        q = new Material(m) { name = m.name + " dim", hideFlags = HideFlags.DontUnloadUnusedAsset }; var d = Cool(e) * pk; d.a = e.a; q.SetColor("_EmissionColor", d);
                        _dimmed[m.GetInstanceID()] = q; DimmedMats++; Main.Log($"[light] {g.name}: {m.name} emission {e:0.00} -> {d:0.00}");
                    }
                    ms[i] = q; ch = true;
                }
                if (ch) r.sharedMaterials = ms;
            }
            foreach (var l in g.GetComponentsInChildren<Light>(true)) { Main.Log($"[light] {g.name}: light {l.name} {l.color:0.00} {l.intensity:0.0}"); _orig[l.GetInstanceID()] = l.intensity; l.color = Cool(l.color); l.intensity *= lk; }
        }
        // 後で消す物：区切りながら作っても、最後まで一息に作ったときと同じ結果になるように、部品作りの終わりにまとめて消す
        static readonly List<Object> _later = new(); public static bool Building;
        public static void Later(Object o) { if (o == null) return; if (Building) _later.Add(o); else Object.Destroy(o); }
        public static void FlushLater() { Building = false; foreach (var o in _later) if (o != null) Object.Destroy(o); _later.Clear(); }
        public static Material Glow(string key, Color c, float power)
        {
            key = "glow " + key;
            if (_mats.TryGetValue(key, out var m)) return m;
            if (!key.StartsWith("glow sky") && !key.StartsWith("glow loot marker")) { c = Cool(c); power *= GlowK; }
            m = NewMat(key); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.5f);
            m.SetTexture("_EmissionMap", null); m.SetColor("_EmissionColor", c * power); m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            _mats[key] = m; return m;
        }
        // ガラス：ゲームの透明なガラスの素材があればそれを元にする。なければ暗くつやのある板
        public static Material Glass(Color c)
        {
            var key = "glass " + c;
            if (_mats.TryGetValue(key, out var m)) return m;
            if (_glassTpl != null) { m = new Material(_glassTpl) { name = "FPMall glass" }; m.SetColor("_BaseColor", c); m.hideFlags = HideFlags.DontUnloadUnusedAsset; Materials++; }
            else m = Plain("glassfake" + c, new Color(c.r * 0.25f, c.g * 0.27f, c.b * 0.3f), 0.95f, 0.2f);
            _mats[key] = m; return m;
        }

        // ---------- 形 ----------
        // 箱。模様は部品の中の位置で決まる（隣の箱と模様がつながる）。tileSlug の実物の大きさで並べる。fit = true は各面に 1 枚（看板）
        public static GameObject Box(GameObject parent, string name, Vector3 center, Vector3 size, Material m, string tileSlug = null, bool collide = true, float yaw = 0f, bool fit = false, Vector2? tile = null)
        {
            var g = new GameObject(name); g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = center; g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var t = tile ?? Size(tileSlug);
            var off = yaw == 0f ? center : Vector3.zero;
            var mesh = BoxMesh(size, off, t, fit);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            if (collide) { var bc = g.AddComponent<BoxCollider>(); bc.size = size; }
            return g;
        }
        static readonly Vector3[] FN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static Mesh BoxMesh(Vector3 s, Vector3 off, Vector2 tile, bool fit)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); var nn = new List<Vector3>();
            var h = s * 0.5f;
            foreach (var n in FN)
            {
                // 面の 2 本の軸（u, w）
                Vector3 u, w;
                if (n.x != 0) { u = new Vector3(0, 0, -n.x); w = Vector3.up; }
                else if (n.y != 0) { u = Vector3.right; w = new Vector3(0, 0, -n.y); }
                else { u = new Vector3(n.z, 0, 0); w = Vector3.up; }
                var c = Vector3.Scale(n, h);
                var hu = Mathf.Abs(Vector3.Dot(u, h)); var hw = Mathf.Abs(Vector3.Dot(w, h));
                int b = v.Count;
                for (int i = 0; i < 4; i++)
                {
                    float su = (i == 1 || i == 2) ? 1 : -1, sw = i >= 2 ? 1 : -1;
                    var p = c + u * su * hu + w * sw * hw;
                    v.Add(p); nn.Add(n);
                    if (fit) uv.Add(new Vector2((1 - su) * 0.5f, (sw + 1) * 0.5f));  // u は見る人の左向き
                    else { var q = p + off; uv.Add(new Vector2(-Vector3.Dot(q, u) / tile.x, Vector3.Dot(q, w) / tile.y)); }
                }
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 2); tri.Add(b); tri.Add(b + 2); tri.Add(b + 3);  // u × w = n なので時計回り＝表
            }
            var mesh = new Mesh();
            mesh.vertices = v.ToArray(); mesh.normals = nn.ToArray(); mesh.uv = uv.ToArray(); mesh.triangles = tri.ToArray();
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset; Meshes++;
            return mesh;
        }
        // 丸い棒（配管・足場）。axis: 0 = x、1 = y、2 = z
        public static GameObject Tube(GameObject parent, string name, Vector3 center, float len, float dia, int axis, Material m, bool collide = false)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.name = name;
            g.transform.SetParent(parent.transform, false); g.transform.localPosition = center;
            g.transform.localRotation = axis == 0 ? Quaternion.Euler(0, 0, 90) : axis == 2 ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            g.transform.localScale = new Vector3(dia, len / 2f, dia);
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            if (!collide) Lib.Later(g.GetComponent<Collider>());
            return g;
        }

        // ---------- ゲームの小物の複製 ----------
        static Dictionary<string, Transform> _props;
        static GameObject _propHolder;
        static readonly Dictionary<string, GameObject> _propTpl = new();
        static string Strip(string n) { var i = n.IndexOf(" ("); return (i > 0 ? n.Substring(0, i) : n).Trim(); }
        public static Transform PropSource(string n) { if (_props == null) IndexProps(); return _props.TryGetValue(n, out var t) ? t : null; }
        static void IndexProps()
        {
            _props = new();
            foreach (var c in Resources.FindObjectsOfTypeAll<SnapConfig>())
            {
                if (c?.Modules == null) continue;
                foreach (var e in c.Modules)
                {
                    if (e?.module == null) continue;
                    void Walk(Transform t, int depth)
                    {
                        for (int i = 0; i < t.childCount; i++)
                        {
                            var ch = t.GetChild(i); var k = Strip(ch.name);
                            if (!_props.ContainsKey(k) && ch.GetComponentInChildren<MeshRenderer>(true) != null) _props[k] = ch;
                            if (depth < 2) Walk(ch, depth + 1);
                        }
                    }
                    Walk(e.module.transform, 0);
                }
            }
            Main.Log($"props indexed: {_props.Count}");
        }
        // 見た目と当たり判定だけ残した複製の元（スクリプト・物理・音は外す）
        static GameObject PropTemplate(string name, GameObject holder)
        {
            if (_propTpl.TryGetValue(name, out var t)) return t;
            if (_props == null) IndexProps();
            t = null;
            if (_props.TryGetValue(name, out var src) && src != null)
            {
                if (_propHolder == null) { _propHolder = new GameObject("FPMall props"); _propHolder.transform.SetParent(holder.transform, false); }
                t = Object.Instantiate(src.gameObject, _propHolder.transform); t.name = name;
                t.transform.localPosition = Vector3.zero;
                bool work = Play2Fix.Working.Contains(name);   // play2 6・7：自販機と ATM は本編の働き（買う・口座）を残す
                if (!work) foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>(true)) { try { Object.DestroyImmediate(mb); } catch { } }
                foreach (var rb in t.GetComponentsInChildren<Rigidbody>(true)) { try { Object.DestroyImmediate(rb); } catch { } }
                if (!work) foreach (var a in t.GetComponentsInChildren<AudioSource>(true)) { try { Object.DestroyImmediate(a); } catch { } }
                if (!work) foreach (var l in t.GetComponentsInChildren<Light>(true)) { try { Object.DestroyImmediate(l); } catch { } }
                try { DimGlow(t); } catch (Exception e) { Main.Log("[light] " + name + ": " + e.Message); }
            }
            else { PropMiss++; if (!Missing.Contains("prop " + name)) Missing.Add("prop " + name); }
            _propTpl[name] = t; return t;
        }
        // ゲームの割れるガラス板（GlassPanel）の破片の形を使って、床に破片を散らす（見た目だけ。当たり判定なし）
        static List<Mesh> _shards; static Material _shardMat;
        public static int Shards(GameObject parent, Vector3 center, float radius, int count, int seed)
        {
            if (_shards == null)
            {
                _shards = new List<Mesh>();
                if (_props == null) IndexProps();
                if (_props.TryGetValue("GlassPanel", out var gp) && gp != null)
                    foreach (var mf in gp.GetComponentsInChildren<MeshFilter>(true))
                        if (mf.sharedMesh != null && mf.name.Contains("_sh_")) { _shards.Add(mf.sharedMesh); if (_shardMat == null) { var r = mf.GetComponent<MeshRenderer>(); if (r != null) _shardMat = r.sharedMaterial; } }
                Main.Log($"glass shards from the game: {_shards.Count}");
            }
            if (_shards.Count == 0) return 0;
            var rnd = new System.Random(seed); var root = new GameObject("d:glass shards (game)"); root.transform.SetParent(parent.transform, false); root.transform.localPosition = center;
            for (int k = 0; k < count; k++)
            {
                var m = _shards[rnd.Next(_shards.Count)];
                var g = new GameObject("shard"); g.transform.SetParent(root.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = m; var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = _shardMat;
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)rnd.NextDouble()) * radius;
                // 板は立っているので横に寝かせ、メッシュの中心を足元に合わせる。小さくして散らす
                float sc = 0.35f + (float)rnd.NextDouble() * 0.35f;
                g.transform.localScale = Vector3.one * sc;
                g.transform.localRotation = Quaternion.Euler(90f + (float)rnd.NextDouble() * 8f - 4f, (float)rnd.NextDouble() * 360f, 0f);
                var c = g.transform.localRotation * Vector3.Scale(m.bounds.center, g.transform.localScale);
                g.transform.localPosition = new Vector3(Mathf.Cos(a) * d - c.x, 0.012f - c.y, Mathf.Sin(a) * d - c.z);
            }
            return count;
        }
        // 小物を置く：pos は床の上の位置（複製元の高さのずれは保たない＝根を pos に置く）
        // 採点で 5 未満だった本編の物を、同じ役目の本編の別の物に替える（docs/rework/asset_triage.md）
        public static readonly Dictionary<string, string> PropAlias = new()
        {
            ["TrashCan"] = "TrashBin", ["DrinksMachine"] = "VendingMachine2", ["CounterFridge_01"] = "Displayfridge", ["Cabinet_1"] = "FileCabinet_01", ["FileCabinetC"] = "FileCabinet_01",   // play2 9：FileCabinetC は正面の向きが分からず壁向き・横向きに立っていた → 本編の探す書類棚と同じ見た目（正面 +z が本編で確かめられる）
           
            ["BookcaseA_books"] = "Shelf_09_Full", ["Cases"] = "Shelf_09", ["Shelf_08"] = "Shelf_09", ["Locker_01_SM"] = "Locker_02_B",
            ["BoxPortable_D"] = "Cardboard_Box", ["BoxPortable_E"] = "Cardboard_Box", ["BoxPortable_F"] = "Cardboard_Box", ["ReceptionTable_straight"] = "SM_Office_Drawer11",
            ["Table_Foodservice"] = "MeetingTable", ["Table_02"] = "MeetingTable",
        };
        public static GameObject Prop(GameObject holder, GameObject parent, string name, Vector3 pos, float yaw = 0f, float scale = 1f)
        {
            if (PropAlias.TryGetValue(name, out var al) && al != name && Environment.GetEnvironmentVariable("FP_MALL_NOALIAS") != "1") name = al;
            var t = PropTemplate(name, holder);
            if (t == null) return null;
            var g = Object.Instantiate(t, parent.transform); g.name = "prop " + name;
            g.transform.localPosition = pos; g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * t.transform.localRotation;
            g.transform.localScale = t.transform.localScale * scale;
            if (PartTint.TryGetValue(name, out var tk)) Tint(g, tk);
            if (name.StartsWith("Cardboard_Box")) Bounce(g);
            AddColliderIfNone(g);   // 白飛びするゲームの小物（m1：機械室の白い箱、トイレの白い個室）
            Props++;
            return g;
        }
        // 段ボールの光が当たらない面は照り返しが無く真っ黒だった（r31・r32）。模様に掛けたごく弱い自発光で、壁の暗い側と同じくらいにする
        static readonly Dictionary<int, Material> _bounce = new();
        static void Bounce(GameObject g)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i]; if (m == null || !m.HasProperty("_EmissionColor") || !m.HasProperty("_BaseMap") || m.name.EndsWith("bounce")) continue; int id = m.GetInstanceID();
                    if (!_bounce.TryGetValue(id, out var q) || q == null)
                    {
                        q = new Material(m) { name = m.name + " bounce", hideFlags = HideFlags.DontUnloadUnusedAsset }; q.SetTexture("_EmissionMap", m.GetTexture("_BaseMap")); q.SetColor("_EmissionColor", new Color(0.020f, 0.019f, 0.018f)); q.EnableKeyword("_EMISSION");
                        q.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; _bounce[id] = q; Main.Log($"[mat] bounce {m.name} {m.shader?.name}: kw {string.Join(",", m.shaderKeywords)}");
                    }
                    ms[i] = q; ch = true;
                }
                if (ch) r.sharedMaterials = ms;
            }
        }
        // 本編の物の中には当たり判定のない物（自販機など、操作用の仕組みと一緒に外れる）がある：大きい物には見た目の箱の当たり判定を付ける
        //   （通り抜けられる遮蔽物にしない。監査の遮蔽物の数え方とも合わせる）
        // テスト用：模型の横幅（model.json の size の x）
        internal static float ModelWidth(string name) { try { using var d = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir ?? "", "props", name, "model.json"))); return d.RootElement.GetProperty("size")[0].GetSingle(); } catch { return -1f; } }
        public static int CollidersAdded;
        static void AddColliderIfNone(GameObject g)
        {
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) return;
            bool any = false; var b = new Bounds();
            var inv = g.transform.worldToLocalMatrix;
            foreach (var r in g.GetComponentsInChildren<MeshFilter>(true))
            {
                if (r.sharedMesh == null) continue; var mb = r.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                    var q = inv.MultiplyPoint3x4(r.transform.localToWorldMatrix.MultiplyPoint3x4(p));
                    if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q);
                }
            }
            if (!any || b.size.y < 0.5f || Mathf.Max(b.size.x, b.size.z) < 0.4f || b.size.magnitude > 20f) return;
            var bc = g.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size; CollidersAdded++;
        }
        // 底を床（pos.y）に合わせて置く
        public static GameObject PropOnFloor(GameObject holder, GameObject parent, string name, Vector3 pos, float yaw = 0f, float scale = 1f)
        {
            var g = Prop(holder, parent, name, pos, yaw, scale);
            if (g == null) return null;
            float minY = float.MaxValue;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; if (!r.enabled) continue;   // 表示しない当たり用の箱（Locker_01_LG の Cube）を底に数えると浮く
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var w = parent.transform.InverseTransformPoint(r.transform.TransformPoint(p));
                    if (w.y < minY) minY = w.y;
                }
            }
            if (minY != float.MaxValue) g.transform.localPosition += new Vector3(0f, pos.y - minY, 0f);
            return g;
        }


        // ---------- Blender で作った小物（assets/mall/pack/props/<名前>/model.fpm + model.json） ----------
        //   材質の名前："t_<slug>" = 実寸で並ぶ CC0 の素材（UV 1 = 1 m）、"c_<名前>" = 一色（Palette）
        static readonly Dictionary<string, (Mesh mesh, Material[] mats)> _models = new();
        public static int Models;
        static readonly Dictionary<string, (Color c, float smooth, float metal, float glow)> Palette = new()
        {
            ["steel"] = (new Color(0.36f, 0.37f, 0.38f), 0.35f, 0.3f, 0f), ["darksteel"] = (new Color(0.11f, 0.115f, 0.12f), 0.35f, 0.5f, 0f),
            ["galv"] = (new Color(0.45f, 0.46f, 0.46f), 0.4f, 0.4f, 0f), ["white_metal"] = (new Color(0.72f, 0.72f, 0.7f), 0.3f, 0.1f, 0f),
            ["rubber"] = (new Color(0.035f, 0.035f, 0.035f), 0.25f, 0f, 0f), ["mannequin"] = (new Color(0.78f, 0.76f, 0.72f), 0.45f, 0f, 0f),
            ["rust"] = (new Color(0.3f, 0.15f, 0.07f), 0.15f, 0.2f, 0f), ["cable_red"] = (new Color(0.4f, 0.06f, 0.05f), 0.3f, 0f, 0f),
            ["cable_yellow"] = (new Color(0.55f, 0.42f, 0.06f), 0.3f, 0f, 0f), ["insulation"] = (new Color(0.66f, 0.55f, 0.3f), 0.05f, 0f, 0f),
            ["mud"] = (new Color(0.68f, 0.67f, 0.62f), 0.1f, 0f, 0f), ["brick"] = (new Color(0.33f, 0.16f, 0.11f), 0.1f, 0f, 0f),
            ["charred"] = (new Color(0.03f, 0.028f, 0.025f), 0.1f, 0f, 0f), ["ash"] = (new Color(0.22f, 0.21f, 0.2f), 0.05f, 0f, 0f),
            ["ember"] = (new Color(0.9f, 0.3f, 0.08f), 0.2f, 0f, 1.2f), ["laminate"] = (new Color(0.5f, 0.46f, 0.38f), 0.45f, 0f, 0f),
            ["seat"] = (new Color(0.42f, 0.14f, 0.1f), 0.35f, 0f, 0f), ["counter"] = (new Color(0.5f, 0.48f, 0.45f), 0.35f, 0f, 0f),
            ["screen"] = (new Color(0.02f, 0.022f, 0.025f), 0.85f, 0f, 0f), ["lamp_green"] = (new Color(0.1f, 0.6f, 0.25f), 0.5f, 0f, 1.5f),
            ["mat_blue"] = (new Color(0.13f, 0.17f, 0.24f), 0.15f, 0f, 0f), ["blanket"] = (new Color(0.3f, 0.26f, 0.19f), 0.05f, 0f, 0f),
            ["cloth_a"] = (new Color(0.25f, 0.27f, 0.3f), 0.1f, 0f, 0f), ["cloth_b"] = (new Color(0.45f, 0.4f, 0.32f), 0.1f, 0f, 0f),
            ["cloth_c"] = (new Color(0.35f, 0.12f, 0.1f), 0.1f, 0f, 0f), ["cloth_d"] = (new Color(0.15f, 0.2f, 0.17f), 0.1f, 0f, 0f),
        };
        static Material ModelMat(string name)
        {
            if (name.StartsWith("t_")) return MTiled(name.Substring(2));
            if (name == "c_glass") return Glass(new Color(0.7f, 0.8f, 0.8f, 0.25f));
            var k = name.StartsWith("c_") ? name.Substring(2) : name;
            if (!Palette.TryGetValue(k, out var p)) p = (new Color(0.5f, 0.5f, 0.5f), 0.3f, 0f, 0f);
            return p.glow > 0f ? Glow(k, p.c, p.glow) : Plain(k, p.c, p.smooth, p.metal);
        }
        // UV 1 = 1 m の形のための素材（模様の大きさを素材の実寸にする）
        public static Material MTiled(string slug, Color? tint = null)
        {
            var key = "tiled " + slug + (tint ?? Color.white);
            if (_mats.TryGetValue(key, out var m)) return m;
            m = new Material(M(slug, tint)) { name = "FPMall tiled " + slug }; m.hideFlags = HideFlags.DontUnloadUnusedAsset; Materials++;
            var s = Size(slug); m.SetTextureScale("_BaseMap", new Vector2(1f / Mathf.Max(0.1f, s.x), 1f / Mathf.Max(0.1f, s.y)));
            _mats[key] = m; return m;
        }
        public static GameObject Model(GameObject parent, string name, Vector3 pos, float yaw = 0f, float scale = 1f, bool collide = true, Vector3? euler = null)
        {
            if ((Subs.ContainsKey(name) || SubsPacked.ContainsKey(name)) && !NoSwap && !_inSwap) { var sw = Swap(parent, name, pos, yaw, scale, collide, euler); if (sw != null) return sw; }
            if (!_models.TryGetValue(name, out var md))
            {
                md = (null, null);
                var dir = Path.Combine(_dir ?? "", "props", name);
                try
                {
                    MeshWatch.Start(); var mesh = FPModOption.ModelLoader.LoadMesh(Path.Combine(dir, "model.fpm")); MeshWatch.Stop();
                    var names = new List<string>();
                    foreach (Match mm in Regex.Matches(File.ReadAllText(Path.Combine(dir, "model.json")), "\"name\"\\s*:\\s*\"([^\"]+)\"")) names.Add(mm.Groups[1].Value);
                    var mats = new Material[mesh.subMeshCount];
                    for (int i = 0; i < mats.Length; i++) mats[i] = ModelMat(i < names.Count ? names[i] : "c_steel");
                    md = (mesh, mats); Models++;
                }
                catch (Exception e) { Missing.Add("model " + name); Main.Log("model " + name + ": " + e.Message); }
                _models[name] = md;
            }
            if (md.mesh == null) return null;
            var g = new GameObject("model " + name); g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = pos; g.transform.localRotation = euler.HasValue ? Quaternion.Euler(euler.Value) : Quaternion.Euler(0f, yaw, 0f); g.transform.localScale = Vector3.one * scale;
            g.AddComponent<MeshFilter>().sharedMesh = md.mesh;
            g.AddComponent<MeshRenderer>().sharedMaterials = md.mats;
            if (collide) { var bc = g.AddComponent<BoxCollider>(); bc.center = md.mesh.bounds.center; bc.size = md.mesh.bounds.size; }
            return g;
        }

        // ---------- Blender で作った小物の置き換え：まずゲームの小物、無ければ CC0 のモデル（Poly Haven、"ph_" で始まる） ----------
        //   FP_MALL_NOSWAP=1 で元の Blender の形に戻す（比べる用）
        public static GameObject KitHolder;
        public static int Swapped;
        static bool _inSwap;
        static readonly bool NoSwap = Environment.GetEnvironmentVariable("FP_MALL_NOSWAP") == "1";
        enum Al { Floor, Top }
        // what: ゲームの小物の名前、または "ph_..."（CC0 モデル）。off: 置き場（元の形の原点から）、rot: 向き、fit: 元の形の横幅に合わせて大きさを変える、sc: 大きさの倍率（xyz）
        class Part { public string what; public Vector3 off, rot; public Al al; public bool fit; public Vector3? sc; public Part(string w, Vector3 o, Vector3 r, Al a, bool f, Vector3? s) { what = w; off = o; rot = r; al = a; fit = f; sc = s; } }
        static Part PF(string w, float x = 0f, float z = 0f, float yaw = 0f, bool fit = false, Vector3? sc = null, float y = 0f, float rx = 0f, float rz = 0f) => new(w, new Vector3(x, y, z), new Vector3(rx, yaw, rz), Al.Floor, fit, sc);
        static Part PT(string w, float x = 0f, float z = 0f, float yaw = 0f, float rx = 0f, float rz = 0f, bool fit = false, float y = 0f) => new(w, new Vector3(x, y, z), new Vector3(rx, yaw, rz), Al.Top, fit, null);
        static readonly Vector3 ShutterSc = new(1f, 1.52f, 1f);
        static readonly Dictionary<string, Part[]> Subs = new()
        {
            // 棚と同じ作り方（ベイク・メタリック方式）で作り直した Blender の物（heroes2.py、2026-12-05）。無ければ元の Blender の形
            ["tv_wall"] = new[] { PF("bl2_tv_wall") }, ["food_stall"] = new[] { PF("bl2_food_stall") }, ["tent_dome"] = new[] { PF("bl2_tent_dome") }, ["kayak_rack"] = new[] { PF("bl2_kayak_rack") },
            ["escalator"] = new[] { PF("bl2_escalator") }, ["scaffold"] = new[] { PF("bl2_scaffold") }, ["mannequin"] = new[] { PF("bl2_mannequin") }, ["mannequin_broken"] = new[] { PF("bl2_mannequin_broken") },
            ["ceiling_hang"] = new[] { PF("bl2_ceiling_hang") }, ["cables_a"] = new[] { PF("bl2_cables_a") },
            // FIX_REQUEST 5：搬入口・通路の大物（heroes2.py、2026-12-06）
            ["container"] = new[] { PF("bl2_container") }, ["roll_cage"] = new[] { PF("bl2_roll_cage") }, ["pallet_stack"] = new[] { PF("bl2_pallet_stack") }, ["ad_board"] = new[] { PF("bl2_ad_board") }, ["teller_counter"] = new[] { PF("bl2_teller_counter") },
            ["bench"] = new[] { PF("Bench_04", fit: true) },
            ["bedroll"] = new[] { PF("Mattress_02", yaw: 0f, fit: true) }, ["planter"] = new[] { PF("bl2_planter") }, ["tent_ridge"] = new[] { PF("bl2_tent_ridge") }, ["garment_rail"] = new[] { PF("bl2_garment_rail") }, ["fold_table"] = new[] { PF("bl2_fold_table") }, ["tv_island"] = new[] { PF("bl2_tv_island") },
            ["cash_desk"] = new[] { PF("bl2_cash_desk") }, ["stock_drawers"] = new[] { PF("bl2_stock_drawers") }, ["av_cabinet"] = new[] { PF("bl2_av_cabinet") }, ["gear_case"] = new[] { PF("bl2_gear_case") }, ["tool_chest"] = new[] { PF("bl2_tool_chest") },
            // 工事の資材（heroes2.py、自作、2026-12-11）：石膏ボード・袋・木材と軽量鉄骨・途中の間仕切り・はがしかけの床
            ["board_pallet"] = new[] { PF("bl2_board_pallet") }, ["bag_pallet"] = new[] { PF("bl2_bag_pallet") }, ["stud_bundle"] = new[] { PF("bl2_stud_bundle") }, ["partition_frame"] = new[] { PF("bl2_partition_frame", y: 0.004f) }, ["strip_floor"] = new[] { PF("bl2_strip_floor") },
            ["goods_fold_a"] = new[] { PF("bl2_goods_fold_a") }, ["goods_fold_b"] = new[] { PF("bl2_goods_fold_b") }, ["goods_micro"] = new[] { PF("bl2_goods_micro") }, ["goods_speaker"] = new[] { PF("bl2_goods_speaker") },
            ["food_table"] = new[] { PF("MeetingTable", yaw: 90f) },
            ["checkout"] = new[] { PF("Displayfridge", yaw: 90f) },   // レジ台（自作・本編とも採点 4）の代わりに本編のガラスのショーケース（採点 7）
            ["display_case"] = new[] { PF("Displayfridge", yaw: 90f) },   // 本編のガラスのショーケース（正面＝ガラス側を +Z へ）
            // 家電店の売り台：机の上に画面・パソコン（ゲームの小物）。倒れた画面も 1 つ
            ["display_el"] = new[] { PF("MeetingTable"), PF("Monitor_", -0.55f, 0.1f, 180f, y: 0.75f), PF("Monitor_2", 0.05f, 0.05f, 170f, y: 0.75f), PF("Laptop", 0.6f, 0.05f, 200f, y: 0.75f), PF("PC_Case", 0.55f, -0.55f, 10f), PF("Monitor_3", -0.4f, -0.7f, 30f, rx: -85f) },
            // 間柱の壁は置き換えない：ゲームの Corridor_Divider は牢屋の白い鉄格子で、工事中の壁に見えなかった（r20 で確認）
            //   代わりに元の間柱（bl_）に石こうボードを半分張り、CC0 のはしごを立てかける（白い間柱だけだと「鉄格子」に見えると採点で言われた）
            ["stud_wall_a"] = new[] { PF("Metal_Shelf_Tarped", -0.85f, 0f), PF("Metal_Shelf_Tarped", 0.85f, 0.05f, 180f) },
            ["stud_wall_a_old"] = new[] { PF("bl_stud_wall_a"), PF("drywall", -0.95f, 0.085f), PF("drywall", 0.5f, 0.085f, y: 0.0f, sc: new Vector3(0.45f, 0.55f, 1f)), PF("ph_ladder_sectioned_01", 1.2f, 0.35f, 180f, rx: -14f) },
            ["stud_wall_b"] = new[] { PF("Metal_Shelf_Tarped", -0.85f, 0f, 8f), PF("Rack", 0.9f, 0f, 90f) },
            ["stud_wall_b_old"] = new[] { PF("bl_stud_wall_b"), PF("drywall", 0.85f, 0.085f), PF("PlasticHanging", -0.9f, 0.14f, y: 2.3f) },
            ["campfire"] = new[] { PF("ph_barrel_stove") },
            ["duct_broken"] = new[] { PT("Duct_SM", rz: 0f, yaw: 0f), PT("Duct_SM", x: 1.4f, y: -0.25f, rz: -18f) },
            ["ceiling_debris"] = new[] { PF("Garbage_Set_B", fit: true), PF("CeilingLightC_OFF", x: 0.6f, z: 0.4f, yaw: 20f, y: 0.08f, rx: 8f), PF("CeilingLightC_OFF", x: -0.9f, z: -0.5f, yaw: 65f, y: 0.05f, rz: -10f), PF("ph_cement_bag", x: 1.2f, z: -0.8f, yaw: 40f) },
            // 瓦礫：自然の岩（moon_rock）は「屋内に岩」に見えた（m1 3/3）→ Blender で作った角ばったコンクリート片・鉄筋・ボード片（rubble2.py）
            ["rubble_a"] = new[] { PF("bl_rubble2_a", fit: false), PF("ph_cement_bag", 1.0f, -0.6f, 35f), PF("Garbage_Set_C", yaw: 77f, fit: false, y: 0.01f) },
            ["rubble_b"] = new[] { PF("bl_rubble2_b", fit: false), PF("bl_rubble2_c", 0.9f, 0.5f, 140f, fit: false) },
            ["shutter_down"] = new[] { PF("ph_rollershutter_door", x: -1.07f, z: -0.15f, sc: ShutterSc), PF("ph_rollershutter_door", z: -0.165f, sc: ShutterSc), PF("ph_rollershutter_door", x: 1.07f, z: -0.18f, sc: ShutterSc) },
            ["shutter_bent"] = new[] { PF("ph_rollershutter_door", x: -1.07f, z: -0.15f, sc: ShutterSc), PF("ph_rollershutter_door", z: -0.065f, y: 0.25f, rx: -14f, sc: new Vector3(1f, 1.4f, 1f)), PF("ph_rollershutter_door", x: 1.07f, z: -0.18f, sc: ShutterSc) },
            ["shutter_half"] = new[] { PF("ph_rollershutter_door", x: -1.07f, z: -0.15f, y: 1.9f, sc: new Vector3(1f, 0.72f, 1f)), PF("ph_rollershutter_door", z: -0.165f, y: 1.9f, sc: new Vector3(1f, 0.72f, 1f)), PF("ph_rollershutter_door", x: 1.07f, z: -0.18f, y: 1.9f, sc: new Vector3(1f, 0.72f, 1f)) },
        };
        // 暗号化した素材（config/megascans_wishlist.json の replaces）を使った組み合わせ。素材が DLL に無ければ上の Subs のまま
        //   大きさは fit（元の Blender の形の横幅に合わせる）。取り寄せた後に採点を見て直す
        //   2026-12-04 依頼者の方針変更：Fab の素材は使わない（Claude が自分で取れる CC0 だけ）。仕組みは残し、中身は空
        // Fab の素材（暗号化、依頼者が取り寄せた物）があれば置き換える。無ければ Subs・Blender の形
        static readonly Dictionary<string, Part[]> SubsPacked = new()
        {
            ["clothes_rack"] = new[] { PF("fab_clothes_rack", fit: true) },
            ["vending"] = new[] { PF("VendingMachine1") },   // 本編の自販機（他のマップの物を流用：ユーザー指示 2026-12-06）
            // 瓦礫（m1：自然の岩に見えた → スキャンしたコンクリートの山と欠片）
            ["rubble_a"] = new[] { PF("ms_concrete_rubble_pile", fit: false), PF("ms_concrete_debris", 1.6f, 0.9f, 40f), PF("ms_concrete_debris", -1.5f, -1.1f, 130f), PF("ms_concrete_debris", 0.4f, -1.9f, 250f), PF("ph_cement_bag", 1.3f, -1.2f, 35f) },
            ["rubble_b"] = new[] { PF("ms_cement_rubble", fit: false), PF("ms_concrete_debris", 0.9f, 0.4f, 80f), PF("ms_concrete_debris", -0.8f, -0.3f, 200f) },
            // 間仕切りの骨組み（m1：作りかけの壁が単純な箱）
            // play1 13/15/16：立てかけた板・宙の脚立・ダクトに掛かったシートは物理的におかしい → 枠だけ。脚立は枠の前の床に寝かせる
            ["stud_wall_a"] = new[] { PF("ms_wall_frame_wood_insulated", -0.6f, 0f), PF("ph_ladder_sectioned_01", -0.4f, 0.55f, 90f, rx: 90f) },
            ["stud_wall_b"] = new[] { PF("ms_wall_frame_drywall_door", 0f, 0f) },
            ["ceiling_debris"] = new[] { PF("ms_ceiling_concrete_rebar", 0f, 0f, 0f, y: 0.02f, rx: 4f), PF("ms_trash_drywall_s", 1.4f, 0.8f, 60f), PF("ms_fluorescent_lamp_a", -1.0f, -0.6f, 25f, y: 0.03f, rz: 8f), PF("CeilingLightC_OFF", x: 0.9f, z: -0.9f, yaw: 65f, y: 0.05f, rz: -10f) },
        };
        // 瓦礫の山：CC0 の石（Poly Haven の moon_rock、灰色でコンクリート片に見える）を大きくして積む。真ん中ほど大きく高く
        static Part[] Pile(int seed, int n, float rad, bool bag)
        {
            var r = new System.Random(seed); var l = new List<Part>();
            string[] rocks = { "ph_moon_rock_02", "ph_moon_rock_02", "ph_moon_rock_01", "ph_moon_rock_04", "ph_moon_rock_05" };
            for (int k = 0; k < n; k++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)r.NextDouble()) * rad, big = 1f - d / rad;
                float sc = 1.6f + 2.6f * big + (float)r.NextDouble() * 1.2f;
                l.Add(PF(rocks[r.Next(rocks.Length)], Mathf.Cos(a) * d, Mathf.Sin(a) * d, (float)r.NextDouble() * 360f, sc: Vector3.one * sc, y: -0.03f * sc + 0.12f * big, rx: (float)r.NextDouble() * 16f - 8f));
            }
            l.Add(PF("Garbage_Set_C", yaw: seed * 7f, fit: false, y: 0.01f));
            if (bag) l.Add(PF("ph_cement_bag", rad * 0.8f, -rad * 0.5f, 35f, rx: 0f));
            return l.ToArray();
        }
        // 明るすぎて浮く物を少し暗く（ゲームのダクトは白い管に、CC0 の台車・ごみ箱は白っぽく見えた）
        static readonly Dictionary<string, float> PartTint = new() { ["Duct_SM"] = 0.45f, ["bl2_roll_cage"] = 0.6f, ["bl2_container"] = 0.6f, ["bl2_planter"] = 0.7f, ["ReceptionTable_cornerOutside"] = 0.5f, ["Metal_Shelf"] = 0.7f, ["ph_metal_office_desk"] = 0.65f, ["SM_Water_cooler_NN"] = 0.6f, ["PrinterPro"] = 0.55f, ["Table_CCTV"] = 0.65f, ["Table_ControlPanel_01"] = 0.6f, ["Airduct_2x"] = 0.6f, ["Pipeset_02"] = 0.5f, ["Pipeset_03"] = 0.5f, ["ph_hand_truck"] = 0.6f, ["ms_trash_can|ph_metal_trash_can"] = 0.6f, ["AirConditioner_A"] = 0.5f, ["ToiletCabin"] = 0.6f, ["Generator"] = 0.75f, ["ph_rollershutter_door"] = 0.6f, ["ReceptionTable_straight"] = 0.55f, ["MeetingTable"] = 0.6f, ["CounterFridge_01"] = 0.6f, ["Displayfridge"] = 0.6f, ["ATM"] = 0.65f, ["Cupboard"] = 0.75f, ["Shelf_09_Full"] = 0.85f, ["UtilitiesBox"] = 0.8f, ["Relaybox_openable"] = 0.8f };   // verify 0-5：白い箱に見えた本編の物を暗く
        static GameObject Swap(GameObject parent, string name, Vector3 pos, float yaw, float scale, bool collide, Vector3? euler)
        {
            var root = new GameObject("model " + name); root.transform.SetParent(parent.transform, false);
            root.transform.localPosition = pos; root.transform.localRotation = euler.HasValue ? Quaternion.Euler(euler.Value) : Quaternion.Euler(0f, yaw, 0f); root.transform.localScale = Vector3.one * scale;
            // 元の形の横幅（fit 用）
            float want = 0f;
            try { var mj = File.ReadAllText(Path.Combine(_dir ?? "", "props", name, "model.json")); var sz = Regex.Match(mj, "\"size\"\\s*:\\s*\\[\\s*([-0-9.eE]+)\\s*,\\s*([-0-9.eE]+)\\s*,\\s*([-0-9.eE]+)"); if (sz.Success) want = Mathf.Max(float.Parse(sz.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), float.Parse(sz.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)); } catch { }
            int n = 0;
            Subs.TryGetValue(name, out var parts);
            // 暗号化した素材（Megascans など）の組み合わせがあり、その素材が全部 DLL に入っていればそちらを使う
            if (SubsPacked.TryGetValue(name, out var alt) && alt.All(a => !IsPacked(a.what) || PartAvailable(a.what))) parts = alt;
            if (parts == null) { Object.DestroyImmediate(root); return null; }   // 置き換え先なし → 元の Blender の形
            foreach (var pt0 in parts)
            {
                var pt = pt0;
                if (pt.what.Contains('|'))   // 候補を順に："ms_x|ph_y|Prop"。最初に使える物
                {
                    var pick = Pick(pt.what);
                    if (pick == null) continue;
                    pt = new Part(pick, pt.off, pt.rot, pt.al, pt.fit, pt.sc);
                }
                if (IsPacked(pt.what)) PackedUsed++;
                var holder = new GameObject("part " + pt.what); holder.transform.SetParent(root.transform, false);
                GameObject g;
                if (pt.what.StartsWith("ph_") || pt.what.StartsWith("bl2_") || IsPacked(pt.what)) g = CC0(holder, pt.what, collide);
                else if (pt.what.StartsWith("bl_")) { _inSwap = true; try { g = Model(holder, pt.what.Substring(3), Vector3.zero, 0f, 1f, collide); } finally { _inSwap = false; } }
                else if (pt.what == "drywall") g = Box(holder, "drywall", new Vector3(0f, 1.25f, 0f), new Vector3(1.6f, 2.5f, 0.025f), M("grey_plaster", new Color(0.78f, 0.77f, 0.74f)), "grey_plaster", collide);
                else g = Prop(KitHolder ?? parent, holder, pt.what, Vector3.zero);
                if (g == null) { Lib.Later(holder); continue; }
                holder.transform.localRotation = Quaternion.Euler(pt.rot);
                if (pt.sc.HasValue) holder.transform.localScale = pt.sc.Value;
                if (!collide) foreach (var c in g.GetComponentsInChildren<Collider>(true)) Lib.Later(c);
                if (!pt.what.StartsWith("ph_") && !IsPacked(pt.what) && PartTint.TryGetValue(pt.what, out var tk)) Tint(g, tk);
                // 大きさ・置き場：holder の中で形の箱を測り、横は中央、高さは床（底）か天井（上）に合わせる
                var b = LocalBox(g.transform, holder.transform);
                if (pt.fit && want > 0.05f)
                {
                    float have = Mathf.Max(b.size.x, b.size.z);
                    if (have > 0.05f) { float k = Mathf.Clamp(want / have, 0.6f, 1.6f); g.transform.localScale *= k; b = LocalBox(g.transform, holder.transform); }
                }
                // エスカレーターは原点が下の端で -z へ上る模型。中央に寄せると、呼ぶ側の座標（上の端 = -9 m）から 4.5 m ずれ、上の端が回廊に届かなかった（play1 3 の本当の原因）→ 原点のまま置く
                if (pt.what != "bl2_escalator") g.transform.localPosition -= new Vector3(b.center.x, pt.al == Al.Floor ? b.min.y : b.max.y, b.center.z);
                holder.transform.localPosition = pt.off;
                n++;
            }
            if (n == 0) { Lib.Later(root); return null; }
            Swapped++;
            return root;
        }
        // space の中での形の箱（メッシュの角から。非表示でも測れる）
        // ゲームの小物を、形の箱の中心（横）と上面または底面を pos に合わせて置く
        public static GameObject PropAt(GameObject parent, string name, Vector3 pos, float yaw, bool top, string label = null)
        {
            var h = new GameObject("prop " + (label ?? name)); h.transform.SetParent(parent.transform, false);
            h.transform.localPosition = pos; h.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var g = Prop(KitHolder ?? parent, h, name, Vector3.zero);
            if (g == null) { Object.DestroyImmediate(h); return null; }
            var b = LocalBox(g.transform, h.transform);
            g.transform.localPosition -= new Vector3(b.center.x, top ? b.max.y : b.min.y, b.center.z);
            return h;
        }
        static Bounds LocalBox(Transform t, Transform space)
        {
            bool any = false; var bb = new Bounds();
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue; var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var w = space.InverseTransformPoint(mf.transform.TransformPoint(p));
                    if (!any) { bb = new Bounds(w, Vector3.zero); any = true; } else bb.Encapsulate(w);
                }
            }
            return bb;
        }
        // CC0 のモデル（テクスチャ付き）：props/<名前>/model.fpm + model.json + 画像
        static readonly Dictionary<string, (Mesh mesh, Material[] mats)> _cc0 = new();
        // フタの開いた箱（中にアイテムが湧く）：底・4 つの壁・フタの当たり判定に分ける。正面は +Z
        static readonly Dictionary<string, (Vector3 c, Vector3 s)[]> OpenBoxes = new()
        {
            ["bl2_gear_case"] = new[] { (new Vector3(0f, 0.2035f, 0f), new Vector3(1.14f, 0.407f, 0.48f)), (new Vector3(0f, 0.505f, 0.203f), new Vector3(1.06f, 0.20f, 0.04f)), (new Vector3(0f, 0.505f, -0.203f), new Vector3(1.06f, 0.20f, 0.04f)), (new Vector3(0.513f, 0.505f, 0f), new Vector3(0.04f, 0.20f, 0.44f)), (new Vector3(-0.513f, 0.505f, 0f), new Vector3(0.04f, 0.20f, 0.44f)), (new Vector3(0f, 0.83f, -0.25f), new Vector3(1.06f, 0.44f, 0.14f)) },
            // 工事の資材：外形の箱だと、低い側や L 字の内側に見えない壁ができる
            ["bl2_bag_pallet"] = new[] { (new Vector3(-0.65f, 0.31f, -0.11f), new Vector3(1.2f, 0.62f, 1.0f)), (new Vector3(0.62f, 0.54f, -0.11f), new Vector3(1.24f, 1.08f, 1.0f)) },
            ["bl2_partition_frame"] = new[] { (new Vector3(0.035f, 1.35f, 0.0f), new Vector3(3.7f, 2.7f, 0.12f)), (new Vector3(-1.76f, 1.35f, 0.9f), new Vector3(0.12f, 2.7f, 1.8f)), (new Vector3(1.65f, 0.8f, 0.35f), new Vector3(0.12f, 1.6f, 0.6f)), (new Vector3(1.65f, 0.3f, 0.95f), new Vector3(0.3f, 0.6f, 0.6f)) },
            ["bl2_board_pallet"] = new[] { (new Vector3(-0.02f, 0.5f, -0.05f), new Vector3(2.46f, 1.0f, 1.22f)) },
            ["bl2_tool_chest"] = new[] { (new Vector3(0f, 0.20f, 0f), new Vector3(1.20f, 0.40f, 0.58f)), (new Vector3(0f, 0.53f, 0.282f), new Vector3(1.20f, 0.26f, 0.03f)), (new Vector3(0f, 0.53f, -0.282f), new Vector3(1.20f, 0.26f, 0.03f)), (new Vector3(0.592f, 0.53f, 0f), new Vector3(0.03f, 0.26f, 0.58f)), (new Vector3(-0.592f, 0.53f, 0f), new Vector3(0.03f, 0.26f, 0.58f)), (new Vector3(0f, 0.94f, -0.36f), new Vector3(1.22f, 0.56f, 0.16f)) },
        };
        public static GameObject CC0(GameObject parent, string name, bool collide = true)
        {
            if (!_cc0.TryGetValue(name, out var md))
            {
                md = (null, null);
                var rel = Path.Combine("props", name);
                try
                {
                    var rk = PkKey("props/" + name);
                    bool packed = PkHas(rk + "/model.fpm");
                    MeshWatch.Start(); var mesh = packed ? FPModOption.ModelLoader.LoadMesh("fpmall/" + rk + "/model.fpm") : FPModOption.ModelLoader.LoadMesh(Path.Combine(_dir ?? "", rel, "model.fpm")); MeshWatch.Stop();
                    using var doc = System.Text.Json.JsonDocument.Parse(packed ? System.Text.Encoding.UTF8.GetString(PkRead(rk + "/model.json")) : File.ReadAllText(Path.Combine(_dir ?? "", rel, "model.json")));
                    var arr = doc.RootElement.GetProperty("materials");
                    var mats = new Material[mesh.subMeshCount];
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var j = i < arr.GetArrayLength() ? arr[i] : arr[0];
                        string S(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
                        var m = NewMat(name + " " + S("name"));
                        var bt = S("base") != null ? Tex(rel, S("base"), false) : null;
                        m.SetTexture("_BaseMap", bt); m.SetColor("_BaseColor", Color.white);
                        var nt = S("normal") != null ? Tex(rel, S("normal"), true) : null;
                        if (nt != null) { m.SetTexture("_BumpMap", nt); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
                        // 金属・なめらかさの画像はゲームの光で鏡のように白く光った（シャッター・台車）。一定の値にする
                        //   Blender で自作してベイクした物（bl2_）だけは、金属は 0 か 1・ラフネスも確かめてあるので画像を使う（BLENDER_RULES 5）
                        var mst = name.StartsWith("bl2_") && S("ms") != null ? Tex(rel, S("ms"), true) : null;
                        if (mst != null)
                        {   // ゲームの元の材質は「スペキュラー方式」。そのままだと金属の画像がスペキュラー（無い＝白）として読まれ、全体が白い鏡になって色・値札・汚れが消えた（r33）→ メタリック方式に切り替える
                            m.DisableKeyword("_SPECULAR_SETUP"); if (m.HasProperty("_WorkflowMode")) m.SetFloat("_WorkflowMode", 1f);
                            m.SetTexture("_MetallicGlossMap", mst); m.SetFloat("_Smoothness", 1f);   // 画像のなめらかさをそのまま（0.5 倍だと粉体塗装の艶が消えて紙のようだった r35）
                            m.SetFloat("_Metallic", 1f); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                        }
                        else { m.SetFloat("_Metallic", 0.1f); m.SetFloat("_Smoothness", 0.22f); }
                        var ot = S("occ") != null ? Tex(rel, S("occ"), true) : null;
                        if (ot != null) { m.SetTexture("_OcclusionMap", ot); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP"); }
                        if (S("alpha") == "BLEND") m = Glass(new Color(0.85f, 0.9f, 0.95f, 0.3f));
                        mats[i] = m;
                    }
                    if (name.StartsWith("bl2_") && FPModOption.TestMode.Active) { try { var tt = mats[0].GetTexture("_BaseMap")?.TryCast<Texture2D>(); var uvs = mesh.uv; Vector2 umn = Vector2.one * 9f, umx = -umn; foreach (var q in uvs) { umn = Vector2.Min(umn, q); umx = Vector2.Max(umx, q); }
                        string samp = "";
                        if (tt != null) { var rt = RenderTexture.GetTemporary(8, 8, 0); Graphics.Blit(tt, rt); var prev = RenderTexture.active; RenderTexture.active = rt; var rd = new Texture2D(8, 8, TextureFormat.RGBA32, false); rd.ReadPixels(new Rect(0, 0, 8, 8), 0, 0); rd.Apply(); RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); foreach (var px_ in new[] { (1, 1), (4, 4), (6, 2), (7, 7) }) samp += rd.GetPixel(px_.Item1, px_.Item2) + " "; }
                        Main.Log($"[bl2] {name}: texLimit {QualitySettings.globalTextureMipmapLimit} quality {QualitySettings.GetQualityLevel()}, uv min {umn} max {umx}, mips {tt?.mipmapCount}, fmt {tt?.format}, st {mats[0].GetTextureScale("_BaseMap")}/{mats[0].GetTextureOffset("_BaseMap")}, kw {string.Join(",", mats[0].shaderKeywords)}, blit8 {samp}, metal {mats[0].GetFloat("_Metallic")} smooth {mats[0].GetFloat("_Smoothness")}, workflow {(mats[0].HasProperty("_WorkflowMode") ? mats[0].GetFloat("_WorkflowMode") : -1)}"); } catch (Exception e_) { Main.Log("[bl2] diag " + e_.Message); }
                        var bt0 = mats[0].GetTexture("_BaseMap"); Main.Log($"[bl2] {name}: uv {mesh.uv.Length}/{mesh.vertexCount}, base {(bt0 != null ? bt0.name + " " + bt0.width + "x" + bt0.height : "NULL")}, shader {mats[0].shader?.name}, color {mats[0].GetColor("_BaseColor")}"); }
                    md = (mesh, mats); Models++;
                }
                catch (Exception e) { Missing.Add("cc0 " + name); Main.Log("cc0 model " + name + ": " + e.Message); }
                _cc0[name] = md;
            }
            if (md.mesh == null) return null;
            var g = new GameObject("cc0 " + name); g.transform.SetParent(parent.transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = md.mesh;
            g.AddComponent<MeshRenderer>().sharedMaterials = md.mats;
            if (collide && OpenBoxes.TryGetValue(name, out var ob)) foreach (var (c0, s0) in ob) { var bc = g.AddComponent<BoxCollider>(); bc.center = c0; bc.size = s0; }
            else if (collide) { var bc = g.AddComponent<BoxCollider>(); bc.center = md.mesh.bounds.center; bc.size = md.mesh.bounds.size; }
            if (PartTint.TryGetValue(name, out var tk)) Tint(g, tk);
            return g;
        }

        // ---------- 貼り物（汚れ・水染み・弾痕・落書き・ごみ）：透明な板 ----------
        public static int Decals;
        static bool _blendLog;
        public static Material DecalMat(string slug, Color? tint = null, float glow = 0f)
        {
            var key = "decal " + slug + (tint ?? Color.white) + glow;
            if (_mats.TryGetValue(key, out var m)) return m;
            var t = Tex(slug, "decal.png", false);
            if (t == null) { Missing.Add(slug); }
            // 縁のはっきりした物（紙くず・ガラス片）は不透明の切り抜き：半透明だと床より暗い黒い四角になった（m1 3/3）
            // r32：半透明に戻したら全部屋の紙くずが真っ黒になった（半透明には部屋の光が届かない）→ 形のある物は必ず切り抜き
            bool cut = slug == "gen_d_glass_shards" || slug == "gen_d_trash" || slug.StartsWith("gen_d_papers") || slug == "gen_d_leaves" || slug == "gen_d_debris";
            // play5 2・3：画質を上げると（ポテト以外の描き方）、型の材質＋切り抜きの組み合わせの描き方が本編に入っておらず、
            //   切り抜かれずに四角ごと黒く描かれた（重なった四角がちらついた）→ 本編の切り抜きの材質を型にする（本編で使う組み合わせ）
            var ct = cut ? CutTemplate() : null;
            m = cut ? (ct != null ? CutMat(ct, "decal " + slug) : NewMat("decal " + slug)) : _glassTpl != null ? new Material(_glassTpl) : NewMat("decal " + slug);
            if (cut && ct == null) { m.EnableKeyword("_ALPHATEST_ON"); if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f); if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.5f); m.renderQueue = 2450; }
            m.name = "FPMall decal " + slug; m.hideFlags = HideFlags.DontUnloadUnusedAsset; Materials++;
            foreach (var p in new[] { "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" }) if (m.HasProperty(p)) m.SetTexture(p, null);
            m.DisableKeyword("_NORMALMAP");
            m.SetTexture("_BaseMap", t); m.SetTextureScale("_BaseMap", Vector2.one); m.SetColor("_BaseColor", tint ?? Color.white);
            // r34：ガラスの型は「One＋1-α」の合成で、α が 0 の所にも反射光が足され、染みの板の四角い縁が天井に見えた → α を掛けて足す（SrcAlpha＋1-α）
            if (!cut && m.HasProperty("_SrcBlend")) { if (_mats.Count < 400 && !_blendLog) { _blendLog = true; Main.Log($"decal blend: shader {m.shader.name} src {m.GetFloat("_SrcBlend")} dst {(m.HasProperty("_DstBlend") ? m.GetFloat("_DstBlend") : -1f)} -> 5/10"); } m.SetFloat("_SrcBlend", 5f); if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", 10f); }
            m.SetFloat("_Smoothness", 0.15f); m.SetFloat("_Metallic", 0f);
            // ガラスの型はスペキュラー方式（鏡面色が白）→ 色が全部黒になっていた（床の紙くずが黒い四角、m1 3/3）。メタリック方式にする
            if (glow > 0f) { m.SetTexture("_EmissionMap", t); m.SetColor("_EmissionColor", (tint ?? Color.white) * glow); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else { m.DisableKeyword("_EMISSION"); if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black); }
            _mats[key] = m; return m;
        }
        static Material _cutTpl; static bool _cutSearched;
        // 本編の切り抜きの材質（URP Lit・_ALPHATEST_ON）。余計な鍵の少ない物を選ぶ
        public static Material CutTemplate()
        {
            if (_cutTpl != null) return _cutTpl;
            if (_cutSearched) return null; _cutSearched = true;
            try
            {
                var c = Resources.FindObjectsOfTypeAll<Material>().Where(x => x != null && x.shader != null && x.shader.name == "Universal Render Pipeline/Lit" && !x.name.StartsWith("FPMall") && x.IsKeywordEnabled("_ALPHATEST_ON") && !x.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")).ToList();
                foreach (var x in c.Take(12)) Main.Log($"cut template candidate: {x.name} q{x.renderQueue} kw [{string.Join(",", x.shaderKeywords)}]");
                var best = c.OrderBy(x => x.shaderKeywords.Count(k => k != "_ALPHATEST_ON" && k != "_NORMALMAP")).ThenBy(x => x.IsKeywordEnabled("_SPECULAR_SETUP") ? 1 : 0).FirstOrDefault();
                if (best != null) { _cutTpl = new Material(best) { name = "FPMall cut template", hideFlags = HideFlags.DontUnloadUnusedAsset }; Main.Log($"cut template: {best.name} of {c.Count} kw [{string.Join(",", best.shaderKeywords)}]"); }
                else Main.Log("cut template: none found");
            }
            catch (Exception e) { Main.Log("cut template: " + e.Message); }
            return _cutTpl;
        }
        static Material CutMat(Material tpl, string name)
        {
            var m = new Material(tpl) { name = "FPMall " + name, hideFlags = HideFlags.DontUnloadUnusedAsset }; Materials++;
            // 鍵はそのまま（本編にある組み合わせのまま）、絵だけ差し替える：凹凸は平ら、金属・つやの絵は黒（金属 0・つや 0）
            foreach (var p in new[] { "_BumpMap", "_OcclusionMap", "_EmissionMap", "_DetailAlbedoMap", "_DetailNormalMap", "_DetailMask", "_ParallaxMap" }) if (m.HasProperty(p)) m.SetTexture(p, null);
            foreach (var p in new[] { "_MetallicGlossMap", "_SpecGlossMap" }) if (m.HasProperty(p)) m.SetTexture(p, Texture2D.blackTexture);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0f);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(0.1f, 0.1f, 0.1f));
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.5f);
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", Vector2.one);
            if (m.HasProperty("_BaseMap")) m.SetTextureOffset("_BaseMap", Vector2.zero);
            return m;
        }
        static Mesh _quad;
        // pos = 面の上の点、n = 面の外向き、size = 幅・高さ（m）、spin = 面の中での回転（度）
        // モデルの色を暗くする（明るすぎて浮く破片など）。マテリアルは複製して元を汚さない
        public static void Tint(GameObject g, Color k)
        {
            if (g == null) return;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.materials) { if (m == null) continue; var q = m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color"; if (m.HasProperty(q)) { var c = m.GetColor(q); m.SetColor(q, new Color(c.r * k.r, c.g * k.g, c.b * k.b, c.a)); } }
        }
        public static void Tint(GameObject g, float k)
        {
            if (g == null) return;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.materials;
                foreach (var m in ms) { if (m == null) continue; if (m.HasProperty("_BaseColor")) { var c = m.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(c.r * k, c.g * k, c.b * k, c.a)); } else if (m.HasProperty("_Color")) { var c = m.color; m.color = new Color(c.r * k, c.g * k, c.b * k, c.a); } }
            }
        }

        public static GameObject Decal(GameObject parent, string slug, Vector3 pos, Vector3 n, Vector2 size, float spin = 0f, Color? tint = null, float glow = 0f, string tag = null)
        {
            // verify（0-5）：色紙の散らばった床の貼り絵は安っぽく見えた（3 人中 2 人）。部屋パターンでは貼らない
            // play1 5：シャッター（波板）の上の落書き・さび筋は平らな板が浮いて見えた → Patterns では貼らない
            if (Kit.Patterns && (tag != null && tag.Contains("shutter") || slug.StartsWith("gen_d_graffiti") && (tag == null || !tag.Contains("flat")))) return null;   // 落書きは多くがシャッターの前（店の正面）で浮いていた
            if (slug == "gen_d_trash" && (tag == null || !tag.Contains("flat")) && Kit.Patterns && Environment.GetEnvironmentVariable("FP_MALL_TRASHDECAL") != "1") return null;
            if (_quad == null)
            {
                _quad = new Mesh { name = "FPMall quad" };
                _quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
                _quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                _quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _quad.RecalculateTangents(); _quad.RecalculateBounds(); _quad.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            var g = new GameObject(tag ?? ("decal " + slug)); g.transform.SetParent(parent.transform, false);
            n = n.normalized;
            var up = Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up;
            g.transform.localRotation = Quaternion.LookRotation(-n, up) * Quaternion.Euler(0f, 0f, spin);
            g.transform.localPosition = pos + n * (0.006f + (Decals % 7) * 0.0012f);
            g.transform.localScale = new Vector3(size.x, size.y, 1f);
            g.AddComponent<MeshFilter>().sharedMesh = _quad;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = DecalMat(slug, tint, glow); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Decals++;
            return g;
        }

        public static float LightScale = 7f, RangeScale = 1.3f;
        // 部屋ごとの映り込み：ゲームのオフィスの部屋の映り込み（焼いた物）をそのまま使う（新しく作らない。作るとゲームが落ちた）。
        //   これがないと、金属やつやのある物が空を映して白く光る
        public static Texture ProbeTex;
        public static void Probe(GameObject parent, Vector3 center, Vector3 size)
        {
            if (ProbeTex == null) return;
            var go = new GameObject("FPMall reflection"); go.transform.SetParent(parent.transform, false); go.transform.localPosition = center;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom; rp.customBakedTexture = ProbeTex;
            rp.size = size; rp.boxProjection = false; rp.blendDistance = 0.5f; rp.importance = 2; rp.intensity = 0.8f;
        }
        public static GameObject Lamp(GameObject parent, Vector3 p, Color c, float range, float intensity, bool shadows = false, float spotAngle = 0f, Vector3? dir = null)
        {
            var l = new GameObject("FPMall light"); l.transform.SetParent(parent.transform, false); l.transform.localPosition = p;
            // ゲームの光は距離の 2 乗で弱まる。部品の数字は「感じの明るさ」で書き、ここで実際の強さにする
            var li = l.AddComponent<Light>(); li.range = range * RangeScale; li.intensity = intensity * LightScale * LampK; li.color = Cool(c);
            if (spotAngle > 0f) { li.type = LightType.Spot; li.spotAngle = spotAngle; li.innerSpotAngle = spotAngle * 0.55f; l.transform.localRotation = Quaternion.LookRotation(dir ?? Vector3.down); }
            else li.type = LightType.Point;
            li.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            if (shadows) { li.shadowStrength = 0.85f; li.shadowBias = 0.05f; li.shadowNormalBias = 0.4f; }
            Kit.Lights++;
            return l;
        }
    }
}

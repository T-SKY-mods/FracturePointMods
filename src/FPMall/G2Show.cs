using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 見本の撮影：全部の部品を遠くの空いた場所に並べ（中身はシード 7 で決める）、
    //   1) 採点用の決まった構図（s_<部品>_<n>.png）、2) 全部品の一覧用（c_<部品>.png）を撮る。
    //   置いた複製からは湧き位置・敵の出現・探す家具のスクリプトを外す（撮影だけ）
    public static class G2Show
    {
        static void Log(string m) => Main.Log("[show] " + m);
        static string ShotDir => Path.Combine(Config.Dir, "shots");
        // 採点の構図（部品の中の座標：目 → 見る点）。順番は Step 5 の順（吹き抜け → 店 → 工事 → バックヤード → 通路）
        public static readonly (string mod, (Vector3 eye, Vector3 at)[] poses)[] Plan =
        {
            ("Atrium_Skylight", new[] { (new Vector3(-11f, 1.7f, -4f), new Vector3(3f, 4f, 2f)), (new Vector3(-8f, 6.1f, 11f), new Vector3(2f, 1f, -2f)), (new Vector3(4f, 1.7f, -6f), new Vector3(-2f, 3.5f, 9f)) }),
            ("Atrium_Collapsed", new[] { (new Vector3(-1f, 1.7f, -7f), new Vector3(1f, 3.5f, 6f)), (new Vector3(6f, 1.7f, 3f), new Vector3(-6f, 2.5f, -3f)) }),
            ("Shop_Pharmacy_A", new[] { (new Vector3(-5f, 1.7f, -1f), new Vector3(4f, 1.2f, 4f)), (new Vector3(4.5f, 1.7f, 6.5f), new Vector3(-4f, 1.3f, -3f)) }),
            ("Shop_Grocery_B", new[] { (new Vector3(-5f, 1.7f, 1f), new Vector3(4f, 1.2f, -4f)) }),
            ("Works_FrameFloor", new[] { (new Vector3(-11f, 1.7f, -7f), new Vector3(4f, 2f, 3f)), (new Vector3(10f, 1.7f, -7.5f), new Vector3(-3f, 1.5f, 2f)) }),
            ("Works_SiteOffice", new[] { (new Vector3(-5f, 1.7f, -6f), new Vector3(2f, 1.2f, 5f)) }),
            ("Back_Hall", new[] { (new Vector3(0f, 1.6f, 6.5f), new Vector3(0f, 1.3f, -6f)) }),
            ("Back_Dock", new[] { (new Vector3(4f, 1.7f, 5f), new Vector3(-3f, 1.5f, -4f)) }),
            ("Border_Shutter", new[] { (new Vector3(-4f, 1.6f, -1f), new Vector3(3f, 1.3f, 0.5f)) }),
            ("Mall_Straight", new[] { (new Vector3(-10f, 1.7f, -2.5f), new Vector3(6f, 2f, 1.5f)), (new Vector3(9f, 1.7f, 3f), new Vector3(-6f, 1.8f, -3.5f)) }),
            ("Mall_FoodHall", new[] { (new Vector3(-11f, 1.7f, -3f), new Vector3(4f, 1.5f, 2f)) }),
        };
        static GameObject _root, _cam;
        static readonly List<Canvas> _hidden = new();
        static readonly Dictionary<string, GameObject> _placed = new();
        static List<string> _all = new();

        public static void AddSteps(List<(string, Action)> s, Action<List<(string, Action)>, int> wait, bool contact)
        {
            s.Add(("show place", Place));
            wait(s, 4);
            if (Audit.Seeds > 0) { Audit.AddSteps(s, wait); s.Add(("show clean", Clean)); return; }   // 配置の自動チェックだけ（撮影なし）
            if (Environment.GetEnvironmentVariable("FP_MALL_ASSETSHOT") == "1") { AssetSteps(s, wait); if (Environment.GetEnvironmentVariable("FP_MALL_ESC") == "1") EscSteps(s, wait); s.Add(("show clean", Clean)); return; }   // アセットの単体撮影（FIX_REQUEST 4）
            if (Environment.GetEnvironmentVariable("FP_MALL_ESC") == "1" && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FP_MALL_ROOMS"))) { EscSteps(s, wait); s.Add(("show clean", Clean)); return; }   // エスカレーターの確認（FIX_REQUEST 2）
            // 直した部屋だけを撮る（FP_MALL_ROOMS=名前,名前…）：一斉採点は空きの枠まで待つので 30 分かかった
            var only = Environment.GetEnvironmentVariable("FP_MALL_ROOMS");
            // 材質の調べ（FP_MALL_TEXPROBE=1）：High で、今・光る材質と天井を直した後の 2 回、同じ構図を撮る。本編の部屋も撮る
            if (Environment.GetEnvironmentVariable("FP_MALL_TEXPROBE") == "1" && !string.IsNullOrEmpty(only))
            {
                s.Add(("tex q", () => QualTest.Apply(3))); wait(s, 4); s.Add(("tex dump", TexProbe.Dump)); wait(s, 1);
                for (int v = 0; v < 6; v++) { int k = v; s.Add(($"van cam {k}", () => { var l = TexProbe.VanillaRooms(); if (k >= l.Count || _cam == null) return; var p = l[k].position + Vector3.up * 1.6f; _cam.transform.position = p; _cam.transform.rotation = Quaternion.LookRotation(new Vector3(1f, 0.25f, 0.6f)); Log($"vanilla room {k}: {l[k].name}"); })); wait(s, 1); s.Add(($"van shot {k}", () => { if (k < TexProbe.VanillaRooms().Count) Shot($"tv_{k}.png"); })); wait(s, 1); }
                foreach (var t in new[] { "a", "b" })
                {
                    if (t == "b") { s.Add(("tex try", () => { TexProbe.TryGlow(); TexProbe.TryCeiling(); })); wait(s, 2); }
                    foreach (var m0 in only.Split(',')) for (int j = 0; j < 2; j++)
                    {
                        string m = m0, tt = t; int b = j; s.Add(($"tex cam {m}.{b}", () => { if (!_all.Contains(m)) return; var (eye, at) = Pose3(m, b); Cam(m, eye, at); }));
                        wait(s, 1); s.Add(($"tex shot {m}.{b}", () => { if (_all.Contains(m)) Shot($"t{tt}_{m}_{b}.png"); })); wait(s, 1);
                    }
                }
                s.Add(("show clean", Clean)); return;
            }
            // 画質を変えながら同じ構図を撮る（FP_MALL_QS=0,3,5：画質の番号。FP_MALL_ROOMS の部屋を 2 構図ずつ → q<番号>_<部屋>_<n>.png）
            var qs = Environment.GetEnvironmentVariable("FP_MALL_QS");
            if (!string.IsNullOrEmpty(qs) && !string.IsNullOrEmpty(only))
            {
                s.Add(("q names", () => Log($"quality levels: {string.Join(", ", QualitySettings.names)}; current {QualitySettings.GetQualityLevel()}")));
                foreach (var q0 in qs.Split(','))
                {
                    int q = int.Parse(q0); s.Add(($"q {q}", () => QualTest.Apply(q))); wait(s, 4);
                    s.Add(($"q {q} diag", () => QualTest.Diag(q)));
                    foreach (var m0 in only.Split(',').Take(q0 == qs.Split(',')[0] ? 99 : 8)) for (int j = 0; j < 2; j++)   // 2 つ目からの画質は、はじめの 8 部屋だけ
                    {
                        string m = m0; int b = j; s.Add(($"q{q} cam {m}.{b}", () => { if (!_all.Contains(m)) { Log($"no room {m}"); return; } var (eye, at) = Pose3(m, b); Cam(m, eye, at); }));
                        wait(s, 1); s.Add(($"q{q} shot {m}.{b}", () => { if (_all.Contains(m)) Shot($"q{q}_{m}_{b}.png"); })); wait(s, 1);
                    }
                    s.Add(($"q {q} fps", () => MelonLoader.MelonCoroutines.Start(PerfTest.Measure($"quality {q}", 200)))); wait(s, 3);
                }
                s.Add(("show clean", Clean)); return;
            }
            if (!string.IsNullOrEmpty(only))
            {
                foreach (var m0 in only.Split(',')) for (int j = 0; j < 3; j++)
                {
                    string m = m0; int b = j; s.Add(($"room cam {m}.{b}", () => { if (!_all.Contains(m)) { Log($"no room {m}"); return; } var (eye, at) = Pose3(m, b); Cam(m, eye, at); }));
                    wait(s, 2); Snap(s, wait, $"room shot {m}.{b}", () => _all.Contains(m) ? $"s_{m}_{b}.png" : null);
                }
                if (Environment.GetEnvironmentVariable("FP_MALL_ESC") == "1") EscSteps(s, wait);
                s.Add(("show clean", Clean)); return;
            }
            bool three = Environment.GetEnvironmentVariable("FP_MALL_SWEEP") == "1";   // 一斉採点：すべての部品を 3 構図で（REBUILD_REQUEST 6）
            for (int i = 0; i < (three ? 0 : Plan.Length); i++)
                for (int j = 0; j < Plan[i].poses.Length; j++)
                {
                    int a = i, b = j;
                    s.Add(($"show cam {a}.{b}", () => Cam(Plan[a].mod, Plan[a].poses[b].eye, Plan[a].poses[b].at)));
                    wait(s, 2);
                    Snap(s, wait, $"show shot {a}.{b}", () => $"s_{Plan[a].mod}_{b}.png");
                }
            // 一斉採点用（FP_MALL_SWEEP=1）：構図の決まっていない部品は、対角の 2 方向から自動で撮る
            if (Environment.GetEnvironmentVariable("FP_MALL_SWEEP") == "1")
                for (int i = 0; i < 48; i++)
                    for (int j = 0; j < 3; j++)
                    {
                        int k = i, b = j;
                        s.Add(($"sweep cam {k}.{b}", () => { var m = Swept(k); if (m == null) return; var (eye, at) = Pose3(m, b); Cam(m, eye, at); }));
                        wait(s, 2);
                        Snap(s, wait, $"sweep shot {k}.{b}", () => { var m = Swept(k); return m != null ? $"s_{m}_{b}.png" : null; });
                    }
            // お手本の棚（bl2_gondola）の確認用（FP_MALL_SWEEP=1）：食料品店・薬局の棚に寄って 3 方向（正面・斜め・接写）
            if (Environment.GetEnvironmentVariable("FP_MALL_SWEEP") == "1")
                foreach (var mod in new[] { "Shop_Grocery_A", "Shop_Pharmacy_A" })
                    for (int j = 0; j < 3; j++)
                    {
                        string md = mod; int b = j;
                        s.Add(($"gondola cam {md}.{b}", () => GondolaCam(md, b)));
                        wait(s, 2);
                        Snap(s, wait, $"gondola shot {md}.{b}", () => $"g_{md}_{b}.png");
                    }
            // Floors, walls and item spawn points, checked like the props (FP_MALL_SWEEP=1)
            if (Environment.GetEnvironmentVariable("FP_MALL_SWEEP") == "1")
            {
                foreach (var mod in SurfMods)
                    for (int j = 0; j < 2; j++)
                    {
                        string md = mod; int b = j;
                        s.Add(($"surf cam {md}.{b}", () => SurfCam(md, b)));
                        wait(s, 2);
                        Snap(s, wait, $"surf shot {md}.{b}", () => $"{(b == 0 ? "f" : "w")}_{md}.png");
                    }
                for (int i = 0; i < 16; i++)
                {
                    int k = i;
                    s.Add(($"loot cam {k}", () => LootCam(k)));
                    wait(s, 2);
                    Snap(s, wait, $"loot shot {k}", () => k < _loot.Count ? $"l_{k:00}_{_loot[k].mod}.png" : null);
                }
            }
            if (contact)
                for (int i = 0; i < 48; i++)
                {
                    int k = i;
                    s.Add(($"contact cam {k}", () => { if (k < _all.Count) ContactCam(_all[k]); }));
                    wait(s, 1);
                    s.Add(($"contact shot {k}", () => { if (k < _all.Count) Shot($"c_{_all[k]}.png"); }));
                }
            s.Add(("show frames", () => MelonLoader.MelonCoroutines.Start(Frames())));
            wait(s, 6);
            s.Add(("show clean", Clean));
        }
        static readonly string[] SurfMods = { "Atrium_Skylight", "Mall_Straight", "Mall_FoodHall", "Shop_Pharmacy_A", "Shop_Grocery_B", "Shop_Electronics_A", "Shop_Apparel_A", "Shop_Bank_A",
            "Works_FrameFloor", "Works_Gutted", "Works_SiteOffice", "Back_Hall", "Back_Dock", "Back_Storage", "Back_Toilet", "Border_Shutter", "Start_Lobby" };
        // b=0 floor: from the middle, look 2.5 m ahead and down. b=1 wall: find the nearest solid wall, stand 2.2 m in front of it
        static void SurfCam(string mod, int b)
        {
            if (_cam == null || !_placed.TryGetValue(mod, out var g)) { Log("no module " + mod); return; }
            var o = g.transform.position; var c = o + Vector3.up * 1.6f; Physics.SyncTransforms();
            Vector3 best = Vector3.forward; float bd = b == 0 ? 0f : 99f; Vector3 bp = Vector3.zero, bn = Vector3.back;
            for (int a = 0; a < 16; a++)
            {
                var d = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward;
                bool hit = Physics.Raycast(c, d, out var h, 30f, ~0, QueryTriggerInteraction.Ignore);
                float dist = hit ? h.distance : 30f;
                if (b == 0) { if (dist > bd) { bd = dist; best = d; } }
                else if (hit && dist > 2.6f && dist < bd && Mathf.Abs(h.normal.y) < 0.2f && Mathf.Max(h.collider.bounds.size.x, h.collider.bounds.size.z) > 3f) { bd = dist; best = d; bp = h.point; bn = h.normal; }   // 壁だけ（大きい面）。棚や幕は外す（s2：Grocery_B の撮影がめり込んだ）
            }
            if (b == 0) { var eye = c + best * -0.5f; _cam.transform.position = eye; _cam.transform.rotation = Quaternion.LookRotation(o + best * 2.5f - eye); }
            else
            {
                if (bd > 98f) { Log("no wall in " + mod); bp = c + best * 3f; bn = -best; }
                var n = new Vector3(bn.x, 0f, bn.z).normalized; var at = new Vector3(bp.x, o.y + 1.1f, bp.z);
                var off = (n * 2.2f + Vector3.up * 0.5f + Vector3.Cross(Vector3.up, n) * 0.6f); if (Physics.Raycast(at + n * 0.05f, off.normalized, out var bk, off.magnitude, ~0, QueryTriggerInteraction.Ignore)) off = off.normalized * Mathf.Max(0.6f, bk.distance - 0.25f);
                var eye = at + off; _cam.transform.position = eye; _cam.transform.rotation = Quaternion.LookRotation(at - eye);
            }
        }
        static readonly List<(string mod, Vector3 p, string where)> _loot = new();
        static readonly List<GameObject> _markers = new();
        // Moves the spawn points like the real level does, logs where each one ended up, and marks a sample for shots
        static void LootAudit()
        {
            Physics.SyncTransforms(); _loot.Clear(); int fl = 0, fu = 0, air = 0, bur = 0;
            LootPlace.ToFurniture = LootPlace.Settled = LootPlace.OnFloor = LootPlace.OffJunk = 0;
            foreach (var kv in _placed)
            {
                LootPlace.PlaceAll(kv.Value.transform, 7u); Physics.SyncTransforms();
                float fy = kv.Value.transform.position.y;
                foreach (var t in kv.Value.GetComponentsInChildren<Transform>(false))
                {
                    if (!t.name.StartsWith("FPMall loot")) continue;
                    var p = t.position; string where;
                    bool down = LootPlace.Below(p, t, out var h);
                    var ov = Physics.OverlapSphere(p + Vector3.up * 0.1f, 0.08f, ~0, QueryTriggerInteraction.Ignore).Where(c => !c.transform.IsChildOf(t)).ToArray(); bool buried = ov.Length > 0;
                    if (!down || p.y - h.point.y > 0.15f) { where = "air"; air++; }
                    else if (buried) { where = "buried in " + ov[0].name; bur++; }
                    else if (h.point.y - fy > 0.25f) { where = $"on {h.collider.name} {h.point.y - fy:0.00} m"; fu++; }
                    else { where = "floor"; fl++; }
                    Log($"loot {kv.Key} {p - kv.Value.transform.position}: {where}");
                    _loot.Add((kv.Key, p, where));
                }
            }
            Log($"loot audit: {_loot.Count} points, floor {fl}, furniture {fu}, air {air}, buried {bur} (moved to furniture {LootPlace.ToFurniture}, settled {LootPlace.Settled})");
            // sample for shots: furniture points first, then floor, spread across rooms
            var pick = _loot.OrderBy(l => l.where.StartsWith("on ") ? 0 : 1).GroupBy(l => l.mod).Select(gr => gr.First()).Take(16).ToList();
            _loot.Clear(); _loot.AddRange(pick);
            foreach (var l in _loot)   // stand-in item (ammo-box size, orange) so the reviewer sees where it lies
            {
                var m = GameObject.CreatePrimitive(PrimitiveType.Cube); m.name = "loot marker"; Object.Destroy(m.GetComponent<Collider>());
                m.transform.SetParent(_root.transform, true); m.transform.position = l.p + Vector3.up * 0.06f; m.transform.localScale = new Vector3(0.26f, 0.12f, 0.17f);
                var r = m.GetComponent<MeshRenderer>(); r.sharedMaterial = Lib.Glow("loot marker", new Color(1f, 0.45f, 0.05f), 1.5f); _markers.Add(m);
            }
        }
        static void LootCam(int k)
        {
            if (_cam == null || k >= _loot.Count) return;
            var p = _loot[k].p; Physics.SyncTransforms(); Vector3 eye = p + new Vector3(0f, 1.0f, -1.6f);
            for (int a = 0; a < 8; a++)   // a view with a clear line to the point
            {
                var e = p + Quaternion.Euler(0f, a * 45f, 0f) * new Vector3(0f, 0f, -1.6f) + Vector3.up * (1.55f - (p.y - _placed[_loot[k].mod].transform.position.y) * 0.5f);
                if (!Physics.Linecast(e, p + Vector3.up * 0.1f, ~0, QueryTriggerInteraction.Ignore)) { eye = e; break; }
            }
            _cam.transform.position = eye; _cam.transform.rotation = Quaternion.LookRotation(p - eye);
            Log($"loot cam {k}: {_loot[k].mod} {_loot[k].where}");
        }
        static string Swept(int k) { var l = _all.Where(m => Kit.InfoOf(m) != null).ToList(); return k < l.Count ? l[k] : null; }
        static void Shot(string n) { Directory.CreateDirectory(ShotDir); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, n)); }

        // ---- 撮影の条件（PLACEMENT_REQUEST 0）：カメラが物の中に無い・画面の 30% 以上が真っ黒でない・部屋の物が写っている ----
        //   満たさなければ位置を作り直す（下がる・上げる・向きを振る・部屋の中心へ寄る）。撮影は懐中電灯あり（<名>.png）となし（<名>_room.png）の 2 枚
        static string _snapName; static Light _flash; static DateTime _snapAt;
        static void Snap(List<(string, Action)> s, Action<List<(string, Action)>, int> wait, string label, Func<string> name)
        {
            s.Add((label, () => { _snapName = name(); if (_snapName == null) return; foreach (var mk in _markers) if (mk != null) mk.SetActive(_snapName.StartsWith("l_"));   /* 戦利品の目印は寄りの確認の写真だけ（採点の写真に光る箱として写っていた：r31） */ Fix(_snapName); _snapAt = DateTime.Now; Shot(_snapName); }));
            wait(s, 2);   // 続けて撮ると前の 1 枚が保存されないことがあった（Works_StripFloor_0）
            // 保存されていなければ撮り直す（走らせて最初の 1 枚が残らなかった：Start_Lobby_0）
            s.Add((label + " retry", () => { if (_snapName == null) return; var f = Path.Combine(ShotDir, _snapName); if (!File.Exists(f) || File.GetLastWriteTime(f) < _snapAt.AddSeconds(-1)) { Log($"shot retry {_snapName}"); Shot(_snapName); } }));
            wait(s, 2);
            s.Add((label + " dark", () => { if (_snapName != null && _flash != null) _flash.enabled = false; }));
            wait(s, 1);
            s.Add((label + " room", () => { if (_snapName != null) Shot(_snapName.Replace(".png", "_room.png")); }));
            wait(s, 1);
            s.Add((label + " light", () => { if (_flash != null) _flash.enabled = true; }));
        }
        public static int CamPass, CamFail;
        static readonly string[] Shell = { "wall", "floor", "ceiling", "skirting", "plug", "deck", "column", "mall tile", "shop floor", "shell", "works clad", "wainscot", "front", "slab", "glass", "soffit" };
        static bool IsShell(Transform t) { for (int up = 0; t != null && up < 3; t = t.parent, up++) { var n = t.name.ToLowerInvariant(); if (n.StartsWith("fpmall") || n.StartsWith("unit:") || n.StartsWith("chosen")) break; foreach (var w in Shell) if (n.StartsWith(w)) return true; } return false; }
        // 画面の明るさ（真っ黒でない画素の割合）。192 × 108 に縮めて描いて数える
        static float Lit(Camera cam)
        {
            var rt = RenderTexture.GetTemporary(192, 108, 24); var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(192, 108, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 192, 108), 0, 0); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32(); int n = 0;
            for (int i = 0; i < px.Length; i++) { var c = px[i]; if (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b >= 10f) n++; }
            Object.Destroy(tex); return n / (float)px.Length;
        }
        // 写っている物の割合（壁・床・天井以外に当たる視線）と、空（何にも当たらない）の割合
        static float Stuff(Camera cam)
        {
            int hit = 0, all = 0;
            for (int x = 0; x < 12; x++) for (int y = 0; y < 7; y++)
            {
                all++; var ray = cam.ViewportPointToRay(new Vector3((x + 0.5f) / 12f, (y + 0.5f) / 7f, 0f));
                if (Physics.Raycast(ray, out var h, 25f, ~0, QueryTriggerInteraction.Ignore) && !IsShell(h.transform)) hit++;
            }
            return hit / (float)all;
        }
        static bool Inside(Vector3 eye) => Physics.CheckSphere(eye, 0.18f, ~0, QueryTriggerInteraction.Ignore);
        static void Fix(string name)
        {
            if (_cam == null) return;
            var cam = _cam.GetComponent<Camera>(); var t = _cam.transform;
            Vector3 e0 = t.position, f0 = t.forward;
            // 部屋の中心（一番近い部品）
            Vector3 ctr = e0; float best = 1e9f;
            foreach (var kv in _placed) { float d = (kv.Value.transform.position - e0).sqrMagnitude; if (d < best) { best = d; ctr = kv.Value.transform.position; } }
            ctr.y = e0.y;
            var cands = new List<(Vector3 e, Vector3 f)> { (e0, f0) };
            foreach (var back in new[] { 0.6f, 1.2f }) cands.Add((e0 - new Vector3(f0.x, 0f, f0.z).normalized * back, f0));
            cands.Add((e0 + Vector3.up * 0.5f, (f0 + Vector3.down * 0.15f).normalized));
            foreach (var yaw in new[] { 30f, -30f, 60f, -60f }) cands.Add((e0, Quaternion.Euler(0f, yaw, 0f) * f0));
            foreach (var k in new[] { 0.35f, 0.7f }) { var e = Vector3.Lerp(e0, ctr, k); cands.Add((e, f0)); cands.Add((e, Quaternion.Euler(0f, 45f, 0f) * f0)); cands.Add((e, Quaternion.Euler(0f, -45f, 0f) * f0)); }
            float bs = -1f; (Vector3 e, Vector3 f) bc = cands[0]; float bl = 0f, bst = 0f; bool bin = true;
            foreach (var c in cands)
            {
                // 視点から候補までの間に壁があれば使わない（壁の向こうへ抜けない）
                if (c.e != e0 && Physics.Linecast(e0, c.e, ~0, QueryTriggerInteraction.Ignore)) continue;
                bool inside = Inside(c.e);
                t.position = c.e; t.rotation = Quaternion.LookRotation(c.f);
                float lit = Lit(cam), st = Stuff(cam);
                bool ok = !inside && lit >= 0.3f && st >= 0.1f;
                float sc = (inside ? 0f : 1f) + Mathf.Min(lit, 0.6f) + Mathf.Min(st, 0.4f);
                if (ok) { bc = c; bl = lit; bst = st; bin = false; bs = 9f; break; }
                if (sc > bs) { bs = sc; bc = c; bl = lit; bst = st; bin = inside; }
            }
            t.position = bc.e; t.rotation = Quaternion.LookRotation(bc.f);
            bool pass = !bin && bl >= 0.3f && bst >= 0.1f; if (pass) CamPass++; else CamFail++;
            Log($"camcheck {name}: {(pass ? "pass" : "FAIL")} lit {bl:0.00} stuff {bst:0.00} inside {bin} moved {(bc.e - e0).magnitude:0.0} m");
        }

        static void Place()
        {
            G1Test.PickCard();
            float y = Core.FindAll<LevelElevator>().FirstOrDefault(e => e.LevelBuilder != null)?.transform.position.y ?? 0f;
            _root = new GameObject("FPMall showcase"); _root.SetActive(false);
            var all = Kit.All; _all = all.Select(x => x.name).ToList(); _placed.Clear();
            for (int i = 0; i < all.Count; i++)
            {
                var tpl = all[i];
                var g = Object.Instantiate(tpl, _root.transform); g.name = tpl.name;
                g.transform.position = new Vector3(600f + (i % 8) * 70f, y, 600f + (i / 8) * 70f);
                foreach (var x in g.GetComponentsInChildren<EnemySpawner>(true)) Object.DestroyImmediate(x);
                foreach (var x in g.GetComponentsInChildren<LootSpawnPoint>(true)) Object.DestroyImmediate(x);
                foreach (var x in g.GetComponentsInChildren<LootableChanceItems>(true)) Object.DestroyImmediate(x);
                _placed[g.name] = g;
            }
            Compose.ForceOpen = Environment.GetEnvironmentVariable("FP_MALL_SWEEP") == "1";
            var res = Compose.Run(_root.transform, 7u, record: false);
            Compose.ForceOpen = false;
            _root.SetActive(true); Physics.SyncTransforms();
            if (Environment.GetEnvironmentVariable("FP_MALL_LEGACY") != "1") Settle.Run(_placed.Values.Select(g => g.transform));   // 落ちた物・倒れた物を物理で落とす
            _root.SetActive(false);
            foreach (var kv in _placed)
            {
                var g = kv.Value; long tris = 0; int rend = 0;
                foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true)) { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; var m = mf.sharedMesh; for (int k = 0; k < m.subMeshCount; k++) tris += m.GetIndexCount(k) / 3; rend++; }
                var lights = g.GetComponentsInChildren<Light>(true);
                var room = res.Rooms.FirstOrDefault(r => r.Name == kv.Key);
                // 数値目標と比べる値：小物（モデル・小物・デカールの数）、素材の種類、光の種類（名前の頭で分ける）
                int props = 0, decals = 0; var mats = new HashSet<string>(); var ltypes = new HashSet<string>();
                foreach (var t in g.GetComponentsInChildren<Transform>(false)) { var n = t.name; if (n.StartsWith("model ") || n.StartsWith("prop ")) props++; else if (n.StartsWith("decal ")) decals++; }
                foreach (var r in g.GetComponentsInChildren<MeshRenderer>(false)) foreach (var m in r.sharedMaterials) if (m != null) { Texture tx = null; try { tx = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture; } catch { } mats.Add(tx != null ? "t:" + tx.name : "c:" + m.name.Replace(" (Instance)", "")); }
                int texKinds = mats.Count(x => x.StartsWith("t:")); var inf = Kit.InfoOf(kv.Key); float area = inf != null ? inf.SX * inf.SZ : 0f;
                foreach (var l in g.GetComponentsInChildren<Light>(false)) ltypes.Add(l.transform.parent != null ? l.transform.parent.name.Split(' ')[0] : l.name.Split(' ')[0]);
                Log($"metrics {kv.Key}: tris {tris}, renderers {rend}, area {area:0}, props {props}, decals {decals}, textures {texKinds}, materials {mats.Count}, lighttypes {ltypes.Count}, lights {lights.Length} (shadowed {lights.Count(l => l.shadows != LightShadows.None)}), decay {room?.Decay} cats {room?.Cats.Count} [{(room != null ? string.Join(",", room.Cats) : "")}] elements {room?.Elements}");
            }
            _root.SetActive(true);
#if MALLEXPORT
            if (Environment.GetEnvironmentVariable("FP_MALL_EXPORT") is string xd && xd.Length > 0) { Physics.SyncTransforms(); MallExport.Run(xd, _placed.Values); }
#endif
            Air.OnMallFloor(true);
            if (Environment.GetEnvironmentVariable("FP_MALL_SWEEP") == "1") LootAudit();
            foreach (var c in Object.FindObjectsOfType<Canvas>()) if (c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.enabled = false; _hidden.Add(c); }
            var main = Camera.main;
            _cam = new GameObject("FPMall showcase camera");
            var cam = _cam.AddComponent<Camera>();
            cam.fieldOfView = 70f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 120f; cam.depth = 100f;
            if (main != null) { cam.cullingMask = main.cullingMask; cam.fieldOfView = main.fieldOfView; }
            try
            {
                var d = cam.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true;
                var md = main != null ? main.GetUniversalAdditionalCameraData() : null;
                if (md != null) { d.volumeLayerMask = md.volumeLayerMask; d.antialiasing = md.antialiasing; }
            }
            catch (Exception e) { Log("camera data: " + e.Message); }
            // 比較の条件をそろえる：参考画像は懐中電灯を点けて撮られている。ゲームの懐中電灯の光をそのまま写してカメラに付ける
            try
            {
                Light src = null;
                foreach (var f in Object.FindObjectsOfType<Il2Cpp.Flashlight>(true)) { src = f.GetComponentInChildren<Light>(true); if (src != null) break; }
                var fl = new GameObject("FPMall showcase flashlight"); fl.transform.SetParent(_cam.transform, false); fl.transform.localPosition = new Vector3(0.25f, -0.2f, 0f);
                var l = fl.AddComponent<Light>(); l.type = LightType.Spot; _flash = l;
                if (src != null) { l.spotAngle = src.spotAngle; l.innerSpotAngle = src.innerSpotAngle; l.range = src.range; l.intensity = src.intensity; l.color = src.color; l.cookie = src.cookie; l.shadows = src.shadows; }
                else { l.spotAngle = 45f; l.range = 25f; l.intensity = 6f; l.color = new Color(1f, 0.96f, 0.9f); l.shadows = LightShadows.Soft; }
                Log($"showcase flashlight from the game {(src != null)}: angle {l.spotAngle:0}, range {l.range:0}, intensity {l.intensity:0.0}, shadows {l.shadows}");
            }
            catch (Exception e) { Log("flashlight: " + e.Message); }
            Log($"showcase placed {all.Count} modules at y {y:0.0}, fov {cam.fieldOfView:0}, hidden canvases {_hidden.Count}");
        }
        // 3 構図（部品の中の座標）：0 入口からの全景、1 入口から一番遠い角からの全景、2 見どころ（中心に近い一番大きな大物）の接写
        static (Vector3 eye, Vector3 at) Pose3(string mod, int b)
        {
            var inf = Kit.InfoOf(mod); float hx = inf.SX / 2f, hz = inf.SZ / 2f;
            var (side, off) = inf.Cons.Count > 0 ? inf.Cons[0] : (Kit.Side.W, 0f);
            Vector3 door = side switch { Kit.Side.N => new Vector3(off, 0f, hz), Kit.Side.S => new Vector3(off, 0f, -hz), Kit.Side.E => new Vector3(hx, 0f, off), _ => new Vector3(-hx, 0f, off) };
            var inward = new Vector3(-Mathf.Sign(door.x) * (Mathf.Abs(door.x) >= hx - 0.01f ? 1f : 0f), 0f, -Mathf.Sign(door.z) * (Mathf.Abs(door.z) >= hz - 0.01f ? 1f : 0f));
            if (b == 0) { var e = door + inward * 1.2f; e.y = 1.7f; var t = -door * 0.6f; t.y = 1.3f; return (e, t); }
            _placed.TryGetValue(mod, out var gm);
            // 視点が物の中でなく、見る先までの見通しが 7 割以上ある（柱・壁の前に立たない）
            bool Clear(Vector3 le, Vector3 la)
            {
                if (gm == null) return true; var we = gm.transform.TransformPoint(le); var wa = gm.transform.TransformPoint(la);
                if (Physics.CheckSphere(we, 0.3f, ~0, QueryTriggerInteraction.Ignore)) return false;
                // 当たりのない物（植木の葉など）の中にも立たない
                foreach (var r in gm.GetComponentsInChildren<Renderer>(false)) { if (!r.enabled || r is ParticleSystemRenderer) continue; var rb = r.bounds; if (rb.size.y > 3.5f || Mathf.Max(rb.size.x, rb.size.z) > 6f) continue; rb.Expand(0.5f); if (rb.Contains(we)) return false; }
                float d = Vector3.Distance(we, wa); return !Physics.Raycast(we, (wa - we).normalized, out var h, d * 0.7f, ~0, QueryTriggerInteraction.Ignore);
            }
            if (b == 1)
            {
                Vector3 best = Vector3.zero; float bd = -1f; var ctr = new Vector3(0f, 1.2f, 0f);
                // 角に寄りすぎると横の壁が画面の半分を埋める（r26）：部屋の大きさの 3〜4 割ほど内側から
                foreach (var ins in new[] { 0.35f, 0.45f, 0.25f, 0.55f })
                {
                    foreach (var cx in new[] { -1f, 1f }) foreach (var cz in new[] { -1f, 1f })
                        {
                            var c = new Vector3(cx * (hx - Mathf.Max(1.2f, hx * ins)), 1.7f, cz * (hz - Mathf.Max(1.2f, hz * ins))); float d = (new Vector3(c.x, 0f, c.z) - door).sqrMagnitude;
                            if (d > bd && Clear(c, ctr)) { bd = d; best = c; }
                        }
                    if (bd > 0f) break;
                }
                if (bd < 0f) { best = new Vector3(-door.x * 0.6f, 1.7f, -door.z * 0.6f); }
                return (best, ctr);
            }
            // 見どころ：部屋の内側 80% にある大物のうち、一番大きい物
            Vector3 tc = Vector3.zero; float bv = -1f;
            if (_placed.TryGetValue(mod, out var g))
                foreach (var t in g.GetComponentsInChildren<Transform>(false))
                {
                    var tag = Settle.TagOf(t); if (tag != "f" && tag != "t") continue;
                    var rs = t.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) continue;
                    var bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
                    var lc = g.transform.InverseTransformPoint(bb.center);
                    if (Mathf.Abs(lc.x) > hx * 0.8f || Mathf.Abs(lc.z) > hz * 0.8f || Mathf.Max(bb.size.x, bb.size.z) < 0.8f) continue;
                    float v = bb.size.x * bb.size.y * bb.size.z; if (v > bv) { bv = v; tc = lc; }
                }
            var dir = (new Vector3(0f, 0f, 0f) - tc); dir.y = 0f; if (dir.sqrMagnitude < 0.25f) dir = inward; dir.Normalize();
            var at = tc; at.y = Mathf.Max(0.8f, tc.y);
            // 見どころの前に何もない向きを探す（部屋の中心の側から順に 45 度ずつ）
            foreach (var yaw in new[] { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f })
                foreach (var dist in new[] { 2.8f, 3.6f, 2.2f })
                {
                    var e = tc + Quaternion.Euler(0f, yaw, 0f) * dir * dist; e.y = 1.6f;
                    if (Mathf.Abs(e.x) > hx - 0.4f || Mathf.Abs(e.z) > hz - 0.4f) continue;
                    if (Clear(e, at)) return (e, at);
                }
            var eye = tc + dir * 2.8f; eye.y = 1.6f;
            return (eye, at);
        }
        static void Cam(string mod, Vector3 eye, Vector3 at)
        {
            if (_cam == null || !_placed.TryGetValue(mod, out var g)) { Log("no module " + mod); return; }
            var o = g.transform.position;
            _cam.transform.position = o + eye; _cam.transform.rotation = Quaternion.LookRotation(at - eye);
        }
        // 棚の 1 区画を見る：区画（cc0 bl2_gondola_*）の正面は区画の +Z。b=0 正面 2.4 m、1 斜め 1.6 m、2 値札の接写 0.7 m
        static void GondolaCam(string mod, int b)
        {
            if (_cam == null || !_placed.TryGetValue(mod, out var g)) { Log("no module " + mod); return; }
            var mods = g.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("cc0 bl2_gondola_s") && !t.name.Contains("_lod")).ToList();
            if (mods.Count == 0) { Log("no gondola in " + mod); return; }
            // 区画の座標（背面が原点、正面は +Z、上は +Y）で決める。b=0 正面 2.2 m、1 斜め、2 値札の接写
            Vector3 le = b == 0 ? new Vector3(0.2f, 1.35f, 2.4f) : b == 1 ? new Vector3(1.1f, 1.3f, 1.6f) : new Vector3(0.12f, 1.12f, 0.95f);
            Vector3 la = b == 0 ? new Vector3(0f, 0.95f, 0.2f) : b == 1 ? new Vector3(-0.2f, 0.95f, 0.25f) : new Vector3(0f, 0.9f, 0.42f);
            Transform best = null;
            foreach (var m in mods.OrderBy(t => Mathf.Abs(mods.IndexOf(t) - mods.Count / 2)))
            {
                var eye0 = m.TransformPoint(le); var at0 = m.TransformPoint(la);
                if (!Physics.Linecast(eye0, at0, out var hit) || hit.transform.IsChildOf(m) || hit.transform == m) { best = m; break; }
            }
            best ??= mods[mods.Count / 2];
            // 親の拡大縮小に左右されないよう、高さは床（模型の一番下）からの m、前後は区画の正面の向きで測る（r32 は見上げる絵になった）
            var bb = best.GetComponent<Renderer>().bounds; float fy = bb.min.y;
            Vector3 fw = best.forward; fw.y = 0f; fw.Normalize(); Vector3 rt = Vector3.Cross(Vector3.up, fw);
            Vector3 org = new Vector3(best.position.x, fy, best.position.z);
            Vector3 W(Vector3 v) => org + rt * v.x + Vector3.up * v.y + fw * v.z;
            var eye = W(le); var at = W(la);
            Log($"gondola cam {mod}.{b}: floor {fy:F2} top {bb.max.y:F2} pos {best.position} lossy {best.lossyScale} eye {eye} at {at}");
            _cam.transform.position = eye; _cam.transform.rotation = Quaternion.LookRotation(at - eye);
            Log($"gondola cam {mod}.{b}: {best.name} of {mods.Count}");
        }
        // 一覧用：部屋の隅（入口のない側）から中心を見る
        static void ContactCam(string mod)
        {
            var i = Kit.InfoOf(mod); if (i == null) return;
            var eye = new Vector3(-i.SX / 2f + 1.2f, 1.7f, -i.SZ / 2f + 1.2f);
            var at = new Vector3(i.SX * 0.1f, 1.3f, i.SZ * 0.1f);
            Cam(mod, eye, at);
        }
        static System.Collections.IEnumerator Frames()
        {
            Cam(Plan[0].mod, Plan[0].poses[0].eye, Plan[0].poses[0].at);
            var dts = new List<float>();
            for (int i = 0; i < 240; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
            dts.Sort(); float avg = dts.Average(), p99 = dts[(int)(dts.Count * 0.99f)];
            Log($"frames atrium view: avg {avg:0.0} ms ({1000f / avg:0} fps), 1% low {p99:0.0} ms ({1000f / p99:0} fps)");
        }
        // ---- アセットの単体撮影（FIX_REQUEST 4）：置いた部品の中の物（置き方の印のある物）を名前ごとに 1 つ選び、
        //   遠くの無地の撮影部屋に複製して、斜め前から 1 枚撮る（a_<番号>_<名前>.png）。一覧は shots/asset_index.txt
        static readonly List<(string name, Transform src, int count, string mods)> _assets = new();
        static GameObject _studio, _shown;
        public static string AssetBase(string n)
        {
            int k = n.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) n = n.Substring(0, k);
            n = n.Replace("(Clone)", "").Trim(); n = System.Text.RegularExpressions.Regex.Replace(n, @"\s*\(\d+\)$", "");
            foreach (var pre in new[] { "prop loot ", "prop ", "model ", "cc0 " }) if (n.StartsWith(pre)) { n = n.Substring(pre.Length); break; }
            return n.Trim();
        }
        static void AssetCollect()
        {
            _assets.Clear(); var seen = new Dictionary<string, int>(); var mods = new Dictionary<string, HashSet<string>>();
            void Walk(Transform t, string mod)
            {
                for (int i = 0; i < t.childCount; i++)
                {
                    var c = t.GetChild(i);
                    if (Settle.TagOf(c) != null)
                    {
                        var n = AssetBase(c.name); if (n.Length == 0 || n.StartsWith("d:")) continue;
                        if (!seen.ContainsKey(n)) { seen[n] = _assets.Count; _assets.Add((n, c, 0, "")); mods[n] = new HashSet<string>(); }
                        var e = _assets[seen[n]]; _assets[seen[n]] = (e.name, e.src, e.count + 1, e.mods); mods[n].Add(mod);
                    }
                    else Walk(c, mod);
                }
            }
            foreach (var kv in _placed) Walk(kv.Value.transform, kv.Key);
            // 本編の他のマップの物（候補）も撮る：FP_MALL_PROPLIST＝名前の一覧のファイル（ユーザーの指示 2026-12-06：ゲームの物を流用）
            var pl = Environment.GetEnvironmentVariable("FP_MALL_PROPLIST");
            if (!string.IsNullOrEmpty(pl) && File.Exists(pl))
            {
                var hold = new GameObject("FPMall prop candidates"); hold.transform.position = new Vector3(-1500f, -500f, -1500f);
                foreach (var raw in File.ReadAllLines(pl))
                {
                    var n = raw.Trim(); if (n.Length == 0 || n.StartsWith("#")) continue;
                    var key = "game " + n; if (seen.ContainsKey(key)) continue;
                    var go = Lib.Prop(hold, hold, n, Vector3.zero); if (go == null) { Log($"prop candidate missing: {n}"); continue; }
                    go.SetActive(false); seen[key] = _assets.Count; _assets.Add((key, go.transform, 0, "")); mods[key] = new HashSet<string> { "game" };
                }
            }
            for (int i = 0; i < _assets.Count; i++) { var e = _assets[i]; _assets[i] = (e.name, e.src, e.count, string.Join(" ", mods[e.name].OrderBy(x => x))); }
            Directory.CreateDirectory(ShotDir);
            string Size(Transform t) { var rs = t.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return "-"; var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return $"{b.size.x:0.00}x{b.size.y:0.00}x{b.size.z:0.00}"; }
            File.WriteAllLines(Path.Combine(ShotDir, "asset_index.txt"), _assets.Select((e, i) => $"{i:000}	{e.name}	{e.count}	{Size(e.src)}	{e.mods}"));
            Log($"assets: {_assets.Count}");
            // 大型オブジェクトの基準（FIX_REQUEST 3）：本編のプレイヤーの身長
            { var fps = Refs.Fps; var cc = fps != null ? fps.GetComponent<CharacterController>() : null; var cam = Camera.main; Log($"player height: controller {(cc != null ? cc.height : -1f):0.00} m, eye {(fps != null && cam != null ? cam.transform.position.y - fps.transform.position.y + (cc != null ? cc.height / 2f - cc.center.y : 0f) : -1f):0.00} m"); }
            // 撮影部屋：12 × 12 m、無地の床と 2 面の壁、キーライトと補助光
            float y = Core.FindAll<LevelElevator>().FirstOrDefault(e => e.LevelBuilder != null)?.transform.position.y ?? 0f;
            _studio = new GameObject("FPMall asset studio"); _studio.transform.position = new Vector3(-1500f, y, -1500f);
            var grey = Lib.M("brushed_concrete", new Color(0.55f, 0.55f, 0.54f));
            void Box(string n, Vector3 c, Vector3 sz) { var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = n; b.transform.SetParent(_studio.transform, false); b.transform.localPosition = c; b.transform.localScale = sz; b.GetComponent<Renderer>().sharedMaterial = grey; }
            // 閉じた箱（空が写らない）。照明は斜め上からの平行光（影あり）と、弱い補助光 4 つ（明るさのむら＝丸い光の溜まりを作らない）
            Box("studio floor", new Vector3(0f, -0.1f, 0f), new Vector3(14f, 0.2f, 14f)); Box("studio ceiling", new Vector3(0f, 7.1f, 0f), new Vector3(14f, 0.2f, 14f));
            Box("studio wall n", new Vector3(0f, 3.5f, 7f), new Vector3(14f, 7f, 0.2f)); Box("studio wall e", new Vector3(7f, 3.5f, 0f), new Vector3(0.2f, 7f, 14f));
            Box("studio wall s", new Vector3(0f, 3.5f, -7f), new Vector3(14f, 7f, 0.2f)); Box("studio wall w", new Vector3(-7f, 3.5f, 0f), new Vector3(0.2f, 7f, 14f));
            { var go = new GameObject("studio sun"); go.transform.SetParent(_studio.transform, false); go.transform.rotation = Quaternion.Euler(50f, 20f, 0f); var l = go.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.1f; l.color = new Color(1f, 0.97f, 0.92f); l.shadows = LightShadows.Soft; _studioSun = l; }
            void L(Vector3 p, float r, float it) { var go = new GameObject("studio light"); go.transform.SetParent(_studio.transform, false); go.transform.localPosition = p; var l = go.AddComponent<Light>(); l.type = LightType.Point; l.range = r; l.intensity = it; l.color = new Color(0.95f, 0.97f, 1f); l.shadows = LightShadows.None; }
            L(new Vector3(-5f, 5f, -5f), 18f, 0.6f); L(new Vector3(5f, 5f, -5f), 18f, 0.5f); L(new Vector3(-5f, 5f, 5f), 18f, 0.4f); L(new Vector3(0f, 1.2f, -5f), 12f, 0.35f);
        }
        static void AssetShow(int k)
        {
            if (_shown != null) { Object.Destroy(_shown); _shown = null; }
            if (k >= _assets.Count || _studio == null || _cam == null) return;
            var src = _assets[k].src; if (src == null) return;
            var g = Object.Instantiate(src.gameObject, _studio.transform); g.SetActive(true); _shown = g;
            foreach (var rb in g.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            { var m = src; while (m.parent != null && m.parent.name != "FPMall showcase") m = m.parent; g.transform.rotation = Quaternion.Inverse(m.rotation) * src.rotation; }   // 部品の中での向きのまま
            Physics.SyncTransforms();
            var rs = g.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray(); if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var st = _studio.transform.position; bool ceil = Settle.TagOf(src) == "c";
            g.transform.position += new Vector3(st.x - b.center.x, st.y + (ceil ? 2.2f : 0f) - b.min.y, st.z - b.center.z);
            Physics.SyncTransforms(); b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            // 画面いっぱいに写す：外接球が画角に収まる距離（画角 35 度）
            var cm = _cam.GetComponent<Camera>(); if (cm != null) { if (_camFov < 0f) _camFov = cm.fieldOfView; cm.fieldOfView = 35f; cm.nearClipPlane = 0.03f; }
            float rad = Mathf.Max(0.15f, b.extents.magnitude), d = rad / Mathf.Sin(17.5f * Mathf.Deg2Rad) * 1.08f;
            var dir = Quaternion.Euler(22f, 35f, 0f) * Vector3.forward;   // 左手前の斜め上から、奥の 2 面の壁の角へ向けて
            _cam.transform.position = b.center - dir * d; _cam.transform.rotation = Quaternion.LookRotation(dir);
            if (_flash != null) _flash.enabled = false;
        }
        // 手順は 1 つ約 1.5 秒なので、撮影は 1 本のコルーチンで回す（1 枚 約 0.4 秒）。手順の側は終わりを待つだけ
        static bool _assetDone; static float _camFov = -1f; static Light _studioSun;
        static System.Collections.IEnumerator AssetRun()
        {
            _assetDone = false;
            for (int k = 0; k < _assets.Count; k++)
            {
                AssetShow(k);
                for (int f = 0; f < 3; f++) yield return null;
                var n = System.Text.RegularExpressions.Regex.Replace(_assets[k].name, @"[^A-Za-z0-9_\-]+", "_");
                Shot($"a_{k:000}_{n}.png");
                float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 0.35f) yield return null;
            }
            if (_shown != null) Object.Destroy(_shown); if (_studio != null) Object.Destroy(_studio);
            { var cm = _cam != null ? _cam.GetComponent<Camera>() : null; if (cm != null && _camFov > 0f) cm.fieldOfView = _camFov; }
            Log($"assets shot: {_assets.Count}"); _assetDone = true;
        }
        static void AssetSteps(List<(string, Action)> s, Action<List<(string, Action)>, int> wait)
        {
            s.Add(("asset collect", AssetCollect));
            wait(s, 2);
            s.Add(("asset run", () => MelonLoader.MelonCoroutines.Start(AssetRun())));
            wait(s, 150);   // 約 220 秒（300 点まで）
            s.Add(("asset end", () => { if (!_assetDone) Log("assets: not finished in time"); }));
        }
        // ---- エスカレーターの確認（FIX_REQUEST 2）：撮影 4 枚（上から・横から・下の乗り口・上の乗り口）と、プレイヤーを下の階から上の階まで歩かせる自動テスト ----
        //   模型の局所座標：原点が下の端、-z へ上る。上の乗り口の板の中心 (0, 4.4, -8.4)、上の端 -9.0
        static Transform Esc()
        {
            if (!_placed.TryGetValue(_escRoom, out var g)) { Log("esc: no " + _escRoom); return null; }
            var e = g.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == _escName); if (e == null) Log("esc: no " + _escName); return e;
        }
        static string _escRoom = "Atrium_Skylight", _escName = "escalator 0";
        static float _escFov = -1f;
        static void EscCam(int b)
        {
            var e = Esc(); if (e == null || _cam == null) return; _root.SetActive(true);
            // 模型の向き：下の乗り口が原点、上り方向は -Z、上の乗り口は z 約 -9.6・高さ 4.4（歩行のテストと同じ）
            Vector3 lo = e.position, hi = e.TransformPoint(new Vector3(0f, 4.4f, -9.0f)), up = Vector3.up;
            var dir = hi - lo; dir.y = 0f; dir.Normalize(); var c = (lo + hi) / 2f; var side = Vector3.Cross(up, dir);
            // 横は壁に当たらない側を選ぶ
            float Free(Vector3 from, Vector3 d, float max) => Physics.Raycast(from, d, out var h, max, ~0, QueryTriggerInteraction.Ignore) ? h.distance : max;
            if (Free(c + up * 0.5f, -side, 12f) > Free(c + up * 0.5f, side, 12f)) side = -side;
            float sd = Mathf.Min(9f, Free(c + up * 0.5f, side, 12f) - 0.4f);
            Vector3 eye, at;
            switch (b)
            {
                case 0: eye = hi + dir * 3.5f + up * 4.5f + side * 1.2f; at = c + up * 0.5f; break;          // 上の階の上から見下ろす（上の乗り口と床のつながり）
                case 1: eye = c + side * sd + up * 3.6f; at = c + up * 1.6f; break;                             // 横から、回廊の床より少し上の高さ（下からだと回廊の床が影の帯になり、上の乗り口が宙に浮いて見えた：verify）
                case 2: eye = lo - dir * 3.0f + up * 1.6f; at = hi + up * 1.0f; break;                          // 下の乗り口に立った視点
                case 3: eye = hi + dir * 2.4f + up * 2.6f + side * 0.7f; at = c + up * 0.4f; break;             // 上の階から乗り口ごしに下りの段を見下ろす（目の高さでは段が床の端に隠れた）
                case 4: eye = c + up * 9f + dir * 0.01f; at = c; break;                                         // 真上から（平面図：上の乗り口と床の重なり）
                case 6: eye = lo + side * 3.2f + dir * 1.5f + up * 1.65f; at = hi + up * 0.3f; break;   // play1 3：1 階に立って上の端を見上げる（プレイヤーの目）
                case 7: eye = hi + dir * 3.5f + side * 1.2f + up * 1.65f; at = hi - dir * 1.5f; break;                   // 上の階に立って下りの口を見る
                default: eye = hi + side * 3.5f + up * 1.2f - dir * 0.5f; at = hi - dir * 0.3f; break;          // 上の階の高さで横から乗り口のつなぎ目
            }
            var cm = _cam.GetComponent<Camera>();
            if (cm != null) { if (_escFov < 0f) _escFov = cm.fieldOfView; cm.fieldOfView = b == 1 ? Mathf.Clamp(2f * Mathf.Atan(((hi - lo).magnitude / 2f + 1.5f) / Mathf.Max(1f, sd)) * Mathf.Rad2Deg, 50f, 100f) : _escFov; }
            Log($"esc cam {b}: lo {e.InverseTransformPoint(lo)}, hi {e.InverseTransformPoint(hi)}, eye {e.InverseTransformPoint(eye)}, side free {sd:0.0} m, fov {(cm != null ? cm.fieldOfView : 0f):0}");
            _cam.transform.position = eye; _cam.transform.rotation = Quaternion.LookRotation(at - eye);
        }
        static Vector3 _escBack; static bool _escDone;
        static System.Collections.IEnumerator EscWalk()
        {
            _escDone = false;
            // play1 11/3：テストは escalator 0 だけだった。3 基とも（吹き抜けの 2 基・崩れた吹き抜けの 1 基）歩かせ、当たりの箱も記録する
            foreach (var (room, nm) in new[] { ("Atrium_Skylight", "escalator 0"), ("Atrium_Skylight", "escalator 1") })
            {
                Transform e = null; if (_placed.TryGetValue(room, out var rg)) e = rg.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == nm);
                var fps = Refs.Fps; var cc = fps != null ? fps.GetComponent<CharacterController>() : null;
                if (e == null || cc == null) { Core.Log($"[test] CHECK escalator walk {nm}: FAIL (no escalator or player)"); continue; }
                _root.SetActive(true); Physics.SyncTransforms();
                foreach (var c in e.GetComponentsInChildren<Collider>(true)) { var bc = c as BoxCollider; Log($"esc collider {nm}: {c.name} {(bc != null ? bc.size.ToString() : c.GetType().Name)}"); }
                var em = Audit.EscMeshErrors(e, out var emi); Core.Log($"[test] CHECK escalator mesh {nm}: visible model touches both floors and matches its collider ({emi}{(em.Count > 0 ? "; " + string.Join("; ", em) : "")}): {(em.Count == 0 ? "PASS" : "FAIL")}");
                _escBack = fps.transform.position;
                cc.enabled = false; fps.transform.position = e.TransformPoint(new Vector3(0f, 0.05f, 1.2f)) + Vector3.up * (cc.height / 2f - cc.center.y + 0.05f); cc.enabled = true;
                var dir = e.TransformDirection(Vector3.back); dir.y = 0f; dir.Normalize();
                float t = 0f, startY = cc.bounds.min.y;
                while (t < 9f)
                {
                    cc.Move((dir * 2.2f + Vector3.down * 4f) * Time.deltaTime); t += Time.deltaTime;
                    if (e.InverseTransformPoint(fps.transform.position).z < -11f) break;   // 回廊の上まで来た
                    yield return null;
                }
                for (int i = 0; i < 20; i++) { cc.Move(Vector3.down * 4f * Time.deltaTime); yield return null; }
                float feet = cc.bounds.min.y - e.position.y; var lp = e.InverseTransformPoint(fps.transform.position);
                bool onTop = Physics.Raycast(fps.transform.position, Vector3.down, out var h, 3f, ~0, QueryTriggerInteraction.Ignore);
                Log($"esc walk {nm}: start feet {startY - e.position.y:0.00}, end feet {feet:0.00} m, local z {lp.z:0.00}, ground {(onTop ? h.transform.name : "none")} at {(onTop ? h.point.y - e.position.y : -1f):0.00}, {t:0.0} s, slope limit {cc.slopeLimit:0}, step {cc.stepOffset:0.00}");
                Core.Log($"[test] CHECK escalator walk {nm}: lower floor -> upper floor (feet {feet:0.00} m, want 4.40 ±0.15, past the top landing): {(Mathf.Abs(feet - 4.4f) < 0.15f && lp.z < -9.2f && onTop && !h.transform.IsChildOf(e) ? "PASS" : "FAIL")}");
                cc.enabled = false; fps.transform.position = _escBack; cc.enabled = true;
                yield return null;
            }
            _escDone = true;
        }
        static void EscSteps(List<(string, Action)> s, Action<List<(string, Action)>, int> wait)
        {
            foreach (var (rm, en, pre) in new[] { ("Atrium_Skylight", "escalator 0", "esc"), ("Atrium_Skylight", "escalator 1", "esc1") })
            for (int b = 0; b < 8; b++)
            {
                int k = b; string[] nm = { "above", "side", "bottom", "top", "plan", "landing", "player", "upstairs" };
                s.Add(($"{pre} cam {k}", () => { _escRoom = rm; _escName = en; EscCam(k); }));
                wait(s, 3);
                s.Add(($"{pre} shot {k}", () => { if (_flash != null) _flash.enabled = true; Shot($"{pre}_{nm[k]}.png"); }));
                wait(s, 2);
                s.Add(($"{pre} shot {k} room", () => { if (_flash != null) _flash.enabled = false; Shot($"{pre}_{nm[k]}_room.png"); }));
                wait(s, 2);
            }
            s.Add(("esc walk", () => MelonLoader.MelonCoroutines.Start(EscWalk())));
            wait(s, 24);   // 手順 1 つ約 1.5 秒：歩行は 1 基 最大 9 秒 × 3 基
            s.Add(("esc done", () => { if (!_escDone) Log("esc walk: not finished in time"); }));
        }
        static void Clean()
        {
            Log($"camcheck summary: pass {CamPass}, fail {CamFail}");
            if (_cam != null) Object.Destroy(_cam);
            if (_root != null) Object.Destroy(_root);
            foreach (var c in _hidden) if (c != null) c.enabled = true;
            _hidden.Clear();
        }
    }
}

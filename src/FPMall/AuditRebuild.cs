using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FPMall
{
    // 作り直しの自動チェック（REBUILD_REQUEST 7）。部屋パターン方式（Kit.Patterns）のときだけ
    public static partial class Audit
    {
        // 床の真ん中に置いてよい物（通路の中心軸のキオスク・ベンチ列、柱まわりの植木、案内板、エスカレーター）
        //   cover：見通しを切るために決めて置いた遮蔽物（PatCover）。food_table：フードコートの固定の机の列
        public static readonly string[] Centered = { "kiosk", "bench", "escalator", "Plant", "planter", "directory", "column", "pillar", "fountain", "info desk", "cover ", "food_table", "ad_board", "Service_Lamp" };   // 広告板・作業灯は通路や作業場の真ん中に単独で立つ物

        static bool LootChild(Transform t) { for (var p = t; p != null; p = p.parent) { if (p.name.StartsWith("FPMall loot")) return true; if (p.GetComponent<Il2Cpp.LootableItem>() != null) return true; } return false; }
        static Bounds? RB(Transform t)
        {
            Bounds? b = null;
            foreach (var r in t.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf != null && Settle.IsDecal(mf)) continue;
                if (LootChild(r.transform)) continue;
                if (b == null) b = r.bounds; else { var x = b.Value; x.Encapsulate(r.bounds); b = x; }
            }
            return b;
        }

        // 見えるエスカレーターの形：下の端が 1 階の床に、上の端が回廊の床に 0.3 m 以上重なり、板の上面と床の差が 2 cm 以内。段の上を横切る板がなく、当たりの斜面が段の角から 6 cm 以内
        public static List<string> EscMeshErrors(Transform e, out string info)
        {
            var bad = new List<string>(); info = "no mesh";
            var mf = e.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).OrderByDescending(m => m.sharedMesh.vertexCount).FirstOrDefault();
            if (mf == null) { bad.Add("no visible mesh"); return bad; }
            var m = e.worldToLocalMatrix * mf.transform.localToWorldMatrix; Vector3[] vs = mf.sharedMesh.vertices; var ps = new List<Vector3>(vs.Length);
            foreach (var v in vs) ps.Add(m.MultiplyPoint3x4(v));
            float zmin = ps.Min(p => p.z), zmax = ps.Max(p => p.z);
            // 乗り口の板の上面：端から 0.35〜0.6 m の所で、真ん中（x = 0 の左右 0.4 m）をまたぐ上向きの三角形の一番高い所
            int[] tri = mf.sharedMesh.triangles;
            float PlateTop(float z) { float y = -9f; for (int i = 0; i + 2 < tri.Length; i += 3) { var a = ps[tri[i]]; var b = ps[tri[i + 1]]; var c = ps[tri[i + 2]]; if (Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > z || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < z) continue; if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > 0.05f || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < -0.05f) continue; y = Mathf.Max(y, Mathf.Max(a.y, Mathf.Max(b.y, c.y))); } return y; }
            float lowTop = PlateTop(zmax - 0.45f), highTop = PlateTop(zmin + 0.45f);
            // 段より上に出た物：段の角を結ぶ線より 12 cm 以上高い三角形が、左右（x の符号）をまたぐ（側板・手すりは片側だけなので入らない）
            int over = 0;
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                var a = ps[tri[i]]; var b = ps[tri[i + 1]]; var c = ps[tri[i + 2]];
                if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > -0.4f || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < 0.4f) continue;
                foreach (var p in new[] { a, b, c }) if (p.z < zmax - 1.0f && p.z > zmin + 1.4f && p.y > 0.216f + (zmax - 0.012f - 1.2f - p.z) / 1.5f + 0.12f) { over++; break; }
            }
            info = $"mesh z {zmax:0.00}..{zmin:0.00}, landing tops {lowTop:0.000}/{highTop:0.000}, plates above the steps {over}";
            if (over > 0) bad.Add($"{over} triangles stick out above the steps");
            foreach (var (z, top, label) in new[] { (zmax - 0.35f, lowTop, "bottom"), (zmin + 0.45f, highTop, "top") })
            {
                var w = e.TransformPoint(new Vector3(0f, top, z));
                var fl = Physics.RaycastAll(w + Vector3.up * 0.5f, Vector3.down, 1.2f, ~0, QueryTriggerInteraction.Ignore).Where(h => !h.transform.IsChildOf(e)).OrderBy(h => h.distance).ToList();
                if (fl.Count == 0) { bad.Add($"{label} end of the visible mesh is not over a floor"); info += $", {label}: no floor"; continue; }
                float d = w.y - fl[0].point.y; info += $", {label} {d * 100f:0.0} cm above {fl[0].transform.name}";
                if (Mathf.Abs(d) > 0.02f) bad.Add($"{label} plate {d * 100f:0.0} cm from {fl[0].transform.name}");
            }
            // 当たり：段の角ごとに、上から落とした線が角の高さ ±6 cm で当たる
            float worst = 0f;
            for (int i = 0; i < 21; i++)
            {
                float z = zmax - 0.012f - 1.21f - 0.3f * i, y = 0.216f + 0.2f * i;
                var w = e.TransformPoint(new Vector3(0f, y, z));
                var h = Physics.RaycastAll(w + Vector3.up * 1f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore).Where(x => x.transform.IsChildOf(e)).OrderBy(x => x.distance).ToList();
                worst = Mathf.Max(worst, h.Count == 0 ? 9f : Mathf.Abs(h[0].point.y - w.y));
            }
            info += $", collider to step nose max {worst * 100f:0.0} cm";
            if (worst > 0.06f) bad.Add($"walk collider is {worst * 100f:0} cm from the visible steps");
            return bad;
        }
        static void EscMesh(Transform room, Transform e) { foreach (var x in EscMeshErrors(e, out _)) V("escalator", room.name, e.name, x); }

        static void CheckRebuild(Transform room, Kit.Info info, List<Transform> items)
        {
            float fy = room.position.y, hx = info.SX / 2f, hz = info.SZ / 2f;
            var kind = Kit.KindOf(room.name);
            // ---- エスカレーター：上下の乗り口の板と、その先の床の高さの差 2 cm 以内、上がった先がふさがっていない ----
            foreach (var e in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("escalator ")))
            {
                // 座標を仮定せず、見えるメッシュの頂点で測る（play1 3：仮定の座標だけを見て、見える模型が 4.5 m ずれているのを見逃した）
                EscMesh(room, e);
                foreach (var (plate, beyond, label) in new[] { (new Vector3(0f, 0.045f, -0.6f), new Vector3(0f, 0f, 0.3f), "bottom"), (new Vector3(0f, 4.445f, -8.4f), new Vector3(0f, 4.4f, -9.3f), "top") })
                {
                    var pw = e.TransformPoint(plate); var bw = e.TransformPoint(beyond);
                    var hits = Physics.RaycastAll(bw + Vector3.up * 0.6f, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore).Where(h => !h.transform.IsChildOf(e)).OrderBy(h => h.distance).ToList();
                    if (hits.Count == 0) { V("escalator", room.name, e.name, $"{label}: no floor beyond the landing"); continue; }
                    float gap = Mathf.Abs(pw.y - hits[0].point.y);
                    if (gap > 0.02f) V("escalator", room.name, e.name, $"{label}: landing {gap * 100f:0.0} cm from the floor ({hits[0].transform.name} at {hits[0].point.y - fy:0.000}, plate {pw.y - fy:0.000})");
                    if (label == "top")
                    {
                        var dir = e.TransformDirection(Vector3.back);
                        foreach (var hy in new[] { 0.3f, 0.9f })
                            foreach (var h in Physics.RaycastAll(pw + Vector3.up * hy, dir, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                                if (!h.transform.IsChildOf(e)) { V("escalator", room.name, e.name, $"top blocked by {h.transform.name}"); goto done; }
                        done:;
                    }
                }
            }
            // ---- 大物：向き（格子に 0/90/180/270 ±2 度、倒れた物＝d は除く）と、床の真ん中の孤立物 ----
            var big = new List<(Transform t, Bounds b)>(); var fixedBig = new List<Bounds>();
            foreach (var t in items)
            {
                var tg = Settle.TagOf(t); if (tg != "f" && tg != "t" && tg != "x") continue;
                var b = RB(t); if (b == null) continue;
                if (Mathf.Max(b.Value.size.x, b.Value.size.z) < 0.6f || b.Value.size.y < 0.4f) continue;
                if (tg == "x") { fixedBig.Add(b.Value); continue; }   // 決めて置いた大物（窓口のカウンターなど）も「隣の物」に数える
                big.Add((t, b.Value));
                if (Vector3.Angle(t.up, room.up) < 5f)
                {
                    var f = room.InverseTransformDirection(t.forward); f.y = 0f;
                    if (f.sqrMagnitude > 1e-4f) { float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, d = Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Round(yaw / 90f) * 90f)); if (d > 2f) V("orient", room.name, BaseName(t), $"{d:0} deg off the grid"); }
                }
            }
            var cols = room.GetComponentsInChildren<Transform>(false).Where(t => { var n = t.name.ToLowerInvariant(); return n.StartsWith("column") || n.StartsWith("pillar") || n.Contains("pilaster"); }).Select(RB).Where(b => b != null).Select(b => b.Value).ToList();
            static float Gap2(Bounds a, Bounds b) { float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x)), dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z)); return Mathf.Sqrt(dx * dx + dz * dz); }
            foreach (var (t, b) in big)
            {
                if (Centered.Any(w => t.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                var lc0 = room.InverseTransformPoint(b.min); var lc1 = room.InverseTransformPoint(b.max);
                float wall = Mathf.Min(Mathf.Min(hx - Mathf.Max(Mathf.Abs(lc0.x), Mathf.Abs(lc1.x)), hz - Mathf.Max(Mathf.Abs(lc0.z), Mathf.Abs(lc1.z))), 99f);
                if (wall < 1.5f) continue;
                float near = 99f;
                foreach (var (t2, b2) in big) if (t2 != t) near = Mathf.Min(near, Gap2(b, b2));
                foreach (var c in cols) near = Mathf.Min(near, Gap2(b, c));
                foreach (var c in fixedBig) near = Mathf.Min(near, Gap2(b, c));
                if (near > 1.5f) V("lone", room.name, BaseName(t), $"alone on the floor ({wall:0.0} m from a wall, {near:0.0} m from the next big prop)");
            }
            // ---- 素材のない物：基本の色の画像が無い材質（ガラス・光る物・貼り物は除く） ----
            var plain = new Dictionary<string, string>();
            foreach (var r in room.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf != null && Settle.IsDecal(mf)) continue;
                if (LootChild(r.transform)) continue;   // 湧いた拾える物（本編の物）
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_BaseMap")) continue;
                    var n = m.name.ToLowerInvariant(); if (n.Contains("glass") || n.Contains("glow") || n.Contains("light") || n.Contains("emis") || n.Contains("interface")) continue;   // interface：ゲームの画面の板（消えた画面の黒）
                    if (m.GetTexture("_BaseMap") == null) plain[m.name] = r.name;
                }
            }
            foreach (var kv in plain) V("untextured", room.name, kv.Key, $"material without a texture on {kv.Value}");
            // ---- 光：すべての光源に器具（近くに描く物）か、開口部（上に何もない）がある ----
            foreach (var l in room.GetComponentsInChildren<Light>(false))
            {
                if (!l.enabled) continue; var p = l.transform.position; bool ok = false;
                foreach (var r in room.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled) continue; var mf = r.GetComponent<MeshFilter>(); if (mf != null && Settle.IsDecal(mf)) continue;
                    var b = r.bounds; b.Expand(0.8f); if (b.Contains(p)) { ok = true; break; }
                    // 天井灯の光は器具の 0.95 m 下に置く（天井の白飛びを防ぐ、r37）：真上に器具があればよい
                    if (r.name.StartsWith("lamp glow") && Mathf.Abs(r.bounds.center.x - p.x) < 0.5f && Mathf.Abs(r.bounds.center.z - p.z) < 0.5f && r.bounds.center.y - p.y > 0f && r.bounds.center.y - p.y < (l.name == "FPMall fill light" ? 12f : 1.1f)) { ok = true; break; }
                }
                if (!ok && room.GetComponentsInChildren<Renderer>(false).Any(r => r.name.ToLowerInvariant().Contains("sky") && r.bounds.center.y > p.y && r.bounds.center.y - p.y < 5f && Mathf.Abs(r.bounds.center.x - p.x) < r.bounds.extents.x + 1f && Mathf.Abs(r.bounds.center.z - p.z) < r.bounds.extents.z + 1f)) ok = true;   // 天窓の下
                if (!ok && !Physics.RaycastAll(p, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore).Any(h => !h.transform.name.ToLowerInvariant().Contains("glass") && !h.transform.name.ToLowerInvariant().Contains("sky"))) ok = true;   // 天窓・天井の穴の下
                if (!ok) V("light", room.name, l.name, $"light without a fixture at {room.InverseTransformPoint(p).ToString("F1")}");
            }
            // ---- 窓：中から窓の向こうに何も無い（空が見える）所が無い ----
            //   天井には当たりが無い所もあるので、描く物の外形でも確かめる（ガラス・貼り物は除く）
            var seen = new List<Bounds>();
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue; var rn = r.name.ToLowerInvariant(); if (rn.Contains("glass") || rn.Contains("sky")) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf != null && Settle.IsDecal(mf)) continue; seen.Add(r.bounds);
            }
            foreach (var r in room.GetComponentsInChildren<Renderer>(false))
            {
                var n = r.name.ToLowerInvariant(); if (r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("FPMall elevator door"))) continue;   // 開始エレベーターの扉（本編の物。向こうにはゲームがエレベーターの箱を置く）
                if (!n.Contains("glass") || n.Contains("rail") || n.Contains("sky") || n.Contains("shard") || n.Contains("bottle")) continue;
                var b = r.bounds; if (b.size.y < 0.8f) continue;
                Vector3 nrm = b.size.x < b.size.z ? Vector3.right : Vector3.forward; if (Mathf.Min(b.size.x, b.size.z) > 0.2f) continue;
                var lc = room.InverseTransformPoint(b.center); var inw = room.TransformDirection(-(nrm.x != 0f ? new Vector3(Mathf.Sign(lc.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(lc.z))));
                if (inw.sqrMagnitude < 0.5f) continue;
                var eye = b.center + inw * 1.5f; eye.y = fy + 1.6f;
                foreach (var dy in new[] { -10f, 0f, 15f })
                    foreach (var dx in new[] { -30f, 0f, 30f })
                    {
                        var dir = Quaternion.AngleAxis(dx, Vector3.up) * Quaternion.AngleAxis(dy, Vector3.Cross(Vector3.up, -inw).normalized) * -inw;
                        bool hit = Physics.RaycastAll(eye, dir, 80f, ~0, QueryTriggerInteraction.Ignore).Any(h => !h.transform.name.ToLowerInvariant().Contains("glass") && h.distance > 1.6f)
                            || seen.Any(sb => sb.IntersectRay(new Ray(eye, dir), out var dd) && dd > 1.6f && dd < 80f);
                        if (!hit) { V("window", room.name, r.name, $"open to the sky at {lc.ToString("F1")} looking {dy:0}/{dx:0}"); goto nextGlass; }
                    }
                nextGlass:;
            }
            // ---- 遮蔽物：15 m 以上の開けた床、20 m 以上の見通しで 5〜8 m ごとの遮蔽物 ----
            Cover(room, info);
            // ---- 部屋の中身の必須（4）：採用した店の種類 ----
            string[][] need = kind switch
            {
                Kit.RK.Apparel => new[] { new[] { "clothes_rack", "rack" }, new[] { "fold", "shelf", "table" }, new[] { "mannequin" }, new[] { "fitting" }, new[] { "register", "cash_desk", "checkout", "CashRegister" } },
                Kit.RK.Bank => new[] { new[] { "teller", "counter" }, new[] { "vault" }, new[] { "ATM" }, new[] { "chair", "seat" } },   // play1：窓口のガラス・ベンチはユーザーの指示でなくした
                Kit.RK.Electronics => new[] { new[] { "display" }, new[] { "tv", "screen", "monitor", "television" }, new[] { "shelf", "rack" }, new[] { "repair", "counter" } },
                _ => null,
            };
            if (need != null)
            {
                var names = room.GetComponentsInChildren<Transform>(false).Select(t => t.name).ToList();
                foreach (var alt in need) if (!names.Any(n => alt.Any(w => n.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))) V("contents", room.name, string.Join("|", alt), "required item missing");
            }
        }

        // 0.5 m の格子：遮蔽物＝床から 0.9 m 以上の高さまである当たり（壁も含む）。小物（0.6 m 未満）は数えない
        static void Cover(Transform room, Kit.Info info)
        {
            const float C = 0.5f; float fy = room.position.y;
            int nx = Mathf.CeilToInt(info.SX / C), nz = Mathf.CeilToInt(info.SZ / C);
            var cov = new bool[nx, nz]; var covN = new string[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    var p = room.TransformPoint(new Vector3(-info.SX / 2f + (i + 0.5f) * C, 0f, -info.SZ / 2f + (j + 0.5f) * C));
                    foreach (var c in Physics.OverlapBox(p + Vector3.up * 0.65f, new Vector3(C / 2f, 0.25f, C / 2f), room.rotation, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (!c.transform.IsChildOf(room)) continue;
                        var b = c.bounds; if (b.max.y - fy < 0.9f || Mathf.Max(b.size.x, b.size.z) < 0.6f) continue;
                        cov[i, j] = true; covN[i, j] = BaseName(c.transform); break;
                    }
                }
            // 開けた床：どの遮蔽物・壁からも 7.5 m 以上離れた点があれば、直径 15 m 以上の開けた床
            float worst = 0f; Vector2 at = Vector2.zero;
            var covs = new List<Vector2>(); for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) if (cov[i, j]) covs.Add(new Vector2(i, j));
            for (int i = 0; i < nx; i += 2)
                for (int j = 0; j < nz; j += 2)
                {
                    if (cov[i, j]) continue;
                    float x = (i + 0.5f) * C, z = (j + 0.5f) * C;
                    float d = Mathf.Min(Mathf.Min(x, info.SX - x), Mathf.Min(z, info.SZ - z));
                    foreach (var c in covs) { float e = Vector2.Distance(new Vector2(i, j), c) * C; if (e < d) d = e; }
                    if (d > worst) { worst = d; at = new Vector2(x - info.SX / 2f, z - info.SZ / 2f); }
                }
            if (worst > 7.5f) V("open", room.name, "floor", $"open floor {worst * 2f:0} m across around ({at.x:0.0}, {at.y:0.0})");
            // 見通し：格子の行・列ごとに、遮蔽物で切れない 20 m 以上の直線で、横 1.5 m 以内に遮蔽物が 8 m 以上ない区間
            void Line(int n, Func<int, bool> blocked, Func<int, bool> side, string label)
            {
                int s = 0;
                while (s < n)
                {
                    if (blocked(s)) { s++; continue; }
                    int e = s; while (e < n && !blocked(e)) e++;
                    if ((e - s) * C >= 20f)
                    {
                        int last = s, gapMax = 0;
                        for (int k = s; k < e; k++) if (side(k)) { gapMax = Math.Max(gapMax, k - last); last = k; }
                        gapMax = Math.Max(gapMax, e - last);
                        if (gapMax * C > 8f)
                        {
                            V("sightline", room.name, label, $"{(e - s) * C:0} m line with {gapMax * C:0} m without cover");
                            var sb = new System.Text.StringBuilder(); for (int k = s; k < e; k++) sb.Append(side(k) ? '#' : '.');
                            var names = new HashSet<string>(); foreach (var nm in covN) if (nm != null) names.Add(nm);
                            Main.Log($"audit sightline detail {room.name} {label}: [{sb}] room cover kinds: {string.Join(", ", names)}");
                            return;
                        }
                    }
                    s = e;
                }
            }
            int lat = Mathf.RoundToInt(1.5f / C);
            for (int j = 0; j < nz; j += 4) { int jj = j; Line(nx, i => cov[i, jj], i => { for (int d = -lat; d <= lat; d++) { int q = jj + d; if (d != 0 && q >= 0 && q < nz && cov[i, q]) return true; } return false; }, $"row z {-info.SZ / 2f + (jj + 0.5f) * C:0.0}"); }
            for (int i = 0; i < nx; i += 4) { int ii = i; Line(nz, j => cov[ii, j], j => { for (int d = -lat; d <= lat; d++) { int q = ii + d; if (d != 0 && q >= 0 && q < nx && cov[q, j]) return true; } return false; }, $"column x {-info.SX / 2f + (ii + 0.5f) * C:0.0}"); }
        }
    }
}

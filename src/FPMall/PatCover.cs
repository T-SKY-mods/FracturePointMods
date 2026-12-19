using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 部屋パターン（REBUILD_REQUEST 2・3）：原型を作る時点で一度だけ行う、固定の手直し。
    //   ・素材のない単色の材質を、同じ色の素材つきに置き換える（無地の箱をなくす）
    //   ・床の真ん中の孤立した大物を、近くの壁・大物に寄せる（寄せられなければ撤去。必須の物は残す）
    //   ・見通しの長い線に、決まった形の遮蔽物（プランター・案内柱・コンクリートの車止め）を足す
    //   結果は原型に残るので、階を作るたびに変わらない
    public static partial class Kit
    {
        public static int Retextured, LoneMoved, LoneRemoved, CoverAdded, CoverUnsolved;

        public static void Retexture(GameObject g)
        {
            var done = new Dictionary<Material, Material>();
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf != null && Settle.IsDecal(mf)) continue;
                var ms = r.sharedMaterials; bool ch = false;
                for (int k = 0; k < ms.Length; k++)
                {
                    var m = ms[k]; if (m == null || !m.HasProperty("_BaseMap") || m.GetTexture("_BaseMap") != null) continue;
                    var n = m.name.ToLowerInvariant(); if (n.Contains("glass") || n.Contains("glow") || n.Contains("light") || n.Contains("emis") || n.Contains("interface") || m.IsKeywordEnabled("_EMISSION")) continue;
                    if (!done.TryGetValue(m, out var nm))
                    {
                        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.grey; c.a = 1f;
                        float sm = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.3f, mt = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                        nm = Lib.Plain("rt " + m.name, c, Mathf.Clamp(sm, 0.05f, 0.6f), mt); done[m] = nm;
                    }
                    ms[k] = nm; ch = true; Retextured++;
                }
                if (ch) r.sharedMaterials = ms;
            }
        }

        // ---- 原型の中の当たり（部屋の座標で）----
        static List<Bounds> Solids(GameObject g, Transform skip = null)
        {
            var list = new List<Bounds>(); var w2l = g.transform.worldToLocalMatrix;
            foreach (var c in g.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger || (skip != null && c.transform.IsChildOf(skip))) continue;
                Vector3 ctr, size; var m = Box8.Mul(w2l, c.transform.localToWorldMatrix);
                if (c is BoxCollider bc) { ctr = bc.center; size = bc.size; }
                else if (c is MeshCollider mc && mc.sharedMesh != null) { ctr = mc.sharedMesh.bounds.center; size = mc.sharedMesh.bounds.size; }
                else continue;
                var lb = default(Bounds); Vector3 he = default; he.x = size.x / 2f; he.y = size.y / 2f; he.z = size.z / 2f; lb.m_Center = ctr; lb.m_Extents = he; var q8 = new Box8(); q8.Add(m, lb);
                list.Add(q8.Bounds());
            }
            // 置いた物（ゲームの物は当たりを実行時に付けるものがある）も外形で数える
            var placed = Placed(g);
            foreach (var t in placed) { if (skip != null && (t == skip || t.IsChildOf(skip))) continue; var tg = Settle.TagOf(t); if (tg == "c" || tg == "w") continue; var b = LocalBounds(t, g.transform); if (b.size.sqrMagnitude > 1e-4f) list.Add(b); }
            // 当たりのない作りの箱（噴水の水盤など、床より高い物）も数える
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<Collider>() != null || r.name.StartsWith("d:")) continue;
                if (placed.Any(p => r.transform == p || r.transform.IsChildOf(p))) continue;
                var b = LocalBounds(r.transform, g.transform);
                if (b.size.y < 0.1f || b.max.y < 0.12f || b.min.y > 2.2f) continue;
                list.Add(b);
            }
            return list;
        }
        static bool Obstacle(Bounds b) => b.max.y > 0.15f && b.min.y < 2.2f;
        static bool HitXZ(Bounds a, Bounds b, float pad) => a.min.x - pad < b.max.x && a.max.x + pad > b.min.x && a.min.z - pad < b.max.z && a.max.z + pad > b.min.z;
        // つなぎ目（扉）の前 3.5 m・幅 4 m は空けておく
        static bool InDoorway(Info i, Bounds b)
        {
            foreach (var (s, off) in i.Cons)
            {
                Rect r = s switch
                {
                    Side.N => Rect.MinMaxRect(off - 2f, i.SZ / 2f - 3.5f, off + 2f, i.SZ / 2f),
                    Side.S => Rect.MinMaxRect(off - 2f, -i.SZ / 2f, off + 2f, -i.SZ / 2f + 3.5f),
                    Side.E => Rect.MinMaxRect(i.SX / 2f - 3.5f, off - 2f, i.SX / 2f, off + 2f),
                    _ => Rect.MinMaxRect(-i.SX / 2f, off - 2f, -i.SX / 2f + 3.5f, off + 2f),
                };
                if (b.min.x < r.xMax && b.max.x > r.xMin && b.min.z < r.yMax && b.max.z > r.yMin) return true;
            }
            return false;
        }

        // 動かす・除く物の上に載っている物（机の上の紙など）：一緒に動かす・除く（r27：机だけ動いて紙が宙に残った）
        static List<Transform> Riders(GameObject g, Transform t, Bounds b)
        {
            var list = new List<Transform>();
            foreach (var o in Placed(g))
            {
                if (o == t || o.IsChildOf(t)) continue;
                var ob = LocalBounds(o, g.transform);
                if (ob.min.y < b.max.y - 0.12f || ob.min.y > b.max.y + 0.15f) continue;
                if (ob.center.x < b.min.x || ob.center.x > b.max.x || ob.center.z < b.min.z || ob.center.z > b.max.z) continue;
                list.Add(o);
            }
            return list;
        }
        // ---- 孤立した大物を寄せる（Audit の lone と同じ判定）----
        static readonly string[][] Required =
        {
            new[] { "clothes_rack", "mannequin", "fitting", "register", "cash_desk", "checkout", "CashRegister", "teller", "vault", "ATM", "display", "repair" },
        };
        static void AnchorLone(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            var room = g.transform;
            var bigs = new List<(Transform t, Bounds b)>();
            foreach (var t in Placed(g))
            {
                var tg = Settle.TagOf(t); if (tg != "f" && tg != "t") continue;
                var b = LocalBounds(t, room); if (Mathf.Max(b.size.x, b.size.z) < 0.6f || b.size.y < 0.4f || b.min.y > 0.5f) continue;
                bigs.Add((t, b));
            }
            var cols = room.GetComponentsInChildren<Transform>(true).Where(t => { var n = t.name.ToLowerInvariant(); return n.StartsWith("column") || n.StartsWith("pillar") || n.Contains("pilaster"); }).Select(t => LocalBounds(t, room)).ToList();
            static float Gap(Bounds a, Bounds b) { float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x)), dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z)); return Mathf.Sqrt(dx * dx + dz * dz); }
            float hx = info.SX / 2f, hz = info.SZ / 2f;
            for (int q = 0; q < bigs.Count; q++)
            {
                var (t, b) = bigs[q]; if (t == null) continue;
                if (Audit.Centered.Any(w => t.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                float wall = Mathf.Min(hx - Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), hz - Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
                if (wall < 1.5f) continue;
                float near = 99f; Bounds nb = default; bool isWall = false;
                for (int k = 0; k < bigs.Count; k++) if (k != q && bigs[k].t != null) { float d = Gap(b, bigs[k].b); if (d < near) { near = d; nb = bigs[k].b; } }
                foreach (var c in cols) { float d = Gap(b, c); if (d < near) { near = d; nb = c; } }
                if (near <= 1.5f) continue;
                // 寄せ先の候補：一番近い大物の方へ（すき間 0.5 m）、一番近い壁の方へ（壁から 0.4 m）
                var moves = new List<Vector3>();
                if (near < 99f)
                {
                    float dx = nb.center.x - b.center.x, dz = nb.center.z - b.center.z;
                    float gx = Mathf.Max(0f, Mathf.Max(b.min.x - nb.max.x, nb.min.x - b.max.x)), gz = Mathf.Max(0f, Mathf.Max(b.min.z - nb.max.z, nb.min.z - b.max.z));
                    moves.Add(new Vector3(gx > 0f ? Mathf.Sign(dx) * (gx - 0.5f) : 0f, 0f, gz > 0f ? Mathf.Sign(dz) * (gz - 0.5f) : 0f));
                }
                {
                    float ex = hx - Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), ez = hz - Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z));
                    if (ex <= ez) moves.Add(new Vector3(Mathf.Sign(b.center.x) * (ex - 0.4f), 0f, 0f)); else moves.Add(new Vector3(0f, 0f, Mathf.Sign(b.center.z) * (ez - 0.4f)));
                    isWall = true;
                }
                var solids = Solids(g, t);
                bool moved = false;
                foreach (var mv in moves.OrderBy(v => v.magnitude))
                {
                    var nbx = new Bounds(b.center + mv, b.size);
                    if (InDoorway(info, nbx)) continue;
                    bool clash = false;
                    foreach (var s in solids) { if (!Obstacle(s) || s.size.x > info.SX * 0.8f || s.size.z > info.SZ * 0.8f) continue; if (HitXZ(s, nbx, 0.1f)) { clash = true; break; } }
                    if (clash) continue;
                    foreach (var rd in Riders(g, t, b)) rd.position += room.TransformVector(mv);
                    t.position += room.TransformVector(mv); bigs[q] = (t, nbx); moved = true; LoneMoved++; break;
                }
                if (!moved)
                {
                    if (Required[0].Any(w => t.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) { Main.Log($"kit lone: kept required {t.name} in {g.name}"); continue; }
                    Main.Log($"kit lone: removed {t.name} in {g.name} ({(isWall ? "no room to move" : "")})");
                    foreach (var rd in Riders(g, t, b)) Object.DestroyImmediate(rd.gameObject);
                    Object.DestroyImmediate(t.gameObject); bigs[q] = (null, b); LoneRemoved++;
                }
            }
        }

        // ---- 床の真ん中に単独で立つ中くらいの物（植木・看板・椅子・ごみ箱）：r27 で毎回「通路の真ん中にぽつんと」と言われた。壁へ寄せる、寄せられなければ除く ----
        public static int SmallMoved, SmallRemoved;
        static void AnchorSmall(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            var room = g.transform; float hx = info.SX / 2f, hz = info.SZ / 2f;
            var items = Placed(g).Where(t => { var tg = Settle.TagOf(t); return tg == "f" || tg == "t"; }).Select(t => (t, b: LocalBounds(t, room))).ToList();
            var cols = room.GetComponentsInChildren<Transform>(true).Where(t => { var n = t.name.ToLowerInvariant(); return n.StartsWith("column") || n.StartsWith("pillar") || n.Contains("pilaster") || n.StartsWith("cover") || n.StartsWith("kiosk"); }).Select(t => LocalBounds(t, room)).ToList();
            static float Gap(Bounds a, Bounds b) { float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x)), dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z)); return Mathf.Sqrt(dx * dx + dz * dz); }
            for (int q = 0; q < items.Count; q++)
            {
                var (t, b) = items[q]; if (t == null) continue;
                if (Mathf.Max(b.size.x, b.size.z) >= 0.6f && b.size.y >= 0.4f) continue;   // 大物は AnchorLone
                if (b.size.y < 0.3f || b.min.y > 0.3f) continue;                           // 低い物・載せた物
                if (t.name.StartsWith("cover") || t.name.StartsWith("kiosk")) continue;
                float wall = Mathf.Min(hx - Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), hz - Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
                if (wall < 1.5f) continue;
                float near = 99f;
                for (int k = 0; k < items.Count; k++) if (k != q && items[k].t != null) { var ob = items[k].b; if (Mathf.Max(ob.size.x, ob.size.z) < 0.6f) continue; near = Mathf.Min(near, Gap(b, ob)); }
                foreach (var c in cols) near = Mathf.Min(near, Gap(b, c));
                if (near <= 1.2f) continue;
                float ex = hx - Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), ez = hz - Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z));
                var mv = ex <= ez ? new Vector3(Mathf.Sign(b.center.x) * (ex - 0.35f), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(b.center.z) * (ez - 0.35f));
                var nbx = new Bounds(b.center + mv, b.size);
                bool clash = InDoorway(info, nbx);
                if (!clash) foreach (var s in Solids(g, t)) { if (!Obstacle(s) || s.size.x > info.SX * 0.8f || s.size.z > info.SZ * 0.8f) continue; if (HitXZ(s, nbx, 0.1f)) { clash = true; break; } }
                var rds = Riders(g, t, b);
                if (!clash) { foreach (var rd in rds) rd.position += room.TransformVector(mv); t.position += room.TransformVector(mv); items[q] = (t, nbx); SmallMoved++; continue; }
                if (Required[0].Any(w => t.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                foreach (var rd in rds) { int ri = items.FindIndex(x => x.t == rd); if (ri >= 0) items[ri] = (null, items[ri].b); Object.DestroyImmediate(rd.gameObject); }
                Object.DestroyImmediate(t.gameObject); items[q] = (null, b); SmallRemoved++;
            }
        }

        // ---- 壁ぎわの什器（r27/r28：店・工事区画の「床が広く壁がむき出し」が全員の最大の指摘）。空いている壁の区間に、部屋の種類に合う棚・箱を背中を壁に付けて並べる ----
        public static int WallLined;
        static void WallLine(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            string n = g.name; string[] pool;
            if (n.Contains("Apparel")) pool = new[] { "Metal_Shelf", "Cardboard_Box_C", "Shelf_09", "Metal_Shelf_Tarped" };
            else if (n.Contains("Electronics")) pool = new[] { "Metal_Shelf", "Shelf_09", "BoxPortable_E", "Metal_Shelf_Tarped" };
            else if (n.Contains("Bank")) pool = new[] { "FileCabinet_01", "FileCabinet_02", "Cardboard_Box_A", "FileCabinet_01" };
            else if (n.Contains("Outdoor")) pool = new[] { "Metal_Shelf" };
            else if (n.StartsWith("Works_")) pool = new[] { "Pallet", "Barrel_Blue", "Cardboard_Box_C" };
            else if (n.StartsWith("Start_")) pool = new[] { "Cardboard_Box_A", "FileCabinet_01", "TrashCan" };
            else return;
            int max = n.StartsWith("Shop_") ? 9 : 6, made = 0, pi = StableHash(n) % pool.Length;
            var room = g.transform;
            foreach (var side in new[] { Side.N, Side.E, Side.S, Side.W })
            {
                if (n.StartsWith("Shop_") && side == Side.W) continue;   // 店の正面（ガラス・シャッター）
                bool alongX = side == Side.N || side == Side.S; float len = alongX ? info.SX : info.SZ;
                float wallIn = Mathf.Abs(Edge(info, side)) - WallT / 2f; float sgn = side == Side.N || side == Side.E ? 1f : -1f;
                float yaw = side == Side.N ? 180f : side == Side.S ? 0f : side == Side.E ? 270f : 90f;
                for (float a = -len / 2f + 1.2f; a < len / 2f - 1.2f && made < max; a += 1.9f)
                {
                    var nm = pool[pi % pool.Length];
                    var go = P(g, nm, 0f, 0f, yaw); if (go == null) { pi++; continue; }
                    var lb = LocalBounds(go.transform, room);
                    if (lb.size.y > info.H - 0.4f) { Object.DestroyImmediate(go); pi++; continue; }
                    // 背中を壁から 5 cm に
                    Vector3 tgt = alongX ? new Vector3(a, 0f, sgn * (wallIn - 0.05f) - sgn * lb.extents.z) : new Vector3(sgn * (wallIn - 0.05f) - sgn * lb.extents.x, 0f, a);
                    go.transform.localPosition += new Vector3(tgt.x - lb.center.x, 0f, tgt.z - lb.center.z);
                    var nb = LocalBounds(go.transform, room);
                    bool ok = !InDoorway(info, nb) && IsBig(nb);   // FIX_REQUEST 3：壁ぎわに並べるのは大物だけ
                    if (ok) foreach (var sb in Solids(g, go.transform)) { if (!Obstacle(sb) || sb.size.x > info.SX * 0.8f || sb.size.z > info.SZ * 0.8f) continue; if (HitXZ(sb, nb, 0.25f)) { ok = false; break; } }
                    // 壁に付いた物（張り紙・消火栓箱など）の前は空ける
                    if (ok) foreach (var w in Placed(g)) { if (Settle.TagOf(w) != "w") continue; var wb = LocalBounds(w, room); if (wb.min.y < 2.2f && HitXZ(wb, nb, 0.1f)) { ok = false; break; } }
                    if (!ok) { Object.DestroyImmediate(go); pi++; continue; }
                    made++; pi++; WallLined++;
                }
            }
        }

        // ---- 遮蔽物：Audit.Cover と同じ格子で見通しを調べ、足りない所に決まった形の遮蔽物を置く ----
        const float CC = 0.5f; static string bestIdx;
        static bool[,] CoverGrid(Info i, List<Bounds> solids)
        {
            int nx = Mathf.CeilToInt(i.SX / CC), nz = Mathf.CeilToInt(i.SZ / CC); var cov = new bool[nx, nz];
            foreach (var b in solids)
            {
                if (b.max.y < 0.9f || b.min.y > 0.9f || Mathf.Max(b.size.x, b.size.z) < 0.6f) continue;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x + i.SX / 2f) / CC)), i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((b.max.x + i.SX / 2f) / CC));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z + i.SZ / 2f) / CC)), j1 = Mathf.Min(nz - 1, Mathf.FloorToInt((b.max.z + i.SZ / 2f) / CC));
                for (int a = i0; a <= i1; a++) for (int c = j0; c <= j1; c++) cov[a, c] = true;
            }
            return cov;
        }
        // 見通しの線で、遮蔽物が 8 m 以上ない区間（線の向き、線の位置、区間の始め・終わり）
        static (bool row, float at, float a, float b)? WorstLine(Info i, bool[,] cov, HashSet<string> skip)
        {
            int nx = cov.GetLength(0), nz = cov.GetLength(1), lat = 3;
            (bool, float, float, float)? best = null; float bestLen = 7f; bestIdx = null;   // 実行時の当たりとの差を見込んで 7 m を目安に
            void Line(bool row, int idx, int n, Func<int, bool> blocked, Func<int, bool> side)
            {
                int s = 0;
                while (s < n)
                {
                    if (blocked(s)) { s++; continue; }
                    int e = s; while (e < n && !blocked(e)) e++;
                    if ((e - s) * CC >= 20f)
                    {
                        int last = s;
                        for (int k = s; k <= e; k++)
                            if (k == e || side(k))
                            {
                                float len = (k - last) * CC;
                                if (len > bestLen && !skip.Contains($"{row}{idx}")) { bestLen = len; float o = row ? -i.SX / 2f : -i.SZ / 2f; best = (row, (row ? -i.SZ / 2f : -i.SX / 2f) + (idx + 0.5f) * CC, o + last * CC, o + k * CC); bestIdx = $"{row}{idx}"; }
                                last = k;
                            }
                    }
                    s = e;
                }
            }
            for (int j = 0; j < nz; j += 4) { int jj = j; Line(true, jj, nx, x => cov[x, jj], x => { for (int d = -lat; d <= lat; d++) { int q = jj + d; if (d != 0 && q >= 0 && q < nz && cov[x, q]) return true; } return false; }); }
            for (int i2 = 0; i2 < nx; i2 += 4) { int ii = i2; Line(false, ii, nz, z => cov[ii, z], z => { for (int d = -lat; d <= lat; d++) { int q = ii + d; if (d != 0 && q >= 0 && q < nx && cov[q, z]) return true; } return false; }); }
            return best;
        }
        static GameObject CoverPiece(GameObject g, Zone z, int kind, Vector3 p, bool alongX)
        {
            var c = Child(g, "cover"); c.transform.localPosition = p; c.transform.localRotation = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);
            if (z == Zone.Works || z == Zone.Back)
            {
                // 工事区画：コンクリートの車止め（腰の高さ）／仮設の間仕切りの板（全身）
                // r27：同じ車止めが通路の真ん中に一列（コーンのよう）と言われた。3 種類を順に使い、見通しを横切る向きに置く
                int vv = Patterns ? CoverAdded % 3 : 0;
                if (kind == 2) { c.name = "cover material"; Mdl(c, (CoverAdded % 3) switch { 0 => "board_pallet", 1 => "stud_bundle", _ => "bag_pallet" }, Vector3.zero, 0f); }   // 段ボールばかりで工事に見えない（r34 3/3）→ 現場の資材
                else if (kind == 0 && Patterns) { c.name = "cover pallet stack"; PalletStack(c, Vector3.zero, 0f); }   // 板の束・土のうは採点 4・3：本編のパレット積みだけ   // FIX_REQUEST 3：遮蔽物も大物（高さ 1.84 m）
                else if (kind == 0 && vv == 0) { c.name = "cover road barrier"; var m = Ex(Cc(c, "ph_concrete_road_barrier_02", 0f, 0f, 0f)); if (m != null) { var b = LocalBounds(m.transform, c.transform); if (b.size.z > b.size.x) m.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); } }
                else if (kind == 0 && vv == 1)
                {
                    // 資材の山：パレットの上に積んだ石膏ボードの束（腰の高さ）
                    c.name = "cover board stack";
                    B(c, "stack pallet", new Vector3(0f, 0.07f, 0f), new Vector3(2.4f, 0.14f, 1.2f), Ply, "plywood");
                    for (int q = 0; q < (Patterns ? 8 : 6); q++) { var bd = B(c, "stack board", new Vector3(((q * 37) % 5 - 2) * 0.015f, 0.17f + q * 0.13f, ((q * 13) % 3 - 1) * 0.02f), new Vector3(2.4f, 0.12f, 1.2f), Lib.M("plastered_wall_02", new Color(0.78f, 0.77f, 0.74f), 0.3f, 0.6f), "plastered_wall_02", false); bd.transform.localRotation = Quaternion.Euler(0f, ((q * 7) % 5 - 2) * 0.8f, 0f); }
                    float sh = Patterns ? 1.14f : 0.84f;   // 大物（腰より上、幅 2.4 m）
                    B(c, "stack strap", new Vector3(0.6f, 0.14f + sh / 2f - 0.14f + 0.13f, 0f), new Vector3(0.04f, sh, 1.22f), DarkSteel, col: false);
                    B(c, "stack collider", new Vector3(0f, (sh + 0.16f) / 2f, 0f), new Vector3(2.4f, sh + 0.16f, 1.2f), DarkSteel).GetComponent<Renderer>().enabled = false;
                }
                else if (kind == 0)
                {
                    // 土のう・セメント袋の壁（腰の高さ）
                    c.name = "cover sandbag wall";
                    var bag = Lib.M("plastered_wall_02", new Color(0.5f, 0.46f, 0.38f), 0.2f, 0.8f);
                    int rows = Patterns ? 5 : 4;
                    for (int row2 = 0; row2 < rows; row2++) for (int q = 0; q < 4 - (row2 == rows - 1 ? 1 : 0); q++)
                    { var sb = B(c, "sandbag", new Vector3(-0.9f + q * 0.6f + (row2 % 2) * 0.3f, 0.12f + row2 * 0.22f, 0f), new Vector3(0.58f, 0.22f, 0.4f), bag, "plastered_wall_02", false); sb.transform.localRotation = Quaternion.Euler(0f, ((q + row2) * 17 % 7 - 3) * 2f, 0f); }
                    B(c, "bag collider", new Vector3(0f, rows * 0.11f, 0f), new Vector3(2.4f, rows * 0.22f, 0.45f), DarkSteel).GetComponent<Renderer>().enabled = false;
                }
                else if (Patterns) { c.name = "cover pallet stack"; PalletStack(c, Vector3.zero, 0f); }   // play1 12：自立の合板は物理的におかしい
                else { c.name = "cover hoarding panel"; B(c, "hoarding panel", new Vector3(0f, 1.2f, 0f), new Vector3(2.4f, 2.4f, 0.06f), Ply, "plywood"); foreach (var sx in new[] { -1.1f, 1.1f }) B(c, "panel foot", new Vector3(sx, 0.1f, 0f), new Vector3(0.2f, 0.2f, 0.7f), Lib.M("brushed_concrete", new Color(0.55f, 0.55f, 0.55f)), "brushed_concrete"); }
            }
            else
            {
                // モール：柱の並びに合わせたプランター（腰の高さ）／案内板の柱（全身）
                // play1 4：通路の真ん中の自販機は後ろから中が透けた（本編の型は壁ぎわ用で背面が無い）→ 両面の広告板
                if (Patterns && AdBoard(c, Vector3.zero, 0f, CoverAdded % 4) != null) c.name = "cover ad board";
                else if (Patterns && Ex(P(c, "VendingMachine1", -0.6f, 0f, (CoverAdded & 1) == 0 ? 0f : 180f)) != null)
                {
                    // プランター・案内板（採点 4）の代わりに本編の自販機 2 台（全身が隠れる大物）
                    c.name = "cover vending pair"; Ex(P(c, "VendingMachine2", 0.6f, 0f, (CoverAdded & 1) == 0 ? 0f : 180f));
                }
                else if (kind == 0) { c.name = "cover planter"; Planter(c, Vector3.zero); }
                else
                {
                    c.name = "cover directory";
                    B(c, "directory body", new Vector3(0f, 1.2f, 0f), new Vector3(1.4f, 2.4f, 0.3f), DarkSteel);
                    foreach (var sz in new[] { -0.16f, 0.16f }) B(c, "directory map", new Vector3(0f, 1.45f, sz), new Vector3(1.2f, 1.3f, 0.01f), Lib.M("gen_hoarding", new Color(0.5f, 0.5f, 0.5f)), col: false, fit: true, yaw: sz > 0 ? 180f : 0f);
                }
            }
            return Settle.Tag(c, "x");   // 決めて置いた物：物理で動かさない
        }
        // 撃ち合いの跡は遮蔽物の周りに集める（REBUILD_REQUEST 5）：見通しの側の面に弾痕、足元に破片と埃、ときどき焦げ
        static void CombatTraces(GameObject g, GameObject piece, Bounds pb, bool row, int k)
        {
            int h = StableHash(g.name) + k * 7919;
            foreach (var sgn in new[] { -1f, 1f })
            {
                if (((h >> (sgn > 0 ? 1 : 2)) & 1) == 0 && sgn > 0) continue;   // 片側だけのことも
                var face = row ? new Vector3(pb.center.x + ((h % 5) - 2) * 0.2f, Mathf.Min(0.6f, pb.size.y * 0.55f), sgn > 0 ? pb.max.z + 0.012f : pb.min.z - 0.012f)
                               : new Vector3(sgn > 0 ? pb.max.x + 0.012f : pb.min.x - 0.012f, Mathf.Min(0.6f, pb.size.y * 0.55f), pb.center.z + ((h % 5) - 2) * 0.2f);
                var n = row ? new Vector3(0f, 0f, sgn) : new Vector3(sgn, 0f, 0f);
                Lib.Decal(g, "gen_d_bullet_holes", face, n, new Vector2(0.9f, 0.6f), (h % 40) - 20f, null, 0f, "d:combat cover holes");
                var fl = face + n * 0.7f; fl.y = 0.012f;
                Lib.Decal(g, "gen_d_dust", fl, Vector3.up, new Vector2(1.8f, 1.2f), h % 360, null, 0f, "d:combat cover debris");
            }
            if (h % 3 == 0) { var sc = pb.center; sc.y = 0.013f; sc += (row ? Vector3.right : Vector3.forward) * (pb.extents.x + pb.extents.z) * 0.8f; Lib.Decal(g, "gen_d_cracks", sc, Vector3.up, new Vector2(1.4f, 1.4f), h % 360, null, 0f, "d:combat cover scorch"); }
        }
        static void CoverPass(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            if (info.SX < 18f && info.SZ < 18f) return;   // 20 m 以上の見通しは、大きい部屋（通路・広場・工事区画）だけ
            var skip = new HashSet<string>();
            for (int it = 0; it < 20; it++)
            {
                var solids = Solids(g); var cov = CoverGrid(info, solids);
                var w = WorstLine(info, cov, skip); if (w == null) return; var key = bestIdx;
                var (row, at, a, b) = w.Value; float mid = (a + b) / 2f, half = (b - a) / 2f;
                bool placed = false;
                foreach (int kind in info.Z == Zone.Works && Patterns ? new[] { 2, 0, 1 } : new[] { 0, 1 })
                {
                    foreach (var lo in new[] { 0.9f, -0.9f, 1.2f, -1.2f, 0f })
                        foreach (var al in new[] { 0f, 1f, -1f, 2f, -2f, 3f, -3f })
                        {
                            if (Mathf.Abs(al) > half - 1f) continue;
                            var p = row ? new Vector3(mid + al, 0f, at + lo) : new Vector3(at + lo, 0f, mid + al);
                            bool works = info.Z == Zone.Works || info.Z == Zone.Back;
                            var piece = CoverPiece(g, info.Z, kind, p, works && Patterns ? !row : row);   // 工事区画：見通しを横切る向き
                            var pb = LocalBounds(piece.transform, g.transform);
                            // 床に敷いた薄い板（養生シート・床材の残り）の上なら、その上面に載せる
                            float lift = 0f; foreach (var t in g.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("floor sheet") || t.name.StartsWith("tile remnant")) { var fb = LocalBounds(t, g.transform); if (HitXZ(fb, pb, 0f)) lift = Mathf.Max(lift, fb.max.y); }
                            if (lift > 0f) { piece.transform.localPosition += Vector3.up * lift; pb = LocalBounds(piece.transform, g.transform); }
                            bool ok = !InDoorway(info, pb) && Mathf.Abs(pb.center.x) + pb.extents.x < info.SX / 2f - 0.3f && Mathf.Abs(pb.center.z) + pb.extents.z < info.SZ / 2f - 0.3f;
                            if (ok) foreach (var s in solids) if (Obstacle(s) && HitXZ(s, pb, 0.9f) && !(s.size.x > info.SX * 0.8f || s.size.z > info.SZ * 0.8f)) { ok = false; break; }
                            if (ok) foreach (var t in g.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("escalator") && HitXZ(LocalBounds(t, g.transform), pb, 0.5f)) { ok = false; break; }   // 止まったエスカレーターの上に置かない（audit_v2）
                            if (!ok) { Object.DestroyImmediate(piece); continue; }
                            CoverAdded++; placed = true; CombatTraces(g, piece, pb, row, CoverAdded); Main.Log($"kit cover: {piece.name} in {g.name} at ({pb.center.x:0.0}, {pb.center.z:0.0}) size {pb.size.x:0.0}x{pb.size.y:0.0}x{pb.size.z:0.0}, colliders {piece.GetComponentsInChildren<Collider>().Count(c => !c.isTrigger)}"); goto next;
                        }
                }
            next:
                if (!placed) { CoverUnsolved++; Main.Log($"kit cover: no slot in {g.name} for {(row ? "row z" : "column x")} {at:0.0} gap {a:0.0}..{b:0.0}"); skip.Add(key); }
            }
        }
    }
}

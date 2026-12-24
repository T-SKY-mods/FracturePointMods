using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 本編の密度に合わせる（PLACEMENT_REQUEST 2-5）
    //   部屋の中身（v: の案）が決まった後、Settle の前に部屋ごとに 1 回。数え方は Density.Units と同じ。
    //   目標は DensityTargets（tools/game_density.py が本編の平均から作る）。足りなければ足し、多すぎれば減らす。
    //   足す物も置き方の決まり（壁ぎわ・通り道を空ける・小物は什器や壁の近く・同じ小物は 1 部屋 3 個まで）に従い、
    //   Settle が落として重なりを直す。荒れの段階（v:decay）で数が変わらないよう、案が決まった後に数をそろえる。
    public static partial class Kit
    {
        public static uint FillSeed;
        public static int FillBig, FillSmall, FillWall, FillCut, FillRooms;
        static bool FillOff => Environment.GetEnvironmentVariable("FP_MALL_NOFILL") == "1";
        public static string DensKey(string n) => n.StartsWith("Shop_") ? "Shop_" + n.Split('_')[1] : n;

        // 部屋の外形（世界座標）。部屋が 90 度回っていれば幅と奥行きを入れ替える
        public static Bounds RoomBounds(Transform room, Info i)
        {
            float yaw = room.eulerAngles.y; bool swap = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 45f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 45f;
            float sx = i.SX - WallT, sz = i.SZ - WallT; if (swap) (sx, sz) = (sz, sx);
            var c = room.position; return new Bounds(new Vector3(c.x, c.y + i.H / 2f, c.z), new Vector3(sx, i.H, sz));
        }

        public static void Fill(Transform room)
        {
            if (FillOff || room == null) return;
            var name = room.name.Replace("(Clone)", "").Trim();
            var i = InfoOf(name); if (i == null) return;
            if (!DensityTargets.T.TryGetValue(DensKey(name), out var tg)) return;
            var g = room.gameObject; var k = KindOf(name);
            if (room.Find("fill") != null) return;   // 同じ部屋に 2 回足さない
            var r = new System.Random(Patterns ? StableHash(name) ^ 0x5F11 : unchecked((int)FillSeed * 31) ^ name.GetHashCode() ^ 0x5F11);
            var rb = RoomBounds(room, i); float fy = room.position.y, cy = fy + i.H;
            float area = rb.size.x * rb.size.z, per = 2f * (rb.size.x + rb.size.z);
            int tB = Mathf.RoundToInt(tg.b * area / 10f), tS = Mathf.RoundToInt(tg.s * area / 10f), tW = Mathf.RoundToInt(tg.w * per / 10f), tC = Mathf.RoundToInt(tg.c * area / 10f);
            List<Density.Unit> us = null;
            int nB = 0, nS = 0, nW = 0, nC = 0;
            void Count() { us = Density.Units(room, rb, fy, cy, true); nB = us.Count(u => u.C == Density.Cls.Big); nS = us.Count(u => u.C == Density.Cls.Small); nW = us.Count(u => u.C == Density.Cls.Wall); nC = us.Count(u => u.C == Density.Cls.Ceiling); }
            var swf = System.Diagnostics.Stopwatch.StartNew(); var ph = new System.Text.StringBuilder();
            void Ph(string n0) { ph.Append(n0).Append('=').Append(swf.ElapsedMilliseconds).Append(' '); }
            Count();
            int b0 = nB, s0 = nS, w0 = nW, c0 = nC;
            var parent = Child(g, "fill");
            var o = new DecayOpt();
            // 1 什器・大物：まずセット（大物と小物が意味のあるまとまりで増える）、残りは壁ぎわに 1 つずつ
            int fails = 0;
            for (int t = 0; t < 24 && tB - nB >= 3; t++)
            {
                int before = nB; PlaceSets(g, o, i.H, r, parent, 1, null, i);
                Count(); if (nB == before && ++fails >= 3) break;
            }
            Ph("sets");
            var occ = BuildOcc(g, i);
            var big = BigPool(k);
            var gd = Environment.GetEnvironmentVariable("FP_MALL_GRIDDIR");
            if (!string.IsNullOrEmpty(gd) && (k == RK.FoodHall || k == RK.Storage || k == RK.Security || name == "Mall_Plaza"))
            {
                var sb = new System.Text.StringBuilder();
                for (int b = occ.NZ - 1; b >= 0; b -= 2) { for (int a = 0; a < occ.NX; a += 2) sb.Append(occ.G[b * occ.NX + a] == 0 ? '.' : occ.G[b * occ.NX + a] == 2 ? ',' : '#'); sb.Append((char)10); }
                System.IO.File.WriteAllText(System.IO.Path.Combine(gd, "fillocc_" + name + ".txt"), sb.ToString());
            }
            for (int t = 0; t < 220 && nB < tB && big.Length > 0; t++) { int m = WallProp(parent, i, occ, big[r.Next(big.Length)], r, false, tB - nB); nB += m; FillBig += m; }
            // 広い部屋は真ん中にも（周りに 0.8 m 以上の通り道を残す）
            Ph("wall"); DiagF = DiagO = 0; int bIsl = nB;
            int miss = 0;
            if (area > 60f) for (int t = 0; t < 120 && nB < tB && big.Length > 0 && miss < 5; t++) { int m = WallProp(parent, i, occ, big[r.Next(big.Length)], r, true, tB - nB); nB += m; FillBig += m; miss = m > 0 ? 0 : miss + 1; }
            if (Audit.Seeds > 0) Main.Log($"fill island {name}: +{nB - bIsl} freeFail {DiagF} footFail {DiagO} occ0 {occ.G.Count(x => x == 0)}/{occ.G.Length}");
            Ph("isl");
            // 2 小物：什器・壁の近くに 2〜3 個のかたまり（床の真ん中・通り道には置かない）
            var sm = SmallPool(k); var desk = DeskPool(k);
            // 事務の部屋：机・台の上に事務用品（本編の警備室・受付と同じ置き方）
            if (desk.Length > 0)
            {
                var tops = us.Where(u => u.C == Density.Cls.Big && u.Name.IndexOf("chair", StringComparison.OrdinalIgnoreCase) < 0 && u.Name.IndexOf("crate", StringComparison.OrdinalIgnoreCase) < 0 && u.B.max.y - fy > 0.6f && u.B.max.y - fy < 1.15f && u.B.size.x * u.B.size.z > 0.35f && Mathf.Min(u.B.size.x, u.B.size.z) > 0.3f).ToList();
                foreach (var tp in tops.OrderBy(_ => r.Next()))
                {
                    if (nS >= tS) break;
                    int per0 = Mathf.Min(Mathf.Clamp(Mathf.RoundToInt(tp.B.size.x * tp.B.size.z * 5f), 1, 6), tS - nS);
                    var set = Child(parent, "set:desk_clutter"); set.transform.position = new Vector3(tp.B.center.x, tp.B.max.y + 0.03f, tp.B.center.z);
                    for (int q = 0; q < per0; q++)
                    {
                        var nm = desk[r.Next(desk.Length)];
                        float hx = tp.B.extents.x * 0.6f, hz = tp.B.extents.z * 0.6f;
                        var lp = set.transform.InverseTransformPoint(new Vector3(tp.B.center.x + U(r, -hx, hx), tp.B.max.y + 0.03f + q * 0.1f, tp.B.center.z + U(r, -hz, hz)));
                        GameObject go = nm.StartsWith("box:") ? ClutterBox(set, nm.Substring(4), lp, r) : (SmallItems.Contains(nm) ? Small(set, nm, lp.x, lp.z, U(r, 0f, 360f), true, r, lp.y + 0.03f) : Drop(P(set, nm, lp.x, lp.z, U(r, 0f, 360f)), 0f, 0f, lp.y + 0.03f));
                        if (go != null) { nS++; FillSmall++; }
                    }
                }
            }
            for (int t = 0; t < 120 && nS < tS && sm.Length > 0; t++) nS += SmallCluster(parent, i, occ, us, sm, r, Mathf.Min(tS - nS > 30 ? 5 : 3, tS - nS));
            Ph("small");
            // 3 壁の貼り物
            for (int t = 0; t < 40 && nW < tW; t++) if (WallNote(parent, i, us, room, r)) { nW++; FillWall++; }
            // 4 天井設備（裏方・工事・境界：むき出しの換気ダクトとケーブルラック。本編の廊下・事務所の天井と同じ物）
            if ((i.Z != Zone.Mall || k == RK.Start) && nC < tC) nC += CeilRuns(parent, i, room, fy, tC - nC, r);
            // 多すぎる物を減らす（上は平均 +20%）：貼り紙 → 落ちた小物の順。作りの一部（棚・カウンター）は減らさない
            Count();
            int hiW = Mathf.FloorToInt(tg.w * 1.2f * per / 10f) + 1, hiS = Mathf.FloorToInt(tg.s * 1.2f * area / 10f) + 1;
            if (nW > hiW) Cut(room, us, Density.Cls.Wall, nW - hiW, n => n.StartsWith("poster") || n.StartsWith("notice") || n.StartsWith("keepout") || n.StartsWith("switch box") || n.StartsWith("schedule board"));
            int hiB = Mathf.FloorToInt(tg.b * 1.2f * area / 10f) + 1;
            if (nB > hiB) Cut(room, us, Density.Cls.Big, nB - hiB, n => false);
            if (nS > hiS) Cut(room, us, Density.Cls.Small, nS - hiS, n => (n.StartsWith("prop ") || n.StartsWith("dropped") || n.StartsWith("spilled") || n.StartsWith("can box") || n.StartsWith("pill box") || n.StartsWith("device box") || n.StartsWith("tray") || n.StartsWith("cement")));
            // 床の化粧板（inlay）に掛かる物は板の上の面まで上げる（板は 1 cm ほど床より高い）
            var inl = new List<Bounds>(); foreach (var rr in room.GetComponentsInChildren<Renderer>(false)) if (rr.name.StartsWith("inlay")) inl.Add(rr.bounds);
            if (inl.Count > 0)
                foreach (Transform ch in parent.transform)
                {
                    var rs = ch.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) continue;
                    var bb = rs[0].bounds; foreach (var rr in rs) bb.Encapsulate(rr.bounds);
                    float top = -99f; foreach (var ib in inl) if (bb.max.x > ib.min.x && bb.min.x < ib.max.x && bb.max.z > ib.min.z && bb.min.z < ib.max.z) top = Mathf.Max(top, ib.max.y);
                    if (top > bb.min.y && top - bb.min.y < 0.05f) ch.position += Vector3.up * (top - bb.min.y + 0.001f);
                }
            Ph("end"); FillRooms++;
            if (Audit.Seeds > 0) Main.Log($"fill time {name}: {ph}");
            if (Audit.Seeds > 0 || Density.Vanilla > 0) { Count(); Main.Log($"fill {name}: big {b0}->{nB}/{tB} small {s0}->{nS}/{tS} wall {w0}->{nW}/{tW} ceil {c0}->{nC}/{tC}"); }
        }

        public static int FillCeil;
        static RK KindOf2(Info i) { foreach (var kv in _info) if (kv.Value == i && kv.Key != null) return KindOf(kv.Key.name); return RK.Mall; }
        // 天井の設備を長い方向に沿って並べる（壁から 0.7〜1.4 m、上の端を天井に）。天井の高さは上へ光線を当てて測る
        static int CeilRuns(GameObject parent, Info i, Transform room, float fy, int want, System.Random r)
        {
            float ceil = -1f;
            foreach (var pt in new[] { new Vector3(0.3f, 1.6f, 0.3f), new Vector3(-i.SX / 4f, 1.6f, i.SZ / 4f), new Vector3(i.SX / 4f, 1.6f, -i.SZ / 4f), new Vector3(-i.SX / 4f, 1.6f, -i.SZ / 4f), new Vector3(i.SX / 4f, 1.6f, i.SZ / 4f) })
                if (Physics.Raycast(room.TransformPoint(pt), Vector3.up, out var h, i.H + 2f, ~0, QueryTriggerInteraction.Ignore)) ceil = Mathf.Max(ceil, h.point.y - fy);
            if (ceil < 0f) ceil = i.H;   // 天井に当たりが無い（見た目だけの板）
            if (ceil > i.H + 0.3f || ceil < i.H - 0.7f) { Main.Log($"fill ceil skip {room.name}: ceiling {ceil:0.00} vs {i.H:0.00}"); return 0; }
            float maxH = 0.975f - (i.H - ceil);   // 数え方（下の端が天井から 1 m 以内）に入る高さ
            string[] pool = { "SM_Ventilation_stack_01a", "SM_Ventilation_stack_01e", "SM_Ventilation_stack_01a", "SM_Ventilation_stack_01c" };
            bool alongX = i.SX >= i.SZ; float len = alongX ? i.SX : i.SZ, wid = alongX ? i.SZ : i.SX;
            int n = 0;
            // 壁ぎわから内へ 1.3 m ごとの列（部屋の中心の照明の列は空ける）
            var rows = new List<float>();
            for (float d = U(r, 0.5f, 0.8f); d < wid / 2f - 0.4f; d += 1.0f) { rows.Add(wid / 2f - d); rows.Add(-(wid / 2f - d)); }
            foreach (var off in rows)
            {
                if (n >= want) break;
                var nm = pool[r.Next(pool.Length)];
                for (float a = -len / 2f + U(r, 0.8f, 1.6f); a < len / 2f - 1.0f && n < want; )
                {
                    var go = P(parent, nm, 0f, 0f);
                    if (go == null) { if (Audit.Seeds > 0) Main.Log("fill ceil missing " + nm); nm = pool[(System.Array.IndexOf(pool, nm) + 1) % pool.Length]; a += 0.5f; continue; }
                    var lb = LocalBounds(go, parent.transform);
                    bool longX = lb.size.x >= lb.size.z; float yaw = (longX == alongX) ? 0f : 90f;
                    go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.localRotation;
                    lb = LocalBounds(go, parent.transform); float segL = alongX ? lb.size.x : lb.size.z;
                    if (segL < 0.3f || lb.size.y > maxH) { if (Audit.Seeds > 0) Main.Log($"fill ceil {room.name}: {nm} size {lb.size} maxH {maxH:0.00}"); Object.DestroyImmediate(go); nm = pool[(System.Array.IndexOf(pool, nm) + 1) % pool.Length]; a += 0.5f; continue; }
                    float cxy = a + segL / 2f;
                    if (cxy + segL / 2f > len / 2f - 0.8f) { Object.DestroyImmediate(go); break; }
                    var target = alongX ? new Vector3(cxy, 0f, off) : new Vector3(off, 0f, cxy);
                    go.transform.localPosition += new Vector3(target.x - lb.center.x, ceil - 0.02f - lb.max.y, target.z - lb.center.z);
                    { int tk = go.name.IndexOf(" ~", StringComparison.Ordinal); if (tk >= 0) go.name = go.name.Substring(0, tk); Settle.Tag(go, "c"); }
                    n++; FillCeil++; a += segL + 0.02f;
                }
            }
            return n;
        }

        static void Cut(Transform room, List<Density.Unit> us, Density.Cls c, int n, Func<string, bool> ok)
        {
            var names = new HashSet<string>(us.Where(u => u.C == c).Select(u => u.Name));
            bool Movable(Transform t) { for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name == "fill" || p.name == "sets" || p.name.StartsWith("set:")) return true; return false; }
            var list = room.GetComponentsInChildren<Transform>(false).Where(t => t != room && names.Contains(t.name) && (ok(t.name) || (Movable(t) && Settle.TagOf(t) != null && Settle.TagOf(t) != "x"))).ToList();
            // 分類が合う物だけ（同じ名前の別の大きさの物を消さない）
            list = list.Where(t => { var rs = t.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) return false; return us.Any(u => u.C == c && u.Name == t.name && (u.B.center - rs[0].bounds.center).sqrMagnitude < 4f); }).ToList();
            // 部屋の中で偏らないように、間引く物は並びの中から等間隔に
            if (Audit.Seeds > 0) Main.Log($"fill cut {room.name} {c} want {n} have {list.Count}: {string.Join(",", list.Take(6).Select(t => t.name))}");
            if (list.Count == 0) return;
            float step = Mathf.Max(1f, (float)list.Count / n);
            for (float f = 0f; f < list.Count && n > 0; f += step, n--) { var t = list[(int)f]; if (t != null) { Object.DestroyImmediate(t.gameObject); FillCut++; } }
        }

        // 壁ぎわに 1 つ（正面を部屋へ）。通り道・扉の前・他の物にかかれば置かない
        static int DiagF, DiagO;
        // 物（1）の数の累積表：任意の長方形の中に物があるかを 1 回で調べる
        static int[] Integral(Occ o)
        {
            int nx = o.NX, nz = o.NZ; var I = new int[(nx + 1) * (nz + 1)];
            for (int b = 0; b < nz; b++) { int row = 0; for (int a = 0; a < nx; a++) { row += o.G[b * nx + a] == 1 ? 1 : 0; I[(b + 1) * (nx + 1) + a + 1] = I[b * (nx + 1) + a + 1] + row; } }
            return I;
        }
        static int Box(Occ o, int[] I, int a0, int b0, int a1, int b1)   // 升目 a0..a1, b0..b1（両端を含む）。外は物あり
        {
            if (a0 < 0 || b0 < 0 || a1 >= o.NX || b1 >= o.NZ) return 1;
            int W = o.NX + 1; return I[(b1 + 1) * W + a1 + 1] - I[b0 * W + a1 + 1] - I[(b1 + 1) * W + a0] + I[b0 * W + a0];
        }
        static int BoxClamp(Occ o, int[] I, int a0, int b0, int a1, int b1)
        {
            a0 = Mathf.Max(0, a0); b0 = Mathf.Max(0, b0); a1 = Mathf.Min(o.NX - 1, a1); b1 = Mathf.Min(o.NZ - 1, b1);
            int W = o.NX + 1; return I[(b1 + 1) * W + a1 + 1] - I[b0 * W + a1 + 1] - I[(b1 + 1) * W + a0] + I[b0 * W + a0];
        }
        // 扉どうしが幅 1 m（物から 0.5 m 離れた線）でつながっているか。升目は 0.1 m、物（1）を 5 升ふくらませて塞ぐ
        static bool Connected(Info i, Occ o, int[] I, int ra0, int rb0, int ra1, int rb1)
        {
            // 0.3 m の粗い升目。升目の中心から 0.5 m 以内に物（または今置こうとしている物の長方形）があれば通れない
            const int F = 3, R = 5; int cx = o.NX / F, cz = o.NZ / F; var blk = new bool[cx * cz];
            int NW = o.NX + 1; var la = new int[cx]; var ha = new int[cx]; for (int a = 0; a < cx; a++) { la[a] = Mathf.Max(0, a * F + 1 - R); ha[a] = Mathf.Min(o.NX - 1, a * F + 1 + R) + 1; }
            for (int b = 0; b < cz; b++)
            {
                int fb = b * F + 1, lo = Mathf.Max(0, fb - R) * NW, hi = (Mathf.Min(o.NZ - 1, fb + R) + 1) * NW; bool inB = fb + R >= rb0 && fb - R <= rb1;
                for (int a = 0; a < cx; a++)
                {
                    bool bl = I[hi + ha[a]] - I[lo + ha[a]] - I[hi + la[a]] + I[lo + la[a]] > 0;
                    if (!bl && inB && a * F + 1 + R >= ra0 && a * F + 1 - R <= ra1) bl = true;
                    blk[b * cx + a] = bl;
                }
            }
            var starts = new List<int>();
            foreach (var (sd, off) in i.Cons)
            {
                var (dp, dn) = WallPoint(i, sd, off, 0f); var p = dp + dn * 0.7f; int a = o.Ix(p.x) / F, b = o.Iz(p.z) / F;
                if (a < 0 || b < 0 || a >= cx || b >= cz) continue;
                // 扉の口は壁ぎわなので、ふくらませた塞ぎから外す（物そのものの升は外さない）
                for (int db = -2; db <= 2; db++) for (int da = -2; da <= 2; da++) { int aa = a + da, bb = b + db; if (aa >= 0 && bb >= 0 && aa < cx && bb < cz && BoxClamp(o, I, aa * F, bb * F, aa * F + F - 1, bb * F + F - 1) == 0) blk[bb * cx + aa] = false; }
                starts.Add(b * cx + a);
            }
            if (starts.Count < 2) return true;
            var seen = new bool[cx * cz]; var qu = new Queue<int>(); if (blk[starts[0]]) return false; qu.Enqueue(starts[0]); seen[starts[0]] = true;
            while (qu.Count > 0) { int c = qu.Dequeue(); int a = c % cx, b = c / cx; void T(int aa, int bb) { if (aa < 0 || bb < 0 || aa >= cx || bb >= cz) return; int k = bb * cx + aa; if (seen[k] || blk[k]) return; seen[k] = true; qu.Enqueue(k); } T(a + 1, b); T(a - 1, b); T(a, b + 1); T(a, b - 1); }
            foreach (var st in starts) if (!seen[st]) return false;
            return true;
        }
        static int WallProp(GameObject parent, Info i, Occ occ, string n, System.Random r, bool free, int left)
        {
            // 壁に付ける物（背の高い棚・ロッカー・設備の箱・自販機）は床の真ん中に置かない（audit_v9：銀行の真ん中に書類棚が 1 つ）
            if (free && WallOnly.Any(w => n.StartsWith(w))) return 0;
            var go = n.StartsWith("group:") ? Group(parent, n.Substring(6), r) : n.StartsWith("ph_") || n.StartsWith("ms_") ? Cc(parent, n, 0f, 0f) : n == "bench" || n == "vending" ? Mdl(parent, n, Vector3.zero) : P(parent, n, 0f, 0f);
            if (go == null) return 0;
            if (!OldPool && WallYaw.TryGetValue(n, out var wy)) go.transform.localRotation = Quaternion.Euler(0f, wy, 0f) * go.transform.localRotation;
            int units = n.StartsWith("group:") ? go.GetComponentsInChildren<Transform>(false).Count(t => Settle.TagOf(t) != null) : 1;
            var lb = LocalBounds(go, parent.transform); var off = new Vector3(lb.center.x - go.transform.localPosition.x, 0f, lb.center.z - go.transform.localPosition.z);
            float w = lb.size.x, d = lb.size.z; var rot0 = go.transform.localRotation;
            for (int t = 0; t < 24; t++)
            {
                Vector3 c; Quaternion q;
                if (free)
                {
                    // 空いた升目を全部調べ、置ける所から選ぶ。通り道の帯（2）にも置けるが、置いた後に扉どうしが幅 1 m でつながっていること
                    if (t > 0) break;
                    float mg0 = i.Z == Zone.Mall ? 0.6f : 0.35f; var cands = new List<(Vector3, Quaternion)>(); var II = Integral(occ);
                    for (float x = -i.SX / 2f + 1f; x < i.SX / 2f - 1f; x += 0.3f) for (float z = -i.SZ / 2f + 1f; z < i.SZ / 2f - 1f; z += 0.3f)
                    {
                        if (occ.At(x, z) == 1) continue;
                        float ex0 = Mathf.Max(w, d) / 2f + 0.3f; bool inKeep = false;
                        foreach (var kr in i.Keep) if (x + ex0 > kr.xMin && x - ex0 < kr.xMax && z + ex0 > kr.yMin && z - ex0 < kr.yMax) { inKeep = true; break; }
                        if (inKeep) continue;
                        int rot = ((int)((x + z) * 10f) & 3); bool sw = (rot & 1) == 1; float hw = (sw ? d : w) / 2f + mg0, hd = (sw ? w : d) / 2f + mg0;
                        if (Box(occ, II, occ.Ix(x - hw), occ.Iz(z - hd), occ.Ix(x + hw), occ.Iz(z + hd)) != 0) continue;
                        cands.Add((new Vector3(x, 0f, z), Quaternion.Euler(0f, rot * 90f, 0f)));
                    }
                    if (cands.Count == 0) { DiagF++; break; }
                    bool found = false; c = Vector3.zero; q = Quaternion.identity;
                    for (int k2 = 0; k2 < 6 && !found; k2++)
                    {
                        var (cc, qq) = cands[r.Next(cands.Count)];
                        bool swp = Mathf.Abs(Mathf.DeltaAngle(qq.eulerAngles.y, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(qq.eulerAngles.y, 270f)) < 1f;
                        float hw2 = (swp ? d : w) / 2f, hd2 = (swp ? w : d) / 2f;
                        bool conn = Connected(i, occ, II, occ.Ix(cc.x - hw2), occ.Iz(cc.z - hd2), occ.Ix(cc.x + hw2), occ.Iz(cc.z + hd2));
                        if (conn) { c = cc; q = qq; found = true; } else DiagO++;
                    }
                    if (!found) break;

                }
                else
                {
                    var s = (Side)r.Next(4); float len = s == Side.N || s == Side.S ? i.SX : i.SZ;
                    float along = U(r, -len / 2f + w / 2f + 0.35f, len / 2f - w / 2f - 0.35f);
                    if (!WallFree(i, s, along, w / 2f + (Shops.Contains(KindOf2(i)) ? 1.2f : i.Z == Zone.Mall ? 2.5f : 0.8f))) continue;
                    var (wp, wn) = WallPoint(i, s, along, 0f); wp.y = 0f;
                    q = Quaternion.Euler(0f, Mathf.Atan2(wn.x, wn.z) * Mathf.Rad2Deg + U(r, -4f, 4f), 0f);
                    c = wp + wn * (WallT / 2f + d / 2f + (i.Z == Zone.Mall ? 0.14f : 0.10f));
                    { bool kp2 = false; foreach (var kr in i.Keep) if (kr.Contains(new Vector2(c.x, c.z))) { kp2 = true; break; } if (kp2) continue; }
                    // 本当の壁の面まで（壁の厚み・腰の出っ張りが部屋ごとに違う）：腰の高さで壁へ光線を当て、足りなければ離す
                    var pt = parent.transform; var wdir = pt.TransformDirection(-wn);
                    foreach (var hy in new[] { 0.04f, 0.15f, 0.5f, 1.0f })
                        if (Physics.Raycast(pt.TransformPoint(c + Vector3.up * hy), wdir, out var wh, d / 2f + 1f, ~0, QueryTriggerInteraction.Ignore) && !wh.transform.IsChildOf(go.transform) && wh.distance < d / 2f + 0.06f)
                            c += wn * (d / 2f + 0.06f - wh.distance);
                }
                bool ok = true;
                foreach (var (ds, doff) in i.Cons) { var (dp, _) = WallPoint(i, ds, doff, 0f); dp.y = 0f; if ((dp - c).magnitude < (free ? 1.6f : Shops.Contains(KindOf2(i)) ? 3f : i.Z == Zone.Mall ? 6f : 2.2f)) { ok = false; break; } }
                float mg = free ? -0.01f : 0.05f;
                for (float a = -w / 2f - mg; a <= w / 2f + mg && ok; a += 0.1f) for (float b = -d / 2f - mg; b <= d / 2f + mg && ok; b += 0.1f) { var p = c + q * new Vector3(a, 0f, b); if (occ.At(p.x, p.z) != 0) ok = false; }
                if (!ok) { DiagO++; continue; }
                go.transform.localRotation = q * rot0;
                go.transform.localPosition = new Vector3(c.x, go.transform.localPosition.y, c.z) - q * off;
                // 置いた形で、ほかの物・壁・腰の板に当たっていないか（升目では細い出っ張りが見えない）
                Physics.SyncTransforms(); bool hitAny = false;
                // 自分の当たりが無い物（ゲームのパレットなど）もあるので、見た目の外形の箱で調べる
                var rs0 = go.GetComponentsInChildren<Renderer>(false);
                if (rs0.Length > 0)
                {
                    var wb = rs0[0].bounds; foreach (var rr in rs0) wb.Encapsulate(rr.bounds);
                    var ext = new Vector3(wb.extents.x * 0.92f, Mathf.Max(0.01f, wb.extents.y * 0.9f), wb.extents.z * 0.92f);
                    foreach (var o2 in Physics.OverlapBox(wb.center + Vector3.up * 0.015f, ext, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                        if (!o2.transform.IsChildOf(go.transform) && o2.GetComponentInParent<CharacterController>() == null) { hitAny = true; break; }
                }
                if (hitAny) { DiagO++; if (free) break; continue; }
                float e = Mathf.Max(w, d) / 2f + 0.1f;
                occ.Mark(c.x - e, c.z - e, c.x + e, c.z + e, 1);
                int placed = units;
                // 箱は積む（倉庫・荷さばき・工事の本編の部屋のように）
                bool boxy = n.Contains("Box") || n.Contains("Crate") || n.Contains("crate") || n.Contains("box");
                if (boxy && left > 1 && lb.size.y < 0.9f && Mathf.Min(w, d) >= 0.38f && r.NextDouble() < 0.6)
                {
                    var top = n.StartsWith("ph_") || n.StartsWith("ms_") ? Cc(parent, n, 0f, 0f) : P(parent, n, 0f, 0f);
                    if (top != null)
                    {
                        top.transform.localRotation = q * Quaternion.Euler(0f, U(r, -10f, 10f), 0f) * rot0;
                        top.transform.localPosition = new Vector3(c.x, top.transform.localPosition.y, c.z) - q * off;
                        Drop(top, 0f, 0f, lb.size.y + 0.04f); placed++;
                        if (left > 2 && r.NextDouble() < 0.5)
                        {
                            var t3 = n.StartsWith("ph_") || n.StartsWith("ms_") ? Cc(parent, n, 0f, 0f) : P(parent, n, 0f, 0f);
                            if (t3 != null) { t3.transform.localRotation = q * Quaternion.Euler(0f, U(r, -12f, 12f), 0f) * rot0; t3.transform.localPosition = new Vector3(c.x, t3.transform.localPosition.y, c.z) - q * off; Drop(t3, 0f, 0f, lb.size.y * 2f + 0.08f); placed++; }
                        }
                    }
                }
                return placed;
            }
            Object.DestroyImmediate(go); return 0;
        }

        // 小物 2〜3 個のかたまり：壁ぎわ（壁から 0.3〜0.7 m）か什器の脇。物理で落とす
        static int SmallCluster(GameObject parent, Info i, Occ occ, List<Density.Unit> us, string[] pool, System.Random r, int want)
        {
            for (int t = 0; t < 20; t++)
            {
                Vector3 c;
                var bigs = us.Where(u => u.C == Density.Cls.Big && u.B.size.y > 0.3f).ToList();
                if (bigs.Count > 0 && r.NextDouble() < 0.5)
                {
                    var bu = bigs[r.Next(bigs.Count)]; var lc = parent.transform.InverseTransformPoint(bu.B.center);
                    float ex = Mathf.Max(bu.B.extents.x, bu.B.extents.z) + 0.35f; float ang = U(r, 0f, Mathf.PI * 2f);
                    c = new Vector3(lc.x + Mathf.Cos(ang) * ex, 0f, lc.z + Mathf.Sin(ang) * ex);
                }
                else
                {
                    var s = (Side)r.Next(4); float len = s == Side.N || s == Side.S ? i.SX : i.SZ;
                    float along = U(r, -len / 2f + 0.8f, len / 2f - 0.8f);
                    if (!WallFree(i, s, along, 0.8f)) continue;
                    var (wp, wn) = WallPoint(i, s, along, 0f); wp.y = 0f;
                    c = wp + wn * U(r, 0.35f, 0.75f);
                }
                // 小物は通り道の帯（2）にも落ちていてよい（踏んで通れる）。物の上・店の区画（Keep）は不可
                if (occ.At(c.x, c.z) == 1 || occ.At(c.x + 0.25f, c.z) == 1 || occ.At(c.x - 0.25f, c.z) == 1 || occ.At(c.x, c.z + 0.25f) == 1 || occ.At(c.x, c.z - 0.25f) == 1) continue;
                bool kp = false; foreach (var kr in i.Keep) if (kr.Contains(new Vector2(c.x, c.z))) { kp = true; break; }
                if (kp) continue;
                bool nearDoor = false; foreach (var (ds, doff) in i.Cons) { var (dp, _) = WallPoint(i, ds, doff, 0f); dp.y = 0f; if ((dp - c).magnitude < 2.4f) { nearDoor = true; break; } }
                if (nearDoor) continue;
                // 通り道の帯の上は当たりの無い平たい物だけ（箱・缶は通り道を塞ぐ：audit の通り道）
                bool onAisle = occ.At(c.x, c.z) == 2 || occ.At(c.x + 0.4f, c.z) == 2 || occ.At(c.x - 0.4f, c.z) == 2 || occ.At(c.x, c.z + 0.4f) == 2 || occ.At(c.x, c.z - 0.4f) == 2;
                var usePool = onAisle ? pool.Where(n0 => n0 == "box:rag" || n0 == "box:cloth" || n0 == "box:tray" || n0 == "Paper_On_Floor" || n0 == "Papers" || n0 == "Newspaper").ToArray() : pool;
                if (usePool.Length == 0) continue;
                // 当たりのある小物（箱・缶・ポリタンク）は、置いても扉どうしが幅 1 m でつながること
                if (!onAisle && !Connected(i, occ, Integral(occ), occ.Ix(c.x - 0.4f), occ.Iz(c.z - 0.4f), occ.Ix(c.x + 0.4f), occ.Iz(c.z + 0.4f))) continue;
                var set = Child(parent, "set:clutter"); set.transform.localPosition = c;
                int n = 0;
                for (int k = 0; k < want; k++)
                {
                    var nm = usePool[r.Next(usePool.Length)];
                    var px = U(r, -0.3f, 0.3f); var pz = U(r, -0.3f, 0.3f);
                    GameObject go = nm.StartsWith("box:") ? ClutterBox(set, nm.Substring(4), new Vector3(px, 0f, pz), r)
                        : (SmallItems.Contains(nm) ? Small(set, nm, px, pz, U(r, 0f, 360f), true, r, 0.06f + k * 0.12f) : Drop(P(set, nm, px, pz, U(r, 0f, 360f)), U(r, -20f, 20f), 0f, 0.06f + k * 0.12f));
                    if (go != null) n++;
                }
                if (n == 0) { Object.DestroyImmediate(set); continue; }
                occ.Mark(c.x - 0.35f, c.z - 0.35f, c.x + 0.35f, c.z + 0.35f, 1);
                FillSmall += n; return n;
            }
            return 0;
        }
        static GameObject ClutterBox(GameObject s, string kind, Vector3 c, System.Random r)
        {
            switch (kind)
            {
                case "can": return DBox(s, "empty can", c, new Vector3(0.07f, 0.11f, 0.07f), Lib.Plain("tin can", new Color(0.45f, 0.44f, 0.4f), 0.5f, 0.6f), r, 0.05f);
                case "brick": return DBox(s, "brick", c, new Vector3(0.22f, 0.07f, 0.1f), Lib.Plain("brick", new Color(0.42f, 0.2f, 0.14f), 0.15f), r, 0.05f);
                case "chunk": return DBox(s, "concrete chunk", c, new Vector3(U(r, 0.12f, 0.26f), U(r, 0.08f, 0.14f), U(r, 0.1f, 0.22f)), Lib.M("concrete_floor_damaged_01", new Color(0.5f, 0.49f, 0.46f)), r, 0.05f);
                case "goods": return DBox(s, "spilled goods", c, new Vector3(U(r, 0.12f, 0.2f), U(r, 0.06f, 0.12f), U(r, 0.08f, 0.14f)), Lib.M("gen_products"), r, 0.05f);
                case "rx": return DBox(s, "pill box", c, new Vector3(0.14f, 0.06f, 0.09f), Lib.M("gen_products_rx"), r, 0.05f);
                case "rag": return DBox(s, "rag", c, new Vector3(0.35f, 0.02f, 0.3f), Lib.Plain("rag", new Color(0.32f, 0.3f, 0.26f), 0.1f), r, 0.03f, false);
                case "binder": return DBox(s, "binder", c, new Vector3(0.3f, 0.05f, 0.26f), Lib.Plain("binder", new Color(0.12f, 0.18f, 0.32f), 0.3f), r, 0.05f);
                case "tool": return DBox(s, "hand tool", c, new Vector3(0.28f, 0.03f, 0.05f), Lib.Plain("tool", new Color(0.15f, 0.15f, 0.16f), 0.5f, 0.7f), r, 0.04f);
                case "tray": return DBox(s, "tray", c, new Vector3(0.42f, 0.02f, 0.3f), Lib.Plain("tray", new Color(0.45f, 0.18f, 0.08f), 0.5f), r, 0.04f, false);
                case "cloth": return DBox(s, "dropped cloth", c, new Vector3(0.5f, 0.025f, 0.38f), Lib.Plain("cloth 2", new Color(0.5f, 0.48f, 0.42f), 0.1f), r, 0.03f, false);
                case "device": return DBox(s, "device box", c, new Vector3(0.4f, 0.1f, 0.3f), Lib.Plain("device box", new Color(0.12f, 0.13f, 0.15f), 0.4f), r, 0.05f);
                default: return null;
            }
        }

        // 壁の貼り紙（告知・立入禁止）。他の壁の物・背の高い什器にかからない所
        static bool WallNote(GameObject parent, Info i, List<Density.Unit> us, Transform room, System.Random r)
        {
            string[] notes = { "gen_notice_closed", "gen_notice_keepout" };
            for (int t = 0; t < 16; t++)
            {
                var s = (Side)r.Next(4); float len = s == Side.N || s == Side.S ? i.SX : i.SZ;
                float along = U(r, -len / 2f + 0.6f, len / 2f - 0.6f);
                if (!WallFree(i, s, along, 0.5f)) continue;
                float y = U(r, 1.3f, 1.7f);
                var (wp, wn) = WallPoint(i, s, along, y);
                var world = room.TransformPoint(wp + wn * 0.05f);
                // 本当の壁の面か（店の正面・柱の出っ張りではない）：4 隅から壁へ光線
                bool flat = true;
                foreach (var cr in new[] { new Vector2(-0.22f, -0.32f), new Vector2(0.22f, -0.32f), new Vector2(-0.22f, 0.32f), new Vector2(0.22f, 0.32f) })
                {
                    var side = Vector3.Cross(Vector3.up, wn).normalized;
                    var o = room.TransformPoint(wp + wn * 0.3f + side * cr.x + Vector3.up * cr.y);
                    if (!Physics.Raycast(o, room.TransformDirection(-wn), out var hh, 0.5f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(hh.distance - 0.3f) > 0.02f) { flat = false; break; }
                }
                if (!flat) continue;
                var probe = new Bounds(world, new Vector3(0.7f, 0.9f, 0.7f));
                if (us.Any(u => (u.C == Density.Cls.Wall || u.C == Density.Cls.Big) && u.B.Intersects(probe))) continue;
                var q = Wl(B(parent, "notice", wp + wn * 0.012f, new Vector3(0.42f, 0.6f, 0.01f), Lib.M(notes[r.Next(2)], new Color(0.8f, 0.78f, 0.72f)), col: false, fit: true));
                if (q == null) return false;
                q.transform.localRotation = Quaternion.LookRotation(-wn) * Quaternion.Euler(0f, 0f, U(r, -6f, 6f));
                us.Add(new Density.Unit { B = new Bounds(room.TransformPoint(wp), new Vector3(0.45f, 0.6f, 0.45f)), C = Density.Cls.Wall, Name = "notice" });
                return true;
            }
            return false;
        }

        // 部屋の種類ごとの足す物（その部屋にあっておかしくない物だけ：audit の ItemRules に合わせる）
        // 組（1 つの置き場所に意味のあるまとまり）：食卓と椅子、パレットの上の箱、机と椅子と書類棚
        static GameObject Group(GameObject parent, string kind, System.Random r)
        {
            var c = Child(parent, "set:" + kind);
            switch (kind)
            {
                case "dining":
                    Mdl(c, "food_table", Vector3.zero, U(r, -5f, 5f));
                    foreach (var (x, z, y) in new[] { (0.85f, 0f, -90f), (-0.85f, 0f, 90f), (0f, 0.85f, 180f), (0f, -0.85f, 0f) })
                        if (r.NextDouble() < 0.8) P(c, r.Next(2) == 0 ? "Chair_02_B" : "ChairA", x, z, y + U(r, -15f, 15f));
                    break;
                case "pallet":
                    P(c, "Pallet", 0f, 0f, 0f);
                    var bx = Patterns ? new[] { "Cardboard_Box", "Wooden_Crate" } : new[] { "Cardboard_Box_A", "Wooden_Crate" };   // play1 10：積むのは閉じた箱
                    for (int k = 0; k < 4; k++) if (r.NextDouble() < 0.85) Drop(P(c, bx[r.Next(bx.Length)], (k % 2 - 0.5f) * 0.5f, (k / 2 - 0.5f) * 0.45f, U(r, -6f, 6f)), 0f, 0f, 0.2f);
                    break;
                case "desk":
                    Cc(c, "ph_metal_office_desk", 0f, 0f, 0f);
                    P(c, "ChairOffice02_black", U(r, -0.2f, 0.2f), 0.75f, 180f + U(r, -30f, 30f));
                    if (r.NextDouble() < 0.6) P(c, "FileCabinet_01", 1.05f, -0.05f, 0f);
                    break;
            }
            if (c.transform.childCount == 0) { Object.DestroyImmediate(c); return null; }
            return c;
        }
        // FIX_REQUEST 3/4 とユーザー指示（2026-12-06）：大物は本編の他マップの物で採点 5 以上・背の高い物を優先（棚・ロッカー・ベンチ・自販機・設備箱）。
        //   FP_MALL_OLDPOOL=1 で前の一覧
        static readonly bool OldPool = Environment.GetEnvironmentVariable("FP_MALL_OLDPOOL") == "1";
        // 壁ぎわに置く時の追加の向き（Kit.P の 180 度の後）：正面（扉・引き出し・座面）を部屋へ、長い辺を壁に沿わせる。
        //   スタジオの単体写真（docs/rework/triage/shots3）で正面の面を見て決めた
        static readonly Dictionary<string, float> WallYaw = new Dictionary<string, float>
        {
            ["Locker_02_B"] = 270f, ["Rack"] = 270f, ["Rack_A"] = 270f, ["cupboard1"] = 90f, ["SM_Open_Cupboard_NN5"] = 90f,
            ["FileCabinetC"] = 0f /* 物は FileCabinet_01 に差し替わる（Lib.Alias）。こちらは正面が逆で、180 だと 6 台が壁を向いていた（2026-12-24） */, ["Cupboard"] = 90f /* 扉は +x の側。180 だと横を向いて 1.2m 出っぱっていた */, ["UtilitiesBox"] = 180f, ["ElectricBox"] = 180f, ["Relaybox_openable"] = 180f,
            ["VendingMachine1"] = 180f, ["VendingMachine2"] = 180f, ["Bench_04"] = 90f, ["Bench_01"] = 90f, ["Sofa"] = 180f, ["Generator"] = 90f, ["AirConditioner_B"] = 90f,
        };
        static readonly string[] WallOnly = { "Shelf_", "Locker", "Cupboard", "cupboard", "FileCabinet", "UtilitiesBox", "ElectricBox", "Relaybox", "SM_Open_Cupboard", "VendingMachine", "Metal_Shelf", "Rack" };
        static string[] BigPool(RK k) => OldPool ? BigPoolOld(k) : k switch
        {
            RK.Storage or RK.Dock => new[] { "group:pallet", "group:pallet", "Metal_Shelf_Tarped", "Rack", "Rack_A", "Metal_Shelf" },
            RK.BackHall or RK.Stairs => new[] { "Metal_Shelf", "Metal_Shelf_Tarped", "Rack_A", "Locker_02_B" },
            RK.Machine => new[] { "UtilitiesBox", "Relaybox_openable", "Generator", "AirConditioner_B", "ElectricBox", "Metal_Shelf", "Barrel_Blue" },
            RK.Security => new[] { "group:desk", "Locker_02_B", "Shelf_09_Full", "Cupboard", "LockerRooms", "Metal_Shelf", "Locker_02_D" },
            RK.Toilet => new[] { "TrashBin", "ms_plastic_crate|ph_plastic_crate_03" },
            RK.Locker => new[] { "Locker_02_B", "Locker_02_D", "LockerRooms", "Locker_01_LG" },   // cupboard1 は物理で落とすと床に沈んで白い箱に見えた（r40）：埋め物には使わない
            RK.Works or RK.Border => new[] { "group:pallet", "group:pallet", "Rack", "Barrel_Blue", "Generator", "Wooden_Crate", "Trolley", "ph_concrete_road_barrier", "Wheelbarrow", "SM_Pallet" },
            RK.SiteOffice => new[] { "group:desk", "FileCabinetC", "Metal_Shelf", "Shelf_09", "Cupboard", "ChairOffice02_black" },
            RK.Start => new[] { "group:desk", "Bench_04", "Plant 2", "VendingMachine1", "Sofa", "FileCabinetC", "Metal_Shelf", "Trashcan_A" },
            RK.Mall or RK.Atrium => new[] { "Bench_04", "Bench_01", "VendingMachine1", "VendingMachine2", "Plant01", "Plant 2", "Trashcan_A", "BeltBarrier" },
            RK.FoodHall or RK.FoodCourt => new[] { "group:dining", "group:dining", "group:dining", "VendingMachine2", "SM_Refrigerator_NN", "Trashcan_A", "Plant 2" },
            RK.Grocery => new[] { "group:pallet", "Rack", "Rack_A", "Metal_Shelf", "Trolley", "SM_Refrigerator_NN" },
            RK.Pharmacy => new[] { "Rack_A", "Metal_Shelf", "Shelf_09", "FileCabinetC", "SM_Open_Cupboard_NN5" },
            RK.Electronics => new[] { "Rack", "Metal_Shelf", "group:desk", "group:pallet", "Cardboard_Box_A", "FileCabinetC" },
            RK.Apparel or RK.Outdoor => new[] { "Rack", "Metal_Shelf", "SM_Open_Cupboard_NN5", "Plant 2", "group:pallet" },
            RK.Bank => new[] { "FileCabinetC", "Cupboard", "Bench_04", "Cupboard" },
            _ => new[] { "Cardboard_Box_A", "Wooden_Crate" },
        };
        static string[] BigPoolOld(RK k) => k switch
        {
            RK.Storage or RK.Dock => new[] { "group:pallet", "group:pallet", "Wooden_Crate", "Barrel_Blue", "Cardboard_Box_A", "Cardboard_Box_C", "BoxPortable_E", "ms_plastic_crate|ph_plastic_crate_03", "ph_wooden_crate_02", "ph_cardboard_box_01", "Pallet", "Metal_Shelf" },
            RK.BackHall or RK.Stairs => new[] { "Cardboard_Box_A", "Cardboard_Box_C", "Wooden_Crate", "ms_plastic_crate|ph_plastic_crate_03", "TrashCan", "FileCabinet_01" },
            RK.Machine => new[] { "Barrel_Blue", "ph_portable_generator", "ph_propane_tank", "ms_plastic_crate|ph_plastic_crate_03", "Wooden_Crate", "Metal_Shelf" },
            RK.Security => new[] { "group:desk", "group:desk", "FileCabinet_01", "FileCabinet_02", "ChairOffice02_black", "Cardboard_Box_A", "ph_metal_office_desk", "Locker", "Drawer", "LockerRoomA", "Cupboard" },
            RK.Toilet => new[] { "TrashCanB", "ms_plastic_crate|ph_plastic_crate_03" },
            RK.Locker => new[] { "Locker", "LockerRooms", "Locker_01_LG", "Cardboard_Box_A", "ms_plastic_crate|ph_plastic_crate_03" },
            RK.Works or RK.Border => new[] { "group:pallet", "Pallet", "Wooden_Crate", "Barrel_Blue", "ph_wooden_crate_02", "ph_propane_tank", "ph_concrete_road_barrier", "ms_plastic_crate|ph_plastic_crate_03", "Cardboard_Box_C", "ph_tool_cart", "Wheelbarrow" },
            RK.SiteOffice => new[] { "group:desk", "FileCabinet_01", "ChairOffice02_black", "ph_metal_office_desk", "Cardboard_Box_A", "ph_plastic_monobloc_chair_01", "Wooden_Crate" },
            RK.Start => new[] { "group:desk", "bench", "Plant02", "Plant03", "ChairA", "TrashCan", "Cardboard_Box_A", "FileCabinet_01" },
            RK.Mall or RK.Atrium => new[] { "bench", "bench", "vending", "Plant02", "Plant03", "TrashCan", "Trolley", "BeltBarrier", "Cardboard_Box_A", "ph_plastic_monobloc_chair_01" },
            RK.FoodHall or RK.FoodCourt => new[] { "group:dining", "group:dining", "group:dining", "Chair_02_B", "ChairA", "TrashCan", "Plant02", "ph_plastic_monobloc_chair_01", "Cardboard_Box_A" },
            RK.Grocery => new[] { "group:pallet", "Trolley", "Cardboard_Box_A", "BoxPortable_E", "ms_plastic_crate|ph_plastic_crate_03", "Pallet" },
            RK.Pharmacy => new[] { "Cardboard_Box_A", "ms_plastic_crate|ph_plastic_crate_03", "FileCabinet_01" },
            RK.Electronics => new[] { "group:pallet", "group:desk", "Cardboard_Box_A", "Cardboard_Box_C", "BoxPortable_E", "ChairOffice02_black" },
            RK.Apparel or RK.Outdoor => new[] { "group:pallet", "Cardboard_Box_A", "ms_plastic_crate|ph_plastic_crate_03", "Plant03", "ChairA" },
            RK.Bank => new[] { "FileCabinet_01", "FileCabinet_02", "ChairOffice02_black", "Plant02", "Cardboard_Box_A" },
            _ => new[] { "Cardboard_Box_A", "Wooden_Crate" },
        };
        static string[] DeskPool(RK k) => k switch
        {
            RK.Security => new[] { "group:desk", "group:desk", "Keyboard", "Mouse", "RingBinderB", "PaperTray", "RadioSets", "PaperStack_A", "Folder_Open", "PaperCup", "box:binder" },
            RK.SiteOffice => new[] { "group:desk", "RingBinderB", "PaperStack_A", "Folder_Open", "box:binder", "PaperCup", "box:tool", "Papers" },
            RK.Start or RK.Bank => new[] { "Keyboard", "Mouse", "RingBinderB", "PaperTray", "PencilBox_filled", "PaperStack_A", "Folder_Open", "PaperCup" },
            RK.Locker or RK.Storage or RK.Machine => new[] { "box:can", "box:tool", "BottleEmpty", "PaperCup", "box:rag" },
            _ => new string[0],
        };
        static string[] SmallPool(RK k) => k switch
        {
            RK.Storage or RK.Dock or RK.BackHall or RK.Stairs => new[] { "BoxPortable_B", "BoxPortable_D", "box:can", "box:rag", "PaperStack_A", "CrumpledPaper", "BottleEmpty", "box:tool", "Papers", "ph_metal_jerrycan" },
            RK.Machine => new[] { "box:tool", "box:rag", "box:can", "ph_metal_jerrycan", "SM_Bucket_01", "BottleEmpty" },
            RK.Security or RK.SiteOffice or RK.Start or RK.Bank => new[] { "Papers", "Paper_On_Floor", "Folder_Open", "PaperStack_A", "box:binder", "PaperCup", "Newspaper", "CrumpledPaper", "Keyboard", "RingBinderB", "PaperTray", "Briefcase", "BoxPortable_F", "BoxOpen", "box:can", "Mouse", "RadioSets" },
            RK.Toilet => new[] { "ToiletPaper", "box:rag", "CrumpledPaper", "SM_Bucket_01", "BottleEmpty" },
            RK.Locker => new[] { "box:cloth", "box:rag", "BottleEmpty", "Newspaper", "CrumpledPaper" },
            RK.Works or RK.Border => new[] { "group:pallet", "box:brick", "box:tool", "box:can", "ph_cement_bag", "ph_metal_jerrycan", "BoxPortable_B", "BottleEmpty", "box:rag" },
            RK.Mall or RK.Atrium or RK.FoodHall => new[] { "PaperCup", "Newspaper", "CrumpledPaper", "Papers", "BottleEmpty", "box:can", "box:goods", "box:tray" },
            RK.FoodCourt => new[] { "PaperCup", "box:tray", "box:can", "CrumpledPaper", "BottleEmpty" },
            RK.Grocery => new[] { "group:pallet", "box:goods", "box:can", "BoxPortable_B", "CrumpledPaper", "Papers" },
            RK.Pharmacy => new[] { "box:rx", "BoxPortable_B", "Papers", "CrumpledPaper" },
            RK.Electronics => new[] { "group:pallet", "group:desk", "box:device", "BoxPortable_B", "Papers", "CrumpledPaper", "Newspaper" },
            RK.Apparel or RK.Outdoor => new[] { "group:pallet", "box:cloth", "BoxPortable_B", "Papers", "CrumpledPaper" },
            _ => new[] { "Papers", "CrumpledPaper" },
        };
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 部屋パターン（REBUILD_REQUEST）：原型を作る時点で、中身を本編の部屋のように整える一括処理。
    //   ・大物の向きを建物の格子（0/90/180/270 度）にそろえる（倒れた物＝落とす物は除く）
    //   ・同じ小物はパターンの中で 3 個まで
    public static partial class Kit
    {
        public static int YawSnapped, RepeatsCut;
        const float BigSide = 0.6f;

        public static int FillBaked, TilesHinged;
        static void PatternPass(GameObject g)
        {
            Stage("p.BakeFill", () => BakeFill(g)); PatternRest(g);
        }
        static void PatternRest(GameObject g)
        {
            Stage("p.HingeTiles", () => HingeTiles(g));
            Stage("p.TidyLitter", () => TidyLitter(g));
            Stage("p.SnapYaw", () => SnapYaw(g));
            Stage("p.CapRepeats", () => CapRepeats(g));
            Stage("p.Retexture", () => Retexture(g));
            Stage("p.AnchorLone", () => AnchorLone(g));
            Stage("p.AnchorSmall", () => AnchorSmall(g));
            Stage("p.WallLine", () => WallLine(g));
            Stage("p.CoverPass", () => CoverPass(g));
            Stage("p.RemoveBanned", () => RemoveBanned(g));
            Stage("p.BigRule", () => BigRule(g));
            Stage("p.StockShelves", () => StockShelves(g));
            Stage("p.Census", () => Census(g));
        }

        // ---- 大型オブジェクトの数え方（FIX_REQUEST 3）：大物＝高さ ≥ 身長、または 幅・奥行き ≥ 身長で 高さ ≥ 1 m。
        //   置かれた床面積（外形の床への投影）のうち大物の占める割合、小物の数と大物 1 つあたり、大物の上・中・すぐ脇（0.5 m）にある小物の割合
        public static float PlayerH = 1.70f;   // 本編のプレイヤーの身長（CharacterController の高さ、2026-12-06 に測定）
        public static readonly Dictionary<string, (int big, int small, float area, float attached)> CensusAll = new();
        public static bool IsBig(Bounds b) => b.size.y >= PlayerH - 0.02f || (Mathf.Max(b.size.x, b.size.z) >= PlayerH - 0.02f && b.size.y >= 0.98f);
        // FIX_REQUEST 4：単体採点（3 人の中央値）で 5 点未満のアセットは置かない（docs/rework/asset_triage.md）。載っている物ごと消す
        // アセットの採点（docs/rework/asset_triage.md、3 人の中央値）で 5 未満の物。置き換え先のある物は Lib.PropAlias で本編の別の物に替える
        public static readonly HashSet<string> Banned = new(StringComparer.OrdinalIgnoreCase) {
            "Mouse", "bedroll", "Papers", "Newspaper", "shutter_half", "Locker_01_LG", "Mattress_02", "Paper_On_Floor", "SM_Ventilation_stack_01e", "SM_Ventilation_stack_01a", "Folder_Open", "ceiling hole", "ceiling_hang", "cables_b", "cables_a",
            "PaperCup", "PaperTray", "Briefcase", "empty can", "binder", "hanging frame", "shutter_bent", "clothes_rack", "FireHoseReel", "hanging tile hinge",
            "cover directory", "cover planter", "hanging sign", "display_el", "TV_for_wall", "spilled goods", "tray", "cover sandbag wall", "board stack",
            "Garbage_Set_A", "rag", "cover board stack", "ceiling gap", "hanging tile", "dropped cloth", "vault door", "ph_CashRegister_01", "clothes_rack garment",
            "tv_wall", "repair counter", "device box", "hand tool", "brick", "ControlPanel_01_A", "tank", "Duct_SM",
            "CCTVMonitor_Mounted_02", "CCTVMonitor_Mounted_01", "fallen ceiling tile", "ph_metal_office_desk", "CoatRack", "info desk body" };
        public static int BannedCut;
        static void RemoveBanned(GameObject g)
        {
            if (Banned.Count == 0) return;
            foreach (var t in Placed(g))
            {
                if (t == null || !Banned.Contains(G2Show.AssetBase(t.name))) continue;
                var b = LocalBounds(t, g.transform); foreach (var rd in Riders(g, t, b)) if (rd != null) Object.DestroyImmediate(rd.gameObject);
                Object.DestroyImmediate(t.gameObject); BannedCut++;
            }
        }

        // FIX_REQUEST 3：小物は大物の上・中・すぐ脇（0.5 m 以内）だけ。大物 1 つあたり平均 3 個まで。
        //   離れた小物は消す（載っている物ごと）。多すぎる分は、床の散らかり（d）→ 大物から遠い物の順に消す
        public static int SmallCut, SmallCapped;
        public static bool BigRuleOff = Environment.GetEnvironmentVariable("FP_MALL_BIGRULE") == "0";
        static void BigRule(GameObject g)
        {
            if (BigRuleOff) return;
            var room = g.transform;
            var all = Placed(g).Where(t => { var tg = Settle.TagOf(t); return tg != "w" && tg != "c" && !t.name.StartsWith("d:"); })
                .Select(t => (t, b: LocalBounds(t, room))).Where(x => x.b.size.sqrMagnitude > 1e-4f).ToList();
            var bigs = all.Where(x => IsBig(x.b)).Select(x => x.b).ToList();
            float Dist(Bounds s) { float best = 99f; foreach (var bb in bigs) { float dx = Mathf.Max(0f, Mathf.Max(bb.min.x - s.max.x, s.min.x - bb.max.x)), dz = Mathf.Max(0f, Mathf.Max(bb.min.z - s.max.z, s.min.z - bb.max.z)); bool vert = s.min.y <= bb.max.y + 0.2f; float d = vert ? Mathf.Sqrt(dx * dx + dz * dz) : 99f; if (d < best) best = d; } return best; }
            // 残す小物：必須の物（レジ・ATM など）、明かりの器具（消すと光だけ残る）、遮蔽物（CoverPass が見通しのために置いた物）
            bool Req(Transform t) => IsSeek(t.name) || (t.parent != null && t.parent.name == "service counter") || Required[0].Any(w => t.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) || t.GetComponentInChildren<Light>(true) != null
                || t.name.StartsWith("cover", StringComparison.OrdinalIgnoreCase) || t.name.IndexOf("bench", StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("lamp", StringComparison.OrdinalIgnoreCase) >= 0;
            void Kill(Transform t, Bounds b) { foreach (var rd in Riders(g, t, b)) if (rd != null) Object.DestroyImmediate(rd.gameObject); Object.DestroyImmediate(t.gameObject); }
            var keep = new List<(Transform t, Bounds b, float d)>();
            foreach (var (t, b) in all.Where(x => !IsBig(x.b)).OrderByDescending(x => x.b.min.y))   // 上に載った物から（下の物を消すと一緒に消える）
            {
                if (t == null) continue;
                float d = Dist(b);
                if (d <= 0.5f || Req(t)) { keep.Add((t, b, d)); continue; }
                Kill(t, b); SmallCut++;
            }
            int cap = 3 * bigs.Count;
            var extra = keep.Where(x => x.t != null && !Req(x.t)).OrderByDescending(x => Settle.TagOf(x.t) == "d" ? 1 : 0).ThenByDescending(x => x.d).ToList();
            int have = keep.Count(x => x.t != null);
            foreach (var x in extra) { if (have <= cap) break; if (x.t == null) continue; Kill(x.t, x.b); have--; SmallCapped++; }
            // 大物の面積が 80% に届かない部屋（census）：床を占める小物を、面積の大きい順に減らす（必須の物・遮蔽物・宝箱の台の木箱は残す）
            const float C = 0.25f;
            float Share()
            {
                var ob = new HashSet<(int, int)>(); var oa = new HashSet<(int, int)>();
                void M(Bounds b, HashSet<(int, int)> set) { for (int i = Mathf.FloorToInt(b.min.x / C); i <= Mathf.FloorToInt(b.max.x / C); i++) for (int j = Mathf.FloorToInt(b.min.z / C); j <= Mathf.FloorToInt(b.max.z / C); j++) set.Add((i, j)); }
                foreach (var t in Placed(g))
                {
                    var tg = Settle.TagOf(t); if (tg == "w" || tg == "c" || t.name.StartsWith("d:")) continue;
                    var b = LocalBounds(t, room); if (b.size.sqrMagnitude < 1e-4f || (b.min.y > 0.6f && tg != "x")) continue;
                    if (IsBig(b)) { M(b, ob); M(b, oa); } else if (b.min.y <= 0.6f) M(b, oa);
                }
                return oa.Count > 0 ? ob.Count / (float)oa.Count : 1f;
            }
            var floorSmall = Placed(g).Where(t => { var tg = Settle.TagOf(t); return tg != "w" && tg != "c" && tg != "x" && !t.name.StartsWith("d:") && !Req(t) && t.name.IndexOf("crate", StringComparison.OrdinalIgnoreCase) < 0; })
                .Select(t => (t, b: LocalBounds(t, room))).Where(x => x.b.min.y <= 0.6f && !IsBig(x.b) && x.b.size.sqrMagnitude > 1e-4f).OrderByDescending(x => x.b.size.x * x.b.size.z).ToList();
            foreach (var x in floorSmall) { if (Share() >= 0.8f) break; if (x.t == null) continue; Kill(x.t, x.b); SmallCapped++; }
        }

        static void Census(GameObject g)
        {
            var room = g.transform; var bigs = new List<Bounds>(); var smalls = new List<Bounds>();
            _info.TryGetValue(g, out var inf);
            foreach (var t in Placed(g))
            {
                var tg = Settle.TagOf(t); if (tg == "w" || tg == "c") continue;
                if (t.name.StartsWith("d:")) continue;
                var b = LocalBounds(t, room); if (b.size.sqrMagnitude < 1e-4f) continue;
                if (b.min.y > 0.6f && b.min.y < 3.5f && tg != "x") continue;   // 載せた物は床面積に数えない（小物の数には入れる）。3.5 m より上は 2 階の床の物
                bool big = IsBig(b); (big ? bigs : smalls).Add(b);
                if (big && inf != null)
                {
                    // 目録（FIX_REQUEST 5）：何・どこ（壁ぎわ／中央）・向き
                    float wall = Mathf.Min(inf.SX / 2f - Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), inf.SZ / 2f - Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
                    var fw = room.InverseTransformDirection(t.forward); float yaw = Mathf.Repeat(Mathf.Round(Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg / 90f) * 90f, 360f);
                    string where = b.min.y > 3.5f ? "upper floor" : wall < 0.9f ? "wall" : "center";
                    Main.Log($"kit inv {g.name} | {BaseName(t.name)} | {where} | {yaw:0} | {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}");
                }
            }
            // 載せた小物も数に入れる
            foreach (var t in Placed(g)) { var tg = Settle.TagOf(t); if (tg == "w" || tg == "c" || t.name.StartsWith("d:")) continue; var b = LocalBounds(t, room); if (b.min.y > 0.6f && b.min.y < 3.5f && tg != "x" && !IsBig(b)) smalls.Add(b); }
            // 床の占有：0.25 m の格子で数える（重なりは 1 回）
            const float C = 0.25f; var occB = new HashSet<(int, int)>(); var occA = new HashSet<(int, int)>();
            void Mark(Bounds b, HashSet<(int, int)> set) { for (int i = Mathf.FloorToInt(b.min.x / C); i <= Mathf.FloorToInt(b.max.x / C); i++) for (int j = Mathf.FloorToInt(b.min.z / C); j <= Mathf.FloorToInt(b.max.z / C); j++) set.Add((i, j)); }
            foreach (var b in bigs) { Mark(b, occB); Mark(b, occA); }
            foreach (var b in smalls) if (b.min.y <= 0.6f) Mark(b, occA);
            float area = occA.Count > 0 ? occB.Count / (float)occA.Count : 0f;
            int att = 0; foreach (var sb in smalls) foreach (var bb in bigs) { var e = bb; e.Expand(new Vector3(1.0f, 0.4f, 1.0f)); if (e.Intersects(sb)) { att++; break; } }
            float attached = smalls.Count > 0 ? att / (float)smalls.Count : 1f;
            if (area < 0.8f && Audit.Seeds > 0)
            {
                // 80% に届かない部屋：床を占める大物でない物（大きい順）
                var lst = new List<(string, float)>();
                foreach (var t in Placed(g)) { var tg = Settle.TagOf(t); if (tg == "w" || tg == "c" || t.name.StartsWith("d:")) continue; var b = LocalBounds(t, room); if (b.min.y > 0.6f || IsBig(b) || b.size.sqrMagnitude < 1e-4f) continue; lst.Add((BaseName(t.name) + $" {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}", b.size.x * b.size.z)); }
                Main.Log($"kit census small floor {g.name}: " + string.Join(", ", lst.OrderByDescending(x => x.Item2).Take(14).Select(x => x.Item1)));
            }
            CensusAll[g.name] = (bigs.Count, smalls.Count, area, attached);
            Main.Log($"kit census {g.name}: big {bigs.Count}, small {smalls.Count} ({(bigs.Count > 0 ? smalls.Count / (float)bigs.Count : 99f):0.0} per big), big area {area * 100f:0}%, small next to big {attached * 100f:0}%");
        }

        // 密度（本編に合わせた什器・小物・壁の物・天井設備）を、原型を作るときに一度だけ足す。
        //   KitFill は描く物の外形を使うので、原型の写しを有効にして足し、足した物（fill）を原型に移す。種は部屋の名前だけ＝毎回同じ
        static void BakeFill(GameObject g)
        {
            if (FillOff) return;
            var holder = new GameObject("FPMall fill bake"); holder.transform.position = new Vector3(0f, -3000f, 0f);
            try
            {
                var c = Object.Instantiate(g, holder.transform); c.name = g.name; c.transform.localPosition = Vector3.zero; c.transform.localRotation = Quaternion.identity; c.SetActive(true);
                Physics.SyncTransforms();
                Fill(c.transform);
                var f = c.transform.Find("fill");
                if (f != null) { f.SetParent(g.transform, false); FillBaked++; }
            }
            catch (Exception e) { Main.Log($"kit fill bake {g.name}: {e.Message}"); }
            finally { Object.DestroyImmediate(holder); }
        }
        // 落ちかけの天井板：宙に浮かせず、格子の一辺（蝶番）からぶら下げる（REBUILD_REQUEST 3）
        static void HingeTiles(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            foreach (var t in g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "hanging tile").ToList())
            {
                var par = t.parent; if (par == null) continue;
                var lp = t.localPosition; float top = info.H - 0.03f;
                if (par != g.transform) top = par.InverseTransformPoint(g.transform.TransformPoint(new Vector3(0f, info.H - 0.03f, 0f))).y;
                if (top - lp.y > 2f) continue;   // 天井から遠い（別の作り）
                var pivot = new GameObject("hanging tile hinge"); pivot.transform.SetParent(par, false);
                pivot.transform.localPosition = new Vector3(lp.x, top, lp.z - 0.6f); pivot.transform.localRotation = Quaternion.Euler(62f, 0f, 0f);
                t.SetParent(pivot.transform, false); t.localPosition = new Vector3(0f, 0f, 0.6f); t.localRotation = Quaternion.identity;
                Settle.Tag(pivot, "c"); TilesHinged++;
            }
        }

        // 散らかりは壁ぎわ・角・大物の周りに寄せる（REBUILD_REQUEST 2-2）：床の真ん中に単独で落ちている小物は除く。
        //   天井の穴の下の落ちた板（set:ceiling_collapse）は、出どころがあるので残す
        public static int LitterCut;
        static void TidyLitter(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            var room = g.transform; var items = Placed(g);
            var bigs = new List<Bounds>();
            foreach (var t in items) { var tg = Settle.TagOf(t); if (tg != "f" && tg != "t" && tg != "x") continue; var b = LocalBounds(t, room); if (Mathf.Max(b.size.x, b.size.z) >= 0.6f && b.size.y >= 0.4f) bigs.Add(b); }
            foreach (var t in items)
            {
                if (Settle.TagOf(t) != "d") continue;
                bool src = false; for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name.StartsWith("set:ceiling") || p.name.StartsWith("set:stripped") || p.name.StartsWith("set:camp")) src = true;
                if (src) continue;
                var b = LocalBounds(t, room); if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) >= 0.9f) continue;
                float wall = Mathf.Min(info.SX / 2f - Mathf.Abs(b.center.x), info.SZ / 2f - Mathf.Abs(b.center.z));
                if (wall < 1.3f) continue;
                bool near = false; foreach (var bb in bigs) { var e = bb; e.Expand(new Vector3(2f, 10f, 2f)); if (e.Contains(b.center)) { near = true; break; } }
                if (near) continue;
                Object.DestroyImmediate(t.gameObject); LitterCut++;
            }
        }

        static Bounds? RBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return null;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
        // 置いた物の根（名前に置き方の印 " ~" がある一番外側の物）
        static List<Transform> Placed(GameObject g)
        {
            var list = new List<Transform>();
            void Walk(Transform t) { for (int i = 0; i < t.childCount; i++) { var c = t.GetChild(i); if (Settle.TagOf(c) != null) list.Add(c); else Walk(c); } }
            Walk(g.transform); return list;
        }
        static string BaseName(string n)
        {
            int k = n.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) n = n.Substring(0, k);
            n = n.Replace("(Clone)", "").Trim();
            n = System.Text.RegularExpressions.Regex.Replace(n, @"\s*\(\d+\)$", "");
            return n;
        }

        static void SnapYaw(GameObject g)
        {
            var room = g.transform;
            foreach (var t in Placed(g))
            {
                var tag = Settle.TagOf(t); if (tag != "f" && tag != "t") continue;
                var b = RBounds(t); if (b == null) continue;
                var sz = b.Value.size; if (Mathf.Max(sz.x, sz.z) < BigSide) continue;
                // 立っている物だけ（立てかけた板など、傾けて置いた物はそのまま）
                if (Vector3.Angle(t.up, room.up) > 5f) continue;
                var f = room.InverseTransformDirection(t.forward); f.y = 0f; if (f.sqrMagnitude < 1e-4f) continue;
                float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, snap = Mathf.Round(yaw / 90f) * 90f, d = Mathf.DeltaAngle(yaw, snap);
                if (Mathf.Abs(d) < 0.5f) continue;
                var c = b.Value.center;
                t.RotateAround(new Vector3(c.x, t.position.y, c.z), room.up, d);
                YawSnapped++;
            }
        }

        static void CapRepeats(GameObject g)
        {
            var seen = new Dictionary<string, int>();
            foreach (var t in Placed(g))
            {
                var tag = Settle.TagOf(t); if (tag != "f" && tag != "t" && tag != "d") continue;
                var b = RBounds(t); if (b == null) continue;
                var sz = b.Value.size; if (Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z)) >= BigSide) continue;
                var n = BaseName(t.name);
                seen.TryGetValue(n, out var k); seen[n] = k + 1;
                if (k + 1 > 3) { Object.DestroyImmediate(t.gameObject); RepeatsCut++; }
            }
        }
    }
}

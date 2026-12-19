using System;
using UnityEngine;

namespace FPMall
{
    // 部屋の雰囲気に合う「探せる物」（2026-12-11 ユーザー指示：木の長持ちはどの部屋でも浮く）。壁に背を付け、正面を部屋へ向ける
    public static partial class Kit
    {
        static readonly string[] SeekNames = { "stock_drawers", "av_cabinet", "gear_case", "tool_chest", "crate stack" };
        public static bool IsSeek(string n) { foreach (var s in SeekNames) if (n.IndexOf(s, StringComparison.Ordinal) >= 0) return true; return false; }
        static string SeekFor(string room, int k)
        {
            if (room.StartsWith("Shop_Apparel")) return "stock_drawers";
            if (room.StartsWith("Shop_Outdoor")) return k % 2 == 0 ? "gear_case" : "stock_drawers";
            if (room.StartsWith("Shop_Electronics")) return "av_cabinet";
            if (room.StartsWith("Shop_Bank") || room.StartsWith("Back_Security")) return "files";
            if (room.StartsWith("Back_Locker")) return "cupboard1";
            if (room.StartsWith("Works_") || room.StartsWith("Back_Machine")) return k % 2 == 0 ? "tool_chest" : "crates";
            if (room.StartsWith("Back_Dock")) return k % 2 == 0 ? "tool_chest" : "crates";
            if (room.StartsWith("Back_") || room.StartsWith("Start_Service")) return "crates";
            if (room.StartsWith("Shop_")) return "stock_drawers";
            return "bin";
        }
        static float SeekDepth(string w) => w switch { "stock_drawers" => 0.95f, "av_cabinet" => 0.53f, "gear_case" => 0.57f, "tool_chest" => 0.76f, "crates" => 0.40f, "files" => 0.84f, "bin" => 0.66f, _ => 0.46f };
        // 什器の平らな面に背を付けられる所を探す。前は 0.8 m 空ける。無ければ置かない（床の真ん中に立たせない）
        static bool Backed(Occ occ, Vector3 c, float dp, out Vector3 at, out Vector3 nrm)
        {
            foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                var s = new Vector3(d.z, 0f, d.x); byte A(float u, float v) => occ.At(c.x + d.x * u + s.x * v, c.z + d.z * u + s.z * v);
                float t = -1f; for (float u = 0f; u <= 1.2f && t < 0f; u += 0.05f) { int n = 0; for (int k = -3; k <= 3; k++) if (A(u, k * 0.18f) == 1) n++; if (n >= 6) t = u; else if (n > 0) break; }
                if (t < 0f) continue; bool ok = true;
                for (float u = t - 0.1f; u > t - dp - 0.8f && ok; u -= 0.08f) for (float v = -0.65f; v <= 0.66f; v += 0.13f) { byte b = A(u, v); if (b == 1 || (b != 0 && u > t - dp - 0.05f)) { ok = false; break; } }
                if (!ok) continue; nrm = -d; at = c + d * (t - 0.03f - dp / 2f); return true;
            }
            at = nrm = Vector3.zero; return false;
        }
        // c：部屋の中の位置、alongZ：東西の壁ぎわ、occ：什器の脇に置くとき（null は壁ぎわ）
        static GameObject SeekProp(GameObject g, Transform room, Info inf, Vector3 c, bool alongZ, Occ occ)
        {
            bool wall = occ == null;
            foreach (var t in room.GetComponentsInChildren<Transform>(true)) if ((t.name.StartsWith("model ") || t.name.StartsWith("prop loot")) && (IsSeek(t.name) || t.name.Contains("file cabinets") || t.name.Contains("model bins") || t.name.StartsWith("prop loot"))) { var q = room.InverseTransformPoint(t.position); if (new Vector2(q.x - c.x, q.z - c.z).magnitude < 3.2f) return null; }   // 近くに 2 つ置かない
            int k = 0; foreach (var t in room.GetComponentsInChildren<Transform>(true)) if (t.name == "FPMall loot") k++;
            string w = SeekFor(room.name, k);
            var nrm = alongZ ? new Vector3(-Mathf.Sign(c.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(c.z)); if (!wall && !Backed(occ, c, SeekDepth(w), out c, out nrm)) return null;
            float yaw = Mathf.Atan2(nrm.x, nrm.z) * Mathf.Rad2Deg;
            var lc = g.transform.InverseTransformPoint(room.TransformPoint(c)); GameObject o;
            if (w == "crates")
            {
                o = Child(g, "model crate stack"); o.transform.localPosition = lc; o.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                int[] hs = { 4, 3, 2 }; for (int i = 0; i < 3; i++) for (int l = 0; l < hs[(i + k) % 3]; l++) Ex(Cc(o, "ms_plastic_crate|ph_plastic_crate_03", -0.42f + i * 0.42f, 0f, 90f + ((i * 5 + l * 3) % 5 - 2) * 1.5f, l * 0.245f));
                if (o.transform.childCount == 0) { UnityEngine.Object.DestroyImmediate(o); return null; }
            }
            else if (w == "files") { o = Child(g, "model file cabinets"); o.transform.localPosition = lc; for (int i = 0; i < 2; i++) { var q = Quaternion.Euler(0f, yaw, 0f) * new Vector3(-0.29f + i * 0.58f, 0f, 0f); Ex(P(o, "FileCabinetC", q.x, q.z, yaw)); } }
            else if (w == "bin") { o = Child(g, "model bins"); o.transform.localPosition = lc; for (int i = 0; i < 2; i++) { var q = Quaternion.Euler(0f, yaw, 0f) * new Vector3(-0.36f + i * 0.72f, 0f, 0f); Ex(P(o, "Trashcan_A", q.x, q.z, yaw)); } }
            else if (w == "cupboard1") o = Ex(P(g, "Locker_02_B", lc.x, lc.z, yaw + 270f));   // cupboard1 はゲーム内で白い箱に見えた（r41）：ロッカーで代用
            else o = Mdl(g, w, lc, yaw);
            if (o == null) return null;
            if (wall)
            {   // 背を壁から 5 cm に
                var b = LocalBounds(o, room); float half = alongZ ? inf.SX / 2f : inf.SZ / 2f, back = alongZ ? (c.x > 0 ? b.max.x : -b.min.x) : (c.z > 0 ? b.max.z : -b.min.z);
                o.transform.position += room.TransformVector(-nrm * (half - 0.17f - back));
            }
            return Ex(o);
        }
    }
}

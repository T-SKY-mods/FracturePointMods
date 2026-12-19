using Il2Cpp;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 棚の中身（2026-12-11）。店の種類に合う品物と、バックヤードの空の棚に載せる荷物。所々は空けておく（戦利品の場所）
    public static partial class Kit
    {
        static string RackGoods = "";   // いま並べている店の種類
        // 棚の 1 区画（幅 0.6 m）に品物を 1 つ。st は「棚の長い辺が z」の入れ物。front：正面が +x 側か
        static void ShelfGood(GameObject st, string t, System.Random r, float y, float along, bool front)
        {
            double q = r.NextDouble(); string m = null, cc = null; bool top = y > 1.3f;
            switch (t)
            {
                case "Apparel": m = q < 0.45 ? "goods_fold_a" : q < 0.88 ? "goods_fold_b" : null; break;
                case "Outdoor": m = q < 0.3 ? "goods_fold_b" : q < 0.45 ? "goods_fold_a" : null; if (m == null && q < 0.62) cc = "ms_plastic_crate|ph_plastic_crate_03"; break;
                case "Electronics": m = q < 0.32 ? "goods_micro" : q < 0.62 ? "goods_speaker" : null; if (top && q > 0.75) cc = "ph_television_02"; break;
                case "Pharmacy": case "Grocery": case "FoodCourt": if (q < 0.4) cc = "ms_plastic_crate|ph_plastic_crate_03"; break;
                case "Back": if (q < 0.22) cc = "ms_plastic_crate|ph_plastic_crate_03"; else if (q < 0.45) cc = "ph_cardboard_box_01"; break;
            }
            float jx = U(r, -0.02f, 0.02f), jz = U(r, -0.03f, 0.03f), yaw = front ? 90f : 270f;
            if (m != null) { if (Ex(Mdl(st, m, new Vector3(jx + (front ? 0.06f : -0.06f), y, along + jz), yaw + U(r, -5f, 5f))) != null) return; }
            else if (cc != null) { var c = Ex(Cc(st, cc, jx, along + jz, yaw + U(r, -6f, 6f), y)); if (c != null) { c.transform.localPosition += new Vector3(0f, y - LocalBounds(c, st.transform).min.y, 0f); return; } }   // 底を棚板に合わせる（2 cm 浮いていた：エディタの検査）
            float by = U(r, -8f, 8f); var bx = Ex(Lib.PropOnFloor(_holder, st, "Cardboard_Box", new Vector3(jz, y, along + jx * 2f), 90f + by));
            if (bx != null && Patterns && t != "Back") CartonPrint(st, bx, t, r, by);
        }

        // play3 1：棚の空いた区画に、拾える物の湧き位置（本編のように棚に直に置かれる）。中身の表は部屋の内訳（LootLayout.Mix）
        public static int ShelfLootPoints;
        internal static void ShelfLoot(GameObject st, System.Random r, float y, float along, double chance)
        {
            if (_lootTemplate == null || r.NextDouble() >= chance) return;
            var x = Object.Instantiate(_lootTemplate, st.transform); x.name = LootLayout.LootName + " shelf";
            x.transform.localPosition = new Vector3(0f, y + 0.03f, along + U(r, -0.08f, 0.08f)); x.transform.localRotation = Quaternion.Euler(0f, U(r, 0f, 360f), 0f);
            var room = RoomOf(st); var lp = x.GetComponent<LootSpawnPoint>();
            if (lp != null) lp.loot = LootLayout.Mix(room, x.transform.position + new Vector3(along, y, 0f)) ?? LootBoost.Vanilla("DefaultLootList") ?? lp.loot;
            ShelfLootPoints++;
        }

        // 商品の箱の印刷（自作の絵）：無地の茶色い箱は仮の物に見えた（r35 3/3）。棚の手前と奥の両面に貼る
        static void CartonPrint(GameObject st, GameObject bx, string t, System.Random r, float yaw)
        {
            string set = t == "Electronics" ? "el" : t == "Outdoor" ? "out" : t == "Apparel" ? "app" : "food"; int k = r.Next(3);
            var b = LocalBounds(bx.transform, bx.transform); var s = bx.transform.localScale;
            float hx = b.size.x * s.x / 2f, hz = b.size.z * s.z / 2f, hy = b.size.y * s.y;
            var c = Child(st, "d:print"); c.transform.localPosition = bx.transform.localPosition; c.transform.localRotation = bx.transform.localRotation;
            var ctr = Vector3.Scale(b.center, s); float w = Mathf.Min(hx * 1.7f, hy * 0.8f * 1.5f);
            foreach (var d in new[] { -1f, 1f }) B(c, "d:print", new Vector3(ctr.x, ctr.y, ctr.z + d * (hz + 0.002f)), new Vector3(w, w / 1.5f, 0.002f), Lib.M($"gen_carton_{set}{k}", new Color(0.8f, 0.8f, 0.8f)), col: false, fit: true, yaw: d > 0 ? 180f : 0f);
        }

        // 空の棚に荷物を載せる：本編の Rack、さびた棚、パレット用の大きな棚
        static void StockShelves(GameObject g)
        {
            var room = g.transform; string goods = g.name.StartsWith("Shop_") ? g.name.Split('_')[1] : "Back";
            foreach (var t in g.GetComponentsInChildren<Transform>(true).Where(x => x != null && (x.name.StartsWith("prop Rack") || x.name.StartsWith("cc0 ms_rusty_metal_shelf") || x.name.StartsWith("cc0 ms_pallet_racking"))).ToList())
            {
                if (t == null || t.name.StartsWith("prop Rack_A")) continue;
                bool inGondola = false; for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name == "gondola") inGondola = true; if (inGondola) continue;
                var b = LocalBounds(t, room); if (b.size.y < 1.2f) continue;
                var r = new System.Random(StableHash(g.name) ^ (int)(b.center.x * 31f) ^ (int)(b.center.z * 17f));
                bool alongX = b.size.x > b.size.z;
                var st = Child(g, "rack stock"); st.transform.localPosition = new Vector3(b.center.x, b.min.y, b.center.z); st.transform.localRotation = Quaternion.Euler(0f, alongX ? 90f : 0f, 0f);
                bool front = r.NextDouble() < 0.5;
                if (t.name.StartsWith("cc0 ms_pallet_racking"))
                {
                    foreach (var lv in new[] { 0.375f, 1.325f })
                    {
                        float pz = lv < 1f ? -0.16f : 0.16f; Ex(P(st, "Pallet", 0f, pz, 0f, lv));
                        // 段ボールはパレットいっぱいの大きさに（山積みのパレットと同じ測り方）。梁の間に小物を直に置かない（落ちる）
                        float sc = 0.8f; var pr = P(st, "Cardboard_Box", 0f, 0f, 0f, lv, 1f); if (pr != null) { var bb = LocalBounds(pr, st.transform); Object.DestroyImmediate(pr); if (bb.size.x > 0.05f && bb.size.z > 0.05f) sc = Mathf.Min(1.3f, 0.49f / bb.size.x, 0.53f / bb.size.z, 0.6f / Mathf.Max(0.1f, bb.size.y)); }
                        for (int k = 0; k < 4; k++) if (r.NextDouble() < 0.85) Ex(Lib.PropOnFloor(_holder, st, "Cardboard_Box", new Vector3(k % 2 == 0 ? -0.25f : 0.25f, lv + 0.142f, (k < 2 ? -0.27f : 0.27f) + pz), U(r, -2f, 2f), sc));
                    }
                }
                else if (t.name.StartsWith("cc0 ms_rusty")) { foreach (var lv0 in new[] { 0.21f, 0.61f, 1.01f, 1.42f }) B(st, "shelf board", new Vector3(0f, lv0 + 0.0125f, 0f), new Vector3(0.68f, 0.025f, 1.94f), Ply, "plywood", false);   // 骨組みだけの棚：合板の棚板を渡す（荷物が宙に浮いていた：エディタの検査 2026-12-11）
                    var rl = new System.Random(StableHash(g.name) ^ (int)(b.center.x * 53f) ^ (int)(b.center.z * 29f));
                    foreach (var lv in new[] { 0.235f, 0.635f, 1.035f, 1.445f }) foreach (var sz in new[] { -0.64f, 0f, 0.64f }) if (r.NextDouble() < 0.58) ShelfGood(st, goods, r, lv, sz, front); else ShelfLoot(st, rl, lv, sz, 0.5); }
                else { var rl = new System.Random(StableHash(g.name) ^ (int)(b.center.x * 53f) ^ (int)(b.center.z * 29f)); foreach (var lv in RackLevels) foreach (var sz in new[] { -0.31f, 0.29f }) if (r.NextDouble() < 0.58) ShelfGood(st, goods, r, lv + 0.012f, sz, front); else ShelfLoot(st, rl, lv + 0.012f, sz, 0.5); }
                if (st.transform.childCount == 0) { Object.DestroyImmediate(st); continue; }
                Settle.Tag(st, "x"); st.transform.SetParent(t, true);   // 棚を動かす手直し（room_fixes）に付いていく
            }
        }
    }
}

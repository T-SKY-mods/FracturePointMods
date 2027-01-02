using System;
using System.Collections.Generic;
using System.IO;
using FPModOption;
using UnityEngine;

namespace FPCustom
{
    // メイン武器のストック（KK Models の LOW POLY MODULAR WEAPON BUNDLE - PACK ALPHA。ユーザーが購入したもの）。
    //   ストック一式（ストック＋チューブ・ナット・ヒンジなど）を 1 つの模型にしてある（tools/build_kk_stocks.sh。原点＝取り付け面の中心、前が +Z）。
    //   付けるときは、元のストックの描画物を消して、機関部の後ろの端（At）に置く。外したら元のストックを戻す。
    //   バニラでストックの無い武器（AKMS・Hunter-12・"Beater" MPS-5）と、ストックが本体とひとつのメッシュの武器（今は未対応）には付けない
    public static class RifleStocks
    {
        public sealed class Fit
        {
            public Vector3 At;            // 取り付け面の中心（武器の根元の座標）
            public string[] Hide;         // 元のストックの描画物（武器の根元からの道）
            public string[] Show = System.Array.Empty<string>();   // 替えのストックのときだけ見せる受けの部品（SKAR-H の黒いブロック）
            public float Axis = float.NaN; // 受けの中心の高さ。入れると、ストックごとの筒の中心をここに合わせる（At.y は使わない）
            public float Thick = 1f;      // 太さ・高さの倍率（長さはそのまま）。機関部の後ろの大きさに合わせて、チューブが細すぎ・太すぎに見えないように
            public StockCut.Spec Cut;     // ストックが本体とひとつのメッシュの武器：除く三角形
            public int[] Bones;           // ストックが動くメッシュの骨ごとの部品の武器（PK-Prime）：消す骨（MuzzleCut.HideBones）
        }

        public const string Name = "rstock";

        // custstockscan（research/stock）で測った値。At.z ＝ 機関部の後ろの端、At.y ＝ ストックの付け根の中心の高さ。
        // Thick：KK のチューブ（直径 約 3cm。実物の大きさ）は、機関部の後ろが高い AK などでは細く見えるので太く
        public static readonly Dictionary<int, Fit> Fits = new()
        {
            [0] = new Fit { At = new(0f, -0.012f, -0.205f), Thick = 1.15f, Hide = new[] { "AKS-74N/ak74m/GameObject/stock_low", "AKS-74N/ak74m/GameObject/stockHinge_low" } },          // AK-74
            [2] = new Fit { At = new(0f, -0.0165f, -0.190f), Thick = 1.1f, Hide = new[] { "AKS-74N/ak12/AK12_Stock_EVO", "AKS-74N/ak12/AK12_Stock_EVO_Base", "AKS-74N/ak12/BufferTube" } },   // AK-12
            [11] = new Fit { At = new(0f, -0.006f, -0.199f), Thick = 1.15f, Hide = new[] { "1/stock_aks74u_izhmash_aks74u_std_LOD0_0" } },   // AKSU
            [12] = new Fit { At = new(0f, -0.010f, -0.205f), Thick = 1.15f, Hide = new[] { "AKM_low7/buttstock_low/buttstock_c_low", "AKM_low7/buttstock_low/buttstock_d_low", "AKM_low7/buttstock_low/buttstock_e_low", "AKM_low7/buttstock_low/buttstock_f_low", "AKM_low7/buttstock_low/buttstock_g_low", "AKM_low7/buttstock_low/buttstock_h_low" } },   // AKM
            [14] = new Fit { At = new(0f, -0.019f, -0.178f), Thick = 1.1f, Hide = new[] { "uploads_files_5248530_ASVAL/2.002_low", "uploads_files_5248530_ASVAL/2_048_low", "uploads_files_5248530_ASVAL/2_049_low", "uploads_files_5248530_ASVAL/2_060_low", "uploads_files_5248530_ASVAL/21_low", "uploads_files_5248530_ASVAL/2_062_low", "uploads_files_5248530_ASVAL/2_063_low", "uploads_files_5248530_ASVAL/2_050_low", "uploads_files_5248530_ASVAL/2_051_low" } },   // VAL
            [15] = new Fit { At = new(0f, 0.0124f, -0.144f), Hide = new[] { "uploads_files_4287500_ar15_default/ar15_default_stock_open" } },   // Tactic R-15
            [16] = new Fit { At = new(0f, 0.000f, -0.232f), Thick = 1.1f, Hide = new[] { "sk_ace32/Geo/Stock" } },   // ACE-31（ストックの付け根 StockTrunnion は残す）
            [17] = new Fit { At = new(0f, 0.000f, -0.184f), Thick = 1.1f, Hide = new[] { "SIG 751 1/stock" } },   // Swiss 751
            [18] = new Fit { At = new(0f, -0.020f, -0.240f), Thick = 1.15f, Hide = new[] { "saiga12_custom_parts/saiga12_stock" } },   // Hunter-32
            // ストックが本体とひとつのメッシュ（StockCut。箱は tools の切り口の確認で決めた値。グリップは箱の下）
            [3] = new Fit { At = new(0f, 0.004f, -0.200f), Thick = 1.05f, Hide = Array.Empty<string>(),
                Cut = new StockCut.Spec { Renderer = "AKS-74N/cmr/QBZ", Src = "qbz_src", Min = new(-0.05f, -0.10f, -0.40f), Max = new(0.05f, 0.045f, -0.192f), Clip = true } },   // QBZ 191
            [10] = new Fit { At = new(0f, 0.003f, -0.128f), Hide = Array.Empty<string>(),
                Cut = new StockCut.Spec { Renderer = "M16/M16", Src = "m16_src", Min = new(-0.05f, -0.095f, -0.40f), Max = new(0.05f, 0.05f, -0.127f), RecolorMax = new(0.05f, 0.05f, -0.1155f) } },          // M16（残る付け根 z -0.129〜-0.115 は茶色の樹脂 → 金属の色に）
            [20] = new Fit { At = new(0f, 0.002f, -0.122f), Thick = 1.1f, Hide = Array.Empty<string>(),
                Cut = new StockCut.Spec { Renderer = "type89_classic/type89_classic", Src = "type89", Min = new(-0.05f, -0.10f, -0.40f), Max = new(0.05f, 0.05f, -0.1222f), Skinned = true } },   // Type 89
            // MPS-5・Viper M5A3：動くメッシュひとつ（伸縮ストックの棒・支柱・床尾板は z -0.29〜-0.12、機関部の後ろの蓋は z -0.113〜。custsmgscan で測定）
            [27] = new Fit { At = new(0f, -0.047f, -0.113f), Hide = Array.Empty<string>(),
                Cut = new StockCut.Spec { Renderer = "mp5/Magazine_release_button_1", Src = "mps5", Min = new(-0.05f, -0.16f, -0.40f), Max = new(0.05f, 0.0f, -0.1135f), LongMax = new(0.05f, 0.0f, 0.0f), CapX = new(-0.0145f, 0.0145f), CapY = new(-0.070f, 0f), Skinned = true } },   // MPS-5
            [90002] = new Fit { At = new(0f, -0.012f, -0.2030f), Thick = 1.1f, Hide = new[] { "Vityag_stock" } }, [90003] = new Fit { At = new(0f, 0.004f, -0.1940f), Thick = 1.1f, Hide = new[] { "AR75_stock" } }, [90004] = new Fit { At = new(0f, 0.004f, -0.1660f), Thick = 1.1f, Hide = new[] { "SG552_stock" } }, [90007] = new Fit { At = new(0f, 0.0142f, -0.2280f), Thick = 1.1f, Hide = new[] { "G63_stock" } }, [90008] = new Fit { At = new(0f, 0.0309f, -0.1562f), Thick = 1.1f, Hide = new[] { "SKAR-H_stock" }, Show = new[] { "SKAR-H_adapt" } }, [90009] = new Fit { At = new(0f, 0.0140f, -0.1100f), Thick = 1.1f, Hide = new[] { "STN_stock" } }, [90010] = new Fit { At = new(0f, -0.0310f, -0.1490f), Axis = -0.0266f, Thick = 1.1f, Hide = new[] { "G4_stock" }, Show = new[] { "G4_adapt" } }, [90011] = new Fit { At = new(0f, -0.0257f, -0.2042f), Axis = -0.0213f, Thick = 1.1f, Hide = new[] { "SR-3V_stock" }, Show = new[] { "SR-3V_adapt" } },
            [90001] = new Fit { At = new(-0.0055f, -0.038f, -0.0800f), Thick = 1.1f, Hide = new[] { "mp5/Armature/Root/UNP45_stock" },
                Cut = new StockCut.Spec { Renderer = "mp5/Armature/Root/UNP45_body", Min = new(-0.05f, -0.12f, -0.12f), Max = new(0.05f, 0.05f, -0.0770f), CapOnly = true } },   // UNP45
            [28] = new Fit { At = new(0f, -0.047f, -0.113f), Hide = Array.Empty<string>(),
                Cut = new StockCut.Spec { Renderer = "mp5 custom/Magazine_release_button_1", Src = "viper", Min = new(-0.05f, -0.16f, -0.40f), Max = new(0.05f, 0.0f, -0.1135f), LongMax = new(0.05f, 0.0f, 0.0f), CapX = new(-0.0145f, 0.0145f), CapY = new(-0.070f, 0f), Skinned = true } },   // Viper M5A3
            // MP-9C（Mount.YForward の座標。折りたたみストック weapon/Stock は動くメッシュの別の描画物。機関部の後ろの端 根元の y 0.078）
            //   y -0.050 では上面が照準線（y -0.025）と同じ高さで構えた目の前に出た（2026-12-18 レビュー・ゲームの構えの絵）。18mm 下げる（純正の上面は -0.060）
            [32] = new Fit { At = new(0.0602f, -0.0680f, 0.1000f), Hide = new[] { "weapon/Stock", "weapon/Rope" },   // 2026-12-19 ユーザー指示：機関部を z 0.100（溜め込みのハンドルのすぐ後ろ）で切り、純正ストックの付け根の金具を消して、ストックをその切り口に
                Cut = new StockCut.Spec { Renderer = "weapon/Body.001", Src = "mp9", Min = new(-0.3f, -0.4f, -0.5f), Max = new(0.4f, 0.3f, 0.1000f), Skinned = true, Canon = true } },   // 2026-12-19 2回目：付け根の板と機関部の後ろの面に約 11mm の隙間 → 前へ 11mm。板と重なる吊り輪（Rope）は消す
            // PK-Prime：動くメッシュ。ストックの骨（1 stock.base・2 stock・3 cheek.rise）を消す（仮の位置。cust23 の骨ごとの範囲で合わせる）
            //   2026-12-22 ユーザー指示：機関部の後ろに残っていた中空の枠（骨 0、z -0.064〜-0.008）も切り、機関部の後ろの面（z -0.0077）に直接付ける
            [30] = new Fit { At = new(0f, 0.025f, -0.0077f), Thick = 1.15f, Hide = Array.Empty<string>(), Bones = new[] { 1, 2, 3 },
                Cut = new StockCut.Spec { Renderer = "pkpanim-edited/zenitco_pkp", Src = "pkp_nomuz", Min = new(-0.05f, -0.004f, -0.40f), Max = new(0.05f, 0.0537f, -0.0077f), Skinned = true, Bone = 0 } },
            // M16 Tactical：固定ストックは WPN_M16_Exchangeables（グリップ・ハンドガードとひとつのメッシュ）の別の島。ストックの島を除いた形 m16t_nostock.fpm（tools/build_custom_assets.ps1）に替える（箱は何にも当たらない）。
            //   機関部の後ろの端 z -0.122、ストックの前の面の中心 y 約 0.001〜0.004（2026-12-19 fitexport3 で測定）
            [36] = new Fit { At = new(0.0006f, 0.004f, -0.122f), Hide = Array.Empty<string>(),
                Cut = new StockCut.Spec { Renderer = "WPN_M16/WPN_M16_Exchangeables", Src = "m16t_nostock", SrcAlways = true, Min = new(9f, 9f, 9f), Max = new(9f, 9f, 9f) } },
            [21] = new Fit { At = new(0f, 0.0082f, -0.118f), Hide = new[] { "ar15 long/Reciever/Stock_BufferTube", "ar15 long/Reciever/Stock_BufferTube/ButtStock" } },   // ER-15S
        };

        // 金具の模型から除く島（模型の座標の箱にすっぽり入る、つながった部品）。
        //   MP-9C：機関部の後ろが AR の形ではないので、AR 用のエンドプレート（下へ張り出す板）と MCX の下の留め金が機関部の下に浮いて見える（2026-12-19 ユーザー指摘）
        static readonly Dictionary<(int, string), Bounds[]> HwDrop = new()
        {
            [(32, "rstock_prs")] = new[] { Box(-0.0212f, 0.0212f, -0.0355f, 0.0205f, -0.0045f, 0.0002f) },
            [(32, "rstock_sba3")] = new[] { Box(-0.0185f, 0.0185f, -0.0280f, 0.0210f, -0.0045f, 0.0002f) },
            // PK-Prime：機関部の後ろの面に直接付けると、AR 用の板と留め金が下へはみ出して、グリップを握る右手の親指の付け根に重なる（2026-12-22 弾数確認の動きで測定）。SBA3 は板の前の薄い座金も
            [(30, "rstock_prs")] = new[] { Box(-0.0212f, 0.0212f, -0.0355f, 0.0205f, -0.0045f, 0.0002f) },
            [(30, "rstock_sba3")] = new[] { Box(-0.0185f, 0.0185f, -0.0280f, 0.0210f, -0.0045f, 0.0002f), Box(-0.0175f, 0.0175f, -0.0190f, 0.0180f, -0.0035f, 0.0035f) },
        };
        // 島の一部だけ除く（3 頂点とも箱の中の三角形）：MCX のヒンジの、下へ張り出す左の耳
        static readonly Dictionary<(int, string), Bounds[]> HwTriDrop = new()
        {
        };
        static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }
        static readonly Dictionary<string, Mesh> _dropped = new();
        static (int, string) _dropKey;
        public static int LastDroppedForTest;

        static void DropIslands(GameObject hw, Bounds[] boxes)
        {
            var mf = hw.GetComponent<MeshFilter>(); var src = mf?.sharedMesh;
            if (src == null || !src.isReadable) return;
            string key = src.name + "|" + hw.transform.parent.name + "|" + boxes.Length + "|" + boxes[0].min;
            if (_dropped.TryGetValue(key, out var have) && have != null) { mf.sharedMesh = have; return; }
            var v = src.vertices; int n = v.Length;
            // 同じ位置の頂点をまとめて、三角形でつながった島に分ける
            var rep = new int[n]; var seen = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++) { var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 1e5f), Mathf.RoundToInt(v[i].y * 1e5f), Mathf.RoundToInt(v[i].z * 1e5f)); if (!seen.TryGetValue(k, out var r)) seen[k] = r = i; rep[i] = r; }
            var par = new int[n]; for (int i = 0; i < n; i++) par[i] = i;
            int F(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            var subs = new List<int[]>();
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                var t = src.GetTriangles(sm); subs.Add(t);
                for (int i = 0; i < t.Length; i += 3) { int a = F(rep[t[i]]); par[F(rep[t[i + 1]])] = a; par[F(rep[t[i + 2]])] = a; }
            }
            var mn = new Dictionary<int, Vector3>(); var mx = new Dictionary<int, Vector3>();
            for (int i = 0; i < n; i++) { int r = F(rep[i]); mn[r] = mn.TryGetValue(r, out var a) ? Vector3.Min(a, v[i]) : v[i]; mx[r] = mx.TryGetValue(r, out var b) ? Vector3.Max(b, v[i]) : v[i]; }
            var drop = new HashSet<int>();
            foreach (var r in mn.Keys) foreach (var b in boxes) if (b.Contains(mn[r]) && b.Contains(mx[r])) { drop.Add(r); break; }
            var tb = HwTriDrop.TryGetValue(_dropKey, out var tbx) ? tbx : null;
            bool InTb(Vector3 p) { if (tb == null) return false; foreach (var b in tb) if (b.Contains(p)) return true; return false; }
            if (drop.Count == 0 && tb == null) { Main.Log($"[rstock] drop: nothing in {src.name}"); return; }
            var m = UnityEngine.Object.Instantiate(src); m.name = src.name + "_drop";
            int removed = 0;
            for (int sm = 0; sm < subs.Count; sm++)
            {
                var t = subs[sm]; var keep = new List<int>(t.Length);
                for (int i = 0; i < t.Length; i += 3) { if (drop.Contains(F(rep[t[i]])) || (InTb(v[t[i]]) && InTb(v[t[i + 1]]) && InTb(v[t[i + 2]]))) { removed++; continue; } keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                m.SetTriangles(keep.ToArray(), sm);
            }
            _dropped[key] = m; mf.sharedMesh = m; LastDroppedForTest = removed;
            Main.Log($"[rstock] drop: {src.name} {drop.Count} islands, {removed} triangles");
        }

        // 模型の中の、根元の丸い板と筒の中心の高さ（rstock_*_hw の前の端で測定）
        static float TubeY(string att) => att switch { "stock_glcore" or "stock_moe" => 0.0040f, "stock_sba3" => 0.0037f, "stock_prs" => 0.0019f, "stock_mcx" => 0.0065f, _ => 0f };
        public static string ModelFor(string att) => att switch
        {
            "stock_mcx" => "rstock_mcx",
            "stock_prs" => "rstock_prs",
            "stock_sba3" => "rstock_sba3",
            "stock_moe" => "rstock_moe",
            "stock_glcore" => "rstock_glcore",
            _ => null,
        };

        public static bool Supported(int id, Att a) => a != null && !a.Pistol && Fits.ContainsKey(id) && ModelFor(a.Id) is { } m && AssetParts.Has(m);

        // 元のストックを見せる・隠す（プレハブの状態に戻すか、消す）
        public static void ShowVanilla(Transform root, Transform prefab, int id, bool show)
        {
            if (!Fits.TryGetValue(id, out var f)) return;
            foreach (var path in f.Hide)
            {
                var r = root.Find(path)?.GetComponent<Renderer>(); var pr = prefab.Find(path)?.GetComponent<Renderer>();
                if (r == null || pr == null) { Main.Log($"[rstock] [{id}] renderer not found: {path}"); continue; }
                r.enabled = show && pr.enabled;
            }
            foreach (var path in f.Show) if (root.Find(path)?.GetComponent<Renderer>() is { } sr) sr.enabled = !show;
        }

        // 付け根の板の形による前後の補正。PK-Prime の MCX：板の前に 2.5mm 出ている歯を機関部の面に埋める
        static readonly Dictionary<(int, string), float> ModelZ = new() { [(30, "stock_prs")] = 0.0045f, [(30, "stock_sba3")] = 0.0045f };   // PRS・SBA3 は外した板の厚みだけ前へ
        // 付け根の向きの補正（武器の根元の z 軸まわり。度）。MP-9C は機関部の後ろの面が斜め（2026-12-19 ユーザー指摘：付け根が斜め）
        static readonly Dictionary<int, float> StockTurn = new() { [32] = 4.6f };
        public static GameObject Attach(Transform root, Transform prefab, int id, Att a)
        {
            if (!Fits.TryGetValue(id, out var f) || ModelFor(a.Id) is not { } model) return null;
            var go = new GameObject(Mount.Prefix + Name) { layer = root.gameObject.layer };
            go.transform.SetParent(root, false);
            if (!float.IsNaN(f.Axis)) go.transform.localPosition = new Vector3(f.At.x, f.Axis - TubeY(a.Id) * f.Thick, f.At.z + (ModelZ.TryGetValue((id, a.Id), out var mz0) ? mz0 : 0f));
            else go.transform.localPosition = f.At + new Vector3(0f, 0f, ModelZ.TryGetValue((id, a.Id), out var mz) ? mz : 0f);
            go.transform.localScale = new Vector3(f.Thick, f.Thick, 1f);
            // 機関部が傾いている武器（MP-9C）は付け根を同じだけ傾ける（2026-12-19 ユーザー指摘：付け根が斜め）
            if (StockTurn.TryGetValue(id, out var roll)) go.transform.localRotation = Quaternion.AngleAxis(roll, Vector3.forward);
            GameObject body, hw = null;
            try
            {
                body = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, model), go.transform, go.layer);
                if (AssetParts.Has(model + "_hw")) hw = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, model + "_hw"), go.transform, go.layer);
                if (hw != null && HwDrop.TryGetValue((id, model), out var drop)) { _dropKey = (id, model); DropIslands(hw, drop); }
            }
            catch (Exception e) { Main.Log($"[rstock] model {model} failed: {e.Message}"); UnityEngine.Object.Destroy(go); return null; }
            Skin.ProfMs.Clear();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ShowVanilla(root, prefab, id, false);
            if (f.Bones != null) MuzzleCut.HideBones(root.gameObject, prefab.gameObject, id, f.Bones);
            double t1 = sw.Elapsed.TotalMilliseconds;
            StockCut.Apply(root, id);
            double t2 = sw.Elapsed.TotalMilliseconds;
            StockCut.Cap(root, id);   // 切り口を塞ぐ（構えたとき機関部の中が透けないように）
            double t3 = sw.Elapsed.TotalMilliseconds;
            // 色・つやを銃に合わせる（金属の部品は銃の本体の材質そのもの、樹脂は銃の主な色・つやに）
            Finish(go, root, id, hw);
            double t4 = sw.Elapsed.TotalMilliseconds;
            if (t4 > 30) Main.Log($"[rstock] slow id {id} {a.Id}: vanilla {t1:0} cut {t2 - t1:0} cap {t3 - t2:0} finish {t4 - t3:0} | {Skin.ProfDump()}");
            return go;
        }

        // ---------- 銃に合わせた仕上げ ----------
        //   KK の模型の材質は使わず、銃そのものの材質（の無地の所を実物の細かさで繰り返した物）を貼る → 同じ照明・凹凸・汚れ・つやで、他の部品と並べて浮かない
        //   金属（模型のテクスチャが metal_base・金具の模型）：銃の本体の材質
        //   樹脂：銃の元のストック／グリップ／ハンドガードの材質（Skin.FurnitureSource）。無い時（木の銃）は本体の材質を樹脂らしく（つや半分・金属感なし）
        //         模型の中の明暗の差（当て板など）は残す：いちばん面積の大きい灰色の樹脂に対する色の比を掛ける。色の付いた樹脂（FDE）は色合いを残す
        public static string LastFurnitureForTest; public static int LastTiledSubsForTest;

        static float Lin(float c) => Mathf.GammaToLinearSpace(c);
        static float Lum(Color c) => 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
        static float Sat(Color c) { float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b)); return mx > 0.02f ? (mx - mn) / mx : 0f; }

        // hw：金具（チューブ・ナット・ヒンジ）の模型。樹脂の色の材質でも金属として扱う（実物は金属）
        static void Finish(GameObject go, Transform root, int id, GameObject hw)
        {
            try
            {
                Fits.TryGetValue(id, out var ff);
                var src = Skin.BodySource(root, Lab.MeshBounds(go.transform, root));
                // 本体が動くメッシュひとつの武器（MPS-5・Viper）：骨ごとに置いた形は Mod の物として除かれるので、元の描画物の材質から選ぶ
                if (src == null && ff?.Cut != null && root.Find(ff.Cut.Renderer)?.GetComponent<Renderer>() is { } orig)
                {
                    // いちばん三角形の多いサブメッシュの材質（本体）
                    var sm = orig.TryCast<SkinnedMeshRenderer>()?.sharedMesh; var oms = orig.sharedMaterials; long best = -1;
                    for (int i = 0; i < oms.Length; i++)
                    {
                        if (oms[i] == null || oms[i].GetTexture("_BaseMap") == null) continue;
                        long n = sm != null && i < sm.subMeshCount ? (long)sm.GetSubMesh(i).indexCount : 0;
                        if (n > best) { best = n; src = oms[i]; }
                    }
                }
                // 合わせる相手の材質が見つからなくても、色合わせは必ずする（下の Own が銃身の材質か部品の材質を使う）。
                //   前はここで終わっていて、模型の元の白い材質のまま出た（STN の MOE がクリーム色。2027-01-01 ユーザー指摘）
                if (src == null) Main.Log($"[rstock] [{id}] no gun material to match");
                if (src == null && SkipForTest) return;
                // 樹脂の色は全武器で統一：ACE-31 のストックの材質（ユーザーの指定 2026-11-23）。取れない時だけ、その銃の樹脂
                var furn = UnifiedPolymer();
                if (furn == null)
                {
                    furn = Skin.FurnitureSource(root, ff?.Hide);
                    // 元のストックが本体と同じテクスチャ（金属の地）なら樹脂の元にはしない（そのままだと金属のつやで FDE が金色に見える）
                    if (furn != null && furn.GetTexture("_BaseMap") == src.GetTexture("_BaseMap")) furn = null;
                }
                var polyRole = furn != null ? Skin.Role.Body : Skin.Role.Grip;
                var polySrc = furn ?? src;
                LastFurnitureForTest = polySrc?.name + (furn != null ? "" : " (body as polymer)");
                if (src == null) { Skin.Own(go, root, furn); return; }
                if (Skin.Own(go, root, furn, src)) { LastTiledSubsForTest = go.GetComponentsInChildren<MeshRenderer>(true).Length; return; }   // 絵を焼き込んだ模型（tools/make_parts2.py）
                // 全体でいちばん面積の大きい灰色の樹脂（明暗の比の基準）
                Color main = default; int mainN = -1;
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mesh = mr.GetComponent<MeshFilter>()?.sharedMesh; var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length && mesh != null && i < mesh.subMeshCount; i++)
                    {
                        if (mats[i] == null || IsMetal(mats[i]) || InHw(mr, hw)) continue;
                        var c = mats[i].GetColor("_BaseColor");
                        int n = (int)mesh.GetSubMesh(i).indexCount;
                        if (Sat(c) < 0.25f && n > mainN) { mainN = n; main = c; }
                    }
                }
                var furnDom = Skin.DomColor(polySrc);
                int tiled = 0;
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mats = mr.sharedMaterials; bool inHw = InHw(mr, hw);
                    Skin.TileSubs(mr, root, i =>
                    {
                        var m = mats[i]; if (m == null) return (null, Skin.Role.Body, Color.white);
                        tiled++;
                        if (inHw || IsMetal(m)) return (src, Skin.Role.Body, Color.white);
                        return (polySrc, polyRole, PolyMult(m.GetColor("_BaseColor"), main, mainN >= 0, furnDom));
                    });
                }
                LastTiledSubsForTest = tiled;
                Main.Log($"[rstock] [{id}] finish: metal '{src.name}', polymer '{LastFurnitureForTest}', {tiled} subs (main poly {(mainN >= 0 ? main.ToString() : "none")})");
            }
            catch (Exception e) { Main.Log($"[rstock] [{id}] finish failed: {e.Message}"); try { Skin.Own(go, root); } catch (Exception e2) { Main.Log($"[rstock] [{id}] plain finish failed: {e2.Message}"); } }
        }

        // 樹脂の色の倍率（リニア）：灰色は主な樹脂との明るさの比（0.4〜1.3）。色付きは色合い × 銃の樹脂との明るさの間
        static Color PolyMult(Color c, Color main, bool hasMain, Color furnDom)
        {
            if (Sat(c) < 0.25f)
            {
                if (!hasMain) return Color.white;
                float k = Mathf.Clamp(Lum(c) / Mathf.Max(0.0005f, Lum(main)), 0.4f, 1.3f);
                return Mathf.Abs(k - 1f) < 0.02f ? Color.white : new Color(k, k, k);
            }
            // 色付き：銃の樹脂（灰色）を、この色の色合いと（銃の樹脂とこの色の間の）明るさに
            float lf = Mathf.Max(0.0005f, Lum(furnDom)), lc = Lum(c), want = Mathf.Sqrt(lf * lc);
            float f = want / Mathf.Max(0.0005f, lc);
            Color r = new(Lin(c.r) * f / lf, Lin(c.g) * f / lf, Lin(c.b) * f / lf);
            return new Color(Mathf.Clamp(r.r, 0.2f, 4f), Mathf.Clamp(r.g, 0.2f, 4f), Mathf.Clamp(r.b, 0.2f, 4f));
        }

        // 全武器のストックの樹脂の元：ACE-31（16）のプレハブのストックの材質
        public const int PolymerDonor = 16;
        static Material _unified;
        public static bool SkipForTest;
        static Material UnifiedPolymer()
        {
            if (_unified != null) return _unified;
            var ace = Tracker.ItemById(PolymerDonor)?.Weapon?.transform;
            if (ace == null || !Fits.TryGetValue(PolymerDonor, out var f)) { Main.Log("[rstock] ACE-31 polymer not found"); return null; }
            _unified = Skin.FurnitureSource(ace, f.Hide);
            if (_unified != null) Main.Log($"[rstock] unified polymer from ACE-31: '{_unified.name}'");
            return _unified;
        }

        static bool InHw(Component c, GameObject hw) => hw != null && c.transform.IsChildOf(hw.transform);
        static bool IsMetal(Material m) => m.GetTexture("_BaseMap") is Texture t && t.name.Contains("metal_base");

    }
}

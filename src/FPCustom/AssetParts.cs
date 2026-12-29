using System;
using System.Collections.Generic;
using System.IO;
using FPModOption;
using UnityEngine;

namespace FPCustom
{
    // 無料モデルで足したアタッチメント（ゲームに無いもの）。モデルは Guards.ModelDir（CC BY 4.0。assets\custom_src と CREDITS 参照）
    //   サプレッサー：KK Models の MuzzleDevice_25（1 種類）。ハンドガンのコンペンセイター：1911 用
    public static class AssetParts
    {
        public sealed class Model { public string Name; public bool Flip, Part; public float Scale = 1f; public bool Own; }   // Flip：模型の前が -Z のもの（Y で 180 度回す）。Part：ほかのアタッチメントと同じ質感（銃身の続きでない部品）。Scale：大きさの倍率

        static readonly HashSet<int> NoSuppressor = new();        // サプレッサーを付けられない武器（今は無し。散弾銃の Hunter-12 にも付けてよい：2026-10-30 ユーザー確認）

        public static Model MuzzleModel(int id, Att a) => a?.Id switch
        {
            "suppressor" when NoSuppressor.Contains(id) => null,
            // メイン武器のサプレッサー：KK Models（PACK ALPHA）の MuzzleDevice_25（2026-12-20 ユーザー指定。前は自作の KAC QDSS）。模型は前が +Z、原点は後ろの端の中心。
            //   質感はほかのアタッチメントと同じゲームの黒い金属（Part）。ハンドガンは p_suppressor（ゲームの部品）のまま
            "suppressor" => new Model { Name = "rsupp_kk", Part = true, Scale = RifleScale(id) },
            "p_compensator" => new Model { Name = "pcomp" },
            // アローヘッドブレーキ：Firearms Kit（CC0）の muzzle.005（先が矢じり形の 2 ポートのブレーキ）。模型は前が -Z
            "arrowhead" => new Model { Name = "arrowhead", Flip = true, Part = true, Scale = id == 35 ? 0.78f /* SR-20S：後ろの筒が銃身より一回り太い（銃身 13.2mm・筒 15mm） */ : RifleScale(id) },
            // ハンドガン用のアローヘッドブレーキ：矢じり形の大きなブレーキはハンドガンに付けないので、先のとがったハンドガン用のブレーキ（tools/make_pmuzzle.py。左右にポート 3 つずつ）
            "p_arrowhead" => new Model { Name = "p_arrowhead", Part = true, Scale = PistolScale(id) },
            // フラッシュコーン（円すい形のフラッシュハイダー。クリンコフ型のコーン）：Firearms Kit（CC0）の先が広がった銃口部品。模型は広がった口が -Z。
            //   模型のままでは口が 34mm と実物（28mm ほど）より大きいので 0.85 倍
            "flash_cone" => new Model { Name = "fcone", Flip = true, Part = true, Scale = 0.85f * RifleScale(id) },
            // リニアコンペンセイター（ハンドガン用。発砲の爆風を前へ逃がす筒）（make_pmuzzle.py。後ろに手で回す刻み、前に逃がしの穴）
            "p_linear_comp" => new Model { Name = "p_lincomp", Part = true, Scale = PistolScale(id) },
            // フラッシュハイダー：同じキットの muzzle.010（先が割れた筒。後ろの銃身の部分は切る）。模型は前が -Z
            "flash_hider" => new Model { Name = "fhider", Flip = true, Part = true, Scale = Slim(id, "fhider") },
            // ハンドガン用のフラッシュハイダー：9mm の 3 本爪のハイダー（make_pmuzzle.py）
            // VR-05T（ユーザーの指定の絵：銀色の筒に大きな丸穴。自作の模型 tools/make_muzzles.py）。太い銃身では銃身に合わせて大きく
            "vr05t" => new Model { Name = "vr05t", Own = true, Scale = id == 35 ? 0.76f /* SR-20S：銃口の細い猟銃。太いと浮く（2026-12-26 ユーザー指摘） */ : VrScale(id) },
            // TJ's Custom（ハンドガンのスライドの続きに見える箱形。上に大きな穴 2 つ。自作）
            "p_tjs" => new Model { Name = "p_tjs", Own = true, Scale = PistolScale(id) },
            // ショットガンのチョーク：散弾の武器だけ（自作の模型。銃身 21.4mm の Hunter-12 に合わせた太さ）
            "choke" when Effects.IsShotgun(id) => new Model { Name = "sgchoke", Own = true, Scale = Fits.Barrel.TryGetValue(id, out var cd) ? cd / 0.0214f : 1f },
            "p_flash_hider" => new Model { Name = "p_fhider", Part = true, Scale = PistolScale(id) },
            _ => null,
        };

        // ハンドガン用の部品（make_pmuzzle.py。9mm の実物の寸法）の倍率：ゲームのハンドガンは実物より 1 割ほど大きい（SP-229 のスライドの上の端が銃身の軸から 11mm）。
        //   .50 の Eagle は銃身もスライドも太いので大きく
        static float PistolScale(int id) => id == 5 ? 1.35f : 1.1f;

        // メイン武器用の部品の倍率：模型は銃身の太さ 16.4mm（M16）に合う大きさ。細い銃身（Type 89・AK-12 等）では銃身の太さに合わせて小さく（0.8 倍まで）
        const float RefBarrel = 0.0164f;
        static float RifleScale(int id) => Fits.Barrel.TryGetValue(id, out var d) ? UnityEngine.Mathf.Clamp(d / RefBarrel, 0.8f, 1f) : 1f;

        // ブレーキ・ハイダー：細い銃身（Fits.MaxBrake）では銃身に合う太さまで細く
        static float Slim(int id, string model)
        {
            float s = RifleScale(id);
            if (!Fits.MaxBrake.ContainsKey(id) || !Has(model)) return s;
            var z = ModelLoader.Load(Path.Combine(Guards.ModelDir, model)).Bounds.size;
            return Fits.BrakeScale(id, UnityEngine.Mathf.Max(z.x, z.y), s);
        }
        // VR-05T：外径は倍率 1 で 23.8mm。銃身が 20mm 以下なら 1 倍まで（太いと銃から浮く。2026-12-26 ユーザー指摘）
        static float VrScale(int id) => Fits.Barrel.TryGetValue(id, out var d) && d <= 0.0201f ? UnityEngine.Mathf.Min(1f, ThickScale(id, RefBarrel)) : ThickScale(id, RefBarrel);
        static float ThickScale(int id, float refD) => Fits.Barrel.TryGetValue(id, out var d) ? UnityEngine.Mathf.Clamp(d / refD, 0.8f, 1.15f) : 1f;

        public static bool Has(string model) => ModelLoader.FileExists(Path.Combine(Guards.ModelDir, model, "model.json"));

        // その武器に付けられるか（ゲームの部品を複製するもの・最初から付いているものは別に判断）
        public static bool Supported(int id, Att a)
        {
            if (a == null || a.Source != Source.Asset) return true;
            return a.Cat switch
            {
                Cat.Muzzle => MuzzleModel(id, a) is { } m && Has(m.Name) && Fits.Muzzles.ContainsKey(id),
                Cat.Stock when !a.Pistol => RifleStocks.Supported(id, a),
                Cat.Stock => StockModelFor(a.Id, id) is { } sm && Has(sm) && (Hinged(a.Id) ? Has(ClampModel) && (a.Id != "p_wood_stock" || Has(WoodIron)) : a.Id is "p_frame_stock" or "p_flux_stock" || Vp70Fit.ContainsKey(id) && Has(Vp70Lug) && Has($"pvp70_foot_{id:00}")) && StockAt.ContainsKey(id),
                _ => false,
            };
        }

        // ハンドガンの折りたたみストック（ベレッタ 93R 型。tools/make_stock.py で作った形）。2 つの模型を組み合わせる：
        //   金具（p93_clamp。原点＝グリップの背中の下端＝かかと）：かかとを左右からはさむ。グリップの幅に合わせて X を伸縮し、背中の傾きに合わせて回す
        //   ストック（p93_stock。原点＝ヒンジの軸）：ハンドガンの長さに合わせて Z を伸縮（基準のハンドガン 0.205m でかかとから床板まで 0.30m）
        public const string StockModel = "p93_stock", ClampModel = "p93_clamp";
        // 追加のストック：
        //   木製・スケルトン（tools/make_stocks2.py で作った形）：M93R と同じ金具でかかとに付ける（模型の原点＝ヒンジの軸）
        //   VP70（無料モデルのストック。tools/make_vp70_stock.py）：ハンマーの無いハンドガンだけ。下のあごがグリップの下の端の後ろ、
        //     上のあごがスライドの下のビーバーテイルのすぐ下に来るように、高さ（あごの間隔）をハンドガンごとに伸縮する。金具なし
        public static string StockModelFor(string att, int id) => att switch
        {
            "p_stock" => StockModel,
            "p_wood_stock" => "pwood_stock",
            "p_frame_stock" => $"pwire_stock_{id:00}",   // ワイヤーストック（銃ごとの模型。原点＝かかと。金具なしでグリップの背中に直接付く）
            "p_poly_stock" => $"pvp70_stock_{id:00}",
            "p_flux_stock" => $"pflux_stock_{id:00}",   // FLUX ストック（銃ごとの模型。原点＝かかと。フレームの後ろをはさむ箱＋2 本の棒＋床尾。tools/make_parts2.py）
            _ => null,
        };
        static bool Hinged(string att) => att is not ("p_poly_stock" or "p_frame_stock" or "p_flux_stock");
        const string WoodIron = "pwood_iron";
        // VP70 を付けられるハンドガン（ハンマーの無いもの）ごとの当て方（実物と同じく、フレームの後ろに当てる。動くスライドには触れない）。
        //   上のあご：フレームの後ろの出っ張り（ビーバーテイル）の先に、後ろから当てる。あごの塊の上の面はビーバーテイルの上の面の高さ（スライドの下）
        //   下のあご：グリップの下の端の後ろ。あごの先はグリップの背中に食い込む（隙間なし）
        //   ストックは曲げない・縮めない。グリップの短い銃（G-18C・CV-1）は、あごの開きを狭めて、その分ストックの下の部分を全長にわたって無くした模型
        //   （tools/make_vp70_stock.py --raise。下の線はまっすぐ。上の線・長さ・幅は同じ）。Raise = その量
        //   結合部の金具は、本体をストックと同じ樹脂の質感にする（びょう・ねじ・軸だけ鋼）。
        //   上の結合部：ラグ（pvp70_lug）。あごの先をはさみ、ビーバーテイルの先を受ける。あごの先はビーバーテイルの先の 4mm 後ろ
        //   下の結合部：銃ごとの金具（pvp70_foot_<id>）。あごの先にかぶせた口金から、グリップの背中に沿う板と、かかとのすぐ上をはさむコの字の金具。
        //     下のあごの先はグリップの背中の 2.2mm 後ろ（間に金具の当て板が入る）（銃ごとに先を下げた模型 tools/make_vp70_stock.py --setback）。弾倉には触れない
        //   Tang = かかとから見たビーバーテイルの先の高さ、Rear = その前後、Scale = ストックの倍率、Setback = 模型の下のあごの先を下げた量
        //   （custstock の実測 research/custom/stock_rear_profiles.txt から計算）
        public static readonly Dictionary<int, (float Tang, float Rear, float Raise, float Setback)> Vp70Fit = new()
        {
            [9] = (0.111f, -0.0042f, 0f, 0.0023f),       // SP-320
            [13] = (0.084f, 0.0045f, 0.027f, 0.0068f),   // G-18C Auto
            [23] = (0.076f, 0.0012f, 0.035f, 0.0038f),   // Compact CV-1
            [24] = (0.113f, -0.0018f, 0f, 0.0047f),      // GSH
            [37] = (0.0986f, -0.0033f, 0.0124f, 0.0045f),   // F-57（ビーバーテイルの先 y 0.031・z -0.0438。research/update_27479962/f57_stockfit.txt）
        };
        static readonly Color WireColor = new(0.128f, 0.150f, 0.185f);   // ワイヤーストックの色（sRGB の平均）
        public const float Vp70Gap = 0.090f;
        const string Vp70Lug = "pvp70_lug";
        const float Vp70Under = 0.007f, Vp70Sink = -0.004f, Vp70TipBack = 0.0083f;
        const float ClampWidth = 0.032f, StockLength = 0.30f, RefPistol = 0.205f;
        static readonly Vector3 Hinge = new(0f, -0.0025f, -0.0105f);   // 金具の模型の中のヒンジの軸
        const int StockRubber = 1;         // ゴムの当て板（グリップの材質を貼る）

        // かかとの位置（高さ, 前後）・背中の傾き（上へ 1m で前へ）・グリップの幅・ハンドガンの長さ（銃口〜スライドの後ろ）。custparts で横・後ろから 1mm ごとに測った値
        public readonly struct StockFit
        {
            public readonly float HeelY, HeelZ, Slope, Width, Length;
            public StockFit(float y, float z, float slope, float width, float length) { HeelY = y; HeelZ = z; Slope = slope; Width = width; Length = length; }
        }
        public static readonly Dictionary<int, StockFit> StockAt = new()
        {
            [1] = new(-0.0698f, -0.0458f, 0.131f, 0.0307f, 0.2025f),   // SP-229
            [5] = new(-0.0809f, -0.0549f, -0.019f, 0.0437f, 0.2718f),  // Eagle .50
            [6] = new(-0.0709f, -0.0415f, 0.187f, 0.0330f, 0.2226f),   // TT
            [7] = new(-0.0673f, -0.0412f, 0.000f, 0.0435f, 0.2031f),   // Model 92
            [8] = new(-0.0540f, -0.0442f, 0.094f, 0.0348f, 0.1944f),   // GR-21
            [9] = new(-0.0769f, -0.0515f, 0.056f, 0.0437f, 0.2061f),   // SP-320
            [13] = new(-0.0597f, -0.0445f, 0.300f, 0.0313f, 0.1854f),  // G-18C Auto
            [22] = new(-0.0697f, -0.0470f, 0.113f, 0.0294f, 0.1785f),  // J-941
            [23] = new(-0.0477f, -0.0389f, 0.281f, 0.0306f, 0.1527f),  // Compact CV-1
            [24] = new(-0.0816f, -0.0481f, -0.056f, 0.0313f, 0.2010f), // GSH
            [25] = new(-0.0655f, -0.0468f, 0.412f, 0.0340f, 0.1785f),  // 1911 Works
            [37] = new(-0.0676f, -0.0405f, 0.113f, 0.0355f, 0.1974f),  // F-57
        };

        public static float StockLen(StockFit f) => StockLength * Mathf.Clamp(f.Length / RefPistol, 0.88f, 1.15f);

        public static GameObject AttachStock(Transform root, int id, string att = "p_stock")
        {
            var model = StockModelFor(att, id);
            if (model == null || !StockAt.TryGetValue(id, out var f)) return null;
            var go = new GameObject(Mount.Prefix + "stock");
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            GameObject clamp = null, arms;
            try
            {
                if (Hinged(att)) clamp = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, ClampModel), go.transform, go.layer);
                arms = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, model), go.transform, go.layer);
            }
            catch (Exception e) { Main.Log($"[parts] stock model failed: {e.Message}"); UnityEngine.Object.Destroy(go); return null; }
            var heel = new Vector3(0f, f.HeelY, f.HeelZ);
            if (att == "p_frame_stock")
            {
                // ワイヤーストック：模型は銃ごとに背中の傾き・長さを合わせてあるので、かかとに置くだけ。質感はほかのアタッチメントと同じ
                arms.transform.localPosition = heel;
                // 質感・つやはほかのアタッチメントと同じ。色合いは見本の写真の青みがかった灰色の鋼
                Skin.ApplyPartTint(arms, root, Skin.Role.Body, WireColor);
                return go;
            }
            if (att == "p_flux_stock") { arms.transform.localPosition = heel; Skin.Own(arms, root); return go; }
            if (clamp == null)
            {
                // VP70：模型の絵（溝・切り替えレバー・床尾の筋）をそのまま使う。高さをあごの間隔に、長さをハンドガンの長さに合わせる
                var fit = Vp70Fit[id];
                const float sc = 1f;
                var at = heel + new Vector3(0f, fit.Tang - Vp70Under - Vp70Gap * sc, fit.Rear + Vp70Sink + Vp70TipBack * sc);
                arms.transform.localPosition = at;
                arms.transform.localScale = new Vector3(sc, Vp70Gap * sc, sc);
                try
                {
                    var stockMat = arms.GetComponent<MeshRenderer>().sharedMaterial;
                    var lug = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, Vp70Lug), go.transform, go.layer);
                    lug.transform.localPosition = at + new Vector3(0f, Vp70Gap * sc, -Vp70TipBack * sc);
                    lug.transform.localScale = Vector3.one * sc;
                    if (!Skin.Own(lug, root)) Skin.ApplyTiled(lug, root, stockMat, Skin.Role.Body, 1);   // 本体はストックと同じ樹脂の質感（びょう・軸は鋼のまま）
                    var foot = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, $"pvp70_foot_{id:00}"), go.transform, go.layer);
                    foot.transform.localPosition = at + new Vector3(0f, fit.Raise, -fit.Setback * sc);
                    foot.transform.localScale = Vector3.one * sc;
                    if (!Skin.Own(foot, root)) Skin.ApplyTiled(foot, root, stockMat, Skin.Role.Body, 1);
                }
                catch (Exception e) { Main.Log($"[parts] vp70 fittings failed: {e.Message}"); }
                Skin.Own(arms, root);
                return go;
            }
            var tilt = Quaternion.Euler(Mathf.Atan(Mathf.Clamp(f.Slope, -0.1f, 0.35f)) * Mathf.Rad2Deg, 0f, 0f);
            clamp.transform.localPosition = heel;
            clamp.transform.localRotation = tilt;
            clamp.transform.localScale = new Vector3((f.Width + 0.0006f) / ClampWidth, 1f, 1f);
            arms.transform.localPosition = heel + tilt * Hinge;
            arms.transform.localScale = new Vector3(1f, 1f, StockLen(f) / StockLength);
            // 色・模様・つやはほかのアタッチメント（レーザーサイト）と同じ灰色の金属。銃がタンなどの色でも同じ
            Skin.ApplyPart(clamp, root, Skin.Role.Body);
            switch (att)
            {
                case "p_wood_stock":   // 木は専用の木目のまま。鉄の部品（口金・輪・ちょうつがい）は別の模型で、ほかのアタッチメントと同じ金属の質感
                    Skin.Own(arms, root);   // 傷んだ銃では木も使い込んだ版
                    try
                    {
                        var iron = ModelLoader.Spawn(Path.Combine(Guards.ModelDir, WoodIron), go.transform, go.layer);
                        iron.transform.localPosition = arms.transform.localPosition;
                        iron.transform.localScale = arms.transform.localScale;
                        Skin.ApplyPart(iron, root, Skin.Role.Body);
                    }
                    catch (Exception e) { Main.Log($"[parts] stock iron failed: {e.Message}"); }
                    break;
                default:
                    Skin.ApplyPart(arms, root, Skin.Role.Body, StockRubber);
                    Skin.ApplyPart(arms, root, Skin.Role.Grip, 0);   // ゴムの当て板：つやを抑える
                    break;
            }
            return go;
        }

        // 銃口の部品の後ろの端の前後の位置。ふつうは銃口の先（tip）から back だけ後ろ（銃身にかぶせる）。
        // 模型が短い（フラッシュコーン）と元の銃口の部品が前へはみ出すので、模型の前の端が銃口の先より MinOut 前に出るまで前へずらす
        //   ハンドガン：銃口の面に 0.5mm 食い込ませる（銃口の面の測り誤差で細い隙間が見えないように）
        const float MinOut = 0.012f, PistolSink = 0.0005f;
        //   武器の銃口の部品を外す武器（Fits.Devices：AKSU・Hunter-32・R-15・ACE-31、MuzzleCut：AK-74・QBZ・M16）は外した後ろの端に付けるので、ずらさない
        // サプレッサー（rsupp_kk）を後ろへずらす量（m）：銃口の先の細い所（ねじ・切った残り）が後ろの端の前に見えて、くびれのように見えた（2026-12-20 ユーザー指摘）。
        //   SuppCheck（autotest -Scenario suppcheck）の銃身の太さの測り：ACE-31 は先の 24mm が細い（6.8mm、その後ろ 8.4mm）、Swiss 751 は 11mm（6.8mm、後ろ 8.0mm）、
        //   PK-Prime は 12mm（10.0mm、後ろ 11.5mm）。その分だけ後ろへずらして、首で細い所を隠す
        static readonly System.Collections.Generic.Dictionary<int, float> SuppBack = new() { [16] = 0.025f, [17] = 0.011f, [30] = 0.013f, [90001] = 0.030f };

        // 銃身がスライドの前へ出ているハンドガン（Model 92・Compact CV-1・GSH）：箱形をスライドの前の面のすぐ前まで下げる
        // PD-90：元の溝入りの銃口部品（約 30mm）を中に隠す。MP-9C：先の溝を隠す
        static readonly System.Collections.Generic.Dictionary<int, float> VrBack = new() { [34] = 0.030f, [32] = 0.012f };
        static readonly System.Collections.Generic.Dictionary<int, float> TjsBack = new() { [7] = 0.0065f, [23] = 0.0075f, [24] = 0.0035f };
        public static float ThinBack(int id) => SuppBack.TryGetValue(id, out var sb) ? sb : 0f;
        public static float SuppScale(int id) => Catalog.IsPistol(id) ? (id == 5 ? 0.85f : 0.75f) : RifleScale(id);   // PD-90 サプレッサー（太さ 43mm）：ハンドガンは元のサプレッサーに近い太さ（32mm）に
        public static float RearZ(int id, Model m, float tip, float back)
        {
            if (m.Name == "rsupp_kk" && SuppBack.TryGetValue(id, out var sb)) return RearZ0(id, m, tip, back) - sb;
            // VR-05T・チョーク（2026-12-26）：同じく細い段を中に入れてくびれを隠す。窓から銃身が見えない深さまで
            if (m.Name == "vr05t" && VrBack.TryGetValue(id, out var vb)) return RearZ0(id, m, tip, back) - Mathf.Min(vb, 0.0315f * m.Scale);
            if (m.Name == "vr05t" && SuppBack.TryGetValue(id, out sb)) return RearZ0(id, m, tip, back) - Mathf.Min(sb, 0.0315f * m.Scale);
            if (m.Name == "p_tjs" && TjsBack.TryGetValue(id, out var tb)) return RearZ0(id, m, tip, back) - tb;
            if (id == 19 && (m.Name is "vr05t" or "sgchoke")) return RearZ0(id, m, tip, back) - 0.021f;
            return RearZ0(id, m, tip, back);
        }

        static float RearZ0(int id, Model m, float tip, float back)
        {
            if (Fits.Devices.ContainsKey(id) || MuzzleCut.Has(id)) return tip - back;   // 元の銃口の部品を外した後ろの端に付ける
            if (Catalog.IsPistol(id)) return tip - back - PistolSink;
            var dir = Path.Combine(Guards.ModelDir, m.Name);
            float len = Has(m.Name) ? ModelLoader.Load(dir).Bounds.size.z * m.Scale : back + MinOut;
            return Mathf.Max(tip - back, tip + MinOut - len);
        }

        // 模型を回して、描画の範囲の「後ろの端の中心」を rear に置く（大きさは実物大のまま）
        public static GameObject AttachRear(Transform root, Model m, Vector3 rear, string name)
        {
            GameObject go;
            var dir = Path.Combine(Guards.ModelDir, m.Name);
            try { go = ModelLoader.Spawn(dir, root, root.gameObject.layer); }
            catch (Exception e) { Main.Log($"[parts] model {m.Name} failed: {e.Message}"); return null; }
            go.name = Mount.Prefix + name;
            var b = ModelLoader.Load(dir).Bounds;
            var rot = m.Flip ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            var c = rot * b.center * m.Scale;   // 回しても前後の長さは同じ
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one * m.Scale;
            go.transform.localPosition = rear - new Vector3(c.x, c.y, c.z - b.extents.z * m.Scale);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (m.Own) { go.transform.localPosition = rear; Skin.MatchGun(go, root); return Capped(go, root); }   // 焼き込んだ自前の絵に、銃の色とつやを合わせる。原点＝銃身の軸の後ろの面（箱形は範囲の中心が軸とずれる）
            if (Skin.Own(go, root)) { } else if (m.Part) Skin.ApplyPart(go, root, Skin.Role.Body); else Skin.Apply(go, root, Skin.Role.Barrel);
            if (sw.Elapsed.TotalMilliseconds > 30) Main.Log($"[parts] slow skin {name} part {m.Part}: {sw.Elapsed.TotalMilliseconds:0}ms");
            RearCap(go, root);
            return go;
        }

        static GameObject Capped(GameObject go, Transform root) { RearCap(go, root, true); return go; }

        // 銃口の部品の後ろの端のふた：模型の後ろの端は筒が開いていて（サプレッサーの首は内径 18mm）、銃身の細い武器（SR-20S・M16 Tactical）では
        //   後ろからのぞくと中の銃身の先が見えた（2026-12-19 ユーザー指摘）。後ろの端の輪切り（3mm）の外径の 97% の円板で、穴をふさぐ（後ろ向きだけ描く）
        public static int CapsForTest;
        static void RearCap(GameObject go, Transform root, bool own = false)
        {
            try
            {
                float tmin = float.MaxValue; MeshRenderer mr = null;
                var pts = new System.Collections.Generic.List<Vector3>();
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = mf.sharedMesh;
                    if (mesh == null || !mesh.isReadable) continue;
                    var m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    foreach (var v in mesh.vertices) { var p = m.MultiplyPoint3x4(v); pts.Add(p); if (p.z < tmin) { tmin = p.z; mr = mf.GetComponent<MeshRenderer>(); } }
                }
                if (pts.Count == 0 || mr == null) return;
                var c = Vector2.zero; int n = 0;
                foreach (var p in pts) if (p.z < tmin + 0.003f) { c += new Vector2(p.x, p.y); n++; }
                c /= n;
                float r = 0f;
                foreach (var p in pts) if (p.z < tmin + 0.003f) r = Mathf.Max(r, (new Vector2(p.x, p.y) - c).magnitude);
                if (own)
                {
                    // 自作の模型は頂点の並びが片寄るので平均は中心にならない（円板が 1.4mm はみ出していた）。範囲の中心と、狭い方の半分の幅で
                    float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                    foreach (var p in pts) if (p.z < tmin + 0.003f) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); }
                    c = new Vector2((x0 + x1) / 2f, (y0 + y1) / 2f); r = Mathf.Min(x1 - x0, y1 - y0) / 2f;
                }
                r *= 0.97f;
                if (r < 0.002f) return;
                var tex = mr.sharedMaterial != null && mr.sharedMaterial.HasProperty("_BaseMap") ? mr.sharedMaterial.GetTexture("_BaseMap") : null;
                var w = tex != null ? Skin.Window(tex) : Vector4.zero;
                var uv = new Vector2(w.x + w.z / 2f, w.y + w.w / 2f);
                const int N = 24;
                var vs = new Vector3[N + 1]; var uvs = new Vector2[N + 1]; var nor = new Vector3[N + 1]; var tri = new int[N * 3];
                vs[0] = Vector3.zero;
                for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2f / N; vs[i + 1] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f); }
                for (int i = 0; i <= N; i++) { uvs[i] = uv; nor[i] = Vector3.back; }
                for (int i = 0; i < N; i++) { tri[i * 3] = 0; tri[i * 3 + 1] = 1 + (i + 1) % N; tri[i * 3 + 2] = 1 + i; }   // 後ろ（-Z）から見て時計回り
                var cap = new Mesh { name = Mount.Prefix + "rearcap" };
                cap.vertices = vs; cap.uv = uvs; cap.normals = nor; cap.triangles = tri; cap.RecalculateBounds();
                var cg = new GameObject(Mount.Prefix + "rearcap");
                cg.layer = go.layer;
                cg.transform.SetParent(go.transform, false);
                // 武器の根元の座標で置いてから、部品の子の座標に
                var world = root.TransformPoint(new Vector3(c.x, c.y, tmin + 0.0008f));
                cg.transform.position = world;
                cg.transform.rotation = root.rotation;
                var ls = go.transform.lossyScale; var rs = root.lossyScale;
                cg.transform.localScale = new Vector3(rs.x / ls.x, rs.y / ls.y, rs.z / ls.z);
                cg.AddComponent<MeshFilter>().sharedMesh = cap;
                cg.AddComponent<MeshRenderer>().sharedMaterial = mr.sharedMaterial;
                CapsForTest++;
                Main.Log($"[parts] rear cap {go.name}: r={r:F4} z={tmin:F4}");
            }
            catch (Exception e) { Main.Log("[parts] rear cap failed: " + e.Message); }
        }
    }
}

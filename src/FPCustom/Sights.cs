using System.Collections.Generic;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // サイト。最初から付いているサイトを外したときは、照準点をアイアンサイト（前の照星の先端）の高さへ下げる。
    // 高さは autotest -Dev -Scenario custsight で測った値：照星の先端 + 3mm（最初からアイアンサイトの武器の照準点は、照星の先端の -5〜+6mm、中央 +3mm）
    public static class Sights
    {
        // 武器 → アイアンサイトの照準点の高さ（武器の根元の座標、m）
        static readonly Dictionary<int, float> IronY = new()
        {
            [2] = 0.0671f,    // AK-12（照星 0.0641）
            [12] = 0.0643f,   // AKM（照星 0.0613。横のマウントのスコープを外す）
            [14] = 0.0463f,   // VAL（照星 0.0433）
            [17] = 0.0613f,   // Swiss 751（照星 0.0583。スコープを外す）
        };

        // 同じ模型でアイアンサイトのままの武器があるときは、その照準点（位置・向き）をそのまま使う
        static readonly Dictionary<int, int> IronFrom = new()
        {
            [28] = 27,   // Viper M5A3 ← MPS-5（銃口の位置も同じ）
        };

        // アイアンサイトの高さを照星の描画物から求める武器（照星の先端 + 2mm。ハンドガンは前後の照準の上端をそろえて狙う）
        static readonly Dictionary<int, string> IronPost = new()
        {
            [9] = "W_Mk23Mod0_Skeleton/Mk23Mod0Rig/Root/Slider/Sight Body/Front Sight",   // SP-320：ドットサイトを外すと下のアイアンサイト
        };

        // 最初からサイトが付いていて、外すとアイアンサイトが無い武器
        // R-15 はアイアンサイトがたたんだまま（起こした形が無い）で、たたんだ照門が目の前をふさぐ
        static readonly HashSet<int> NoIron = new() { 16, 18, 15, 30, 36, 34, 35 };   // ACE-31、Hunter-32、Tactic R-15、PK-Prime（カバーの高いレールで照準の線が通らない）、M16 Tactical（照門がたたんだまま）、PD-90（アイアンサイトが無い）

        public static bool HasIron(int id) => !NoIron.Contains(id);

        public static bool HasFactorySight(int id)
        {
            foreach (var p in Factory.On(id)) if (Catalog.Get(p.Att)?.Cat == Cat.Sight) return true;
            return false;
        }

        static Transform AimPoint(DemoWeapon dw)
        {
            var g = dw?.scopeGroups;
            return g != null && g.Count > 0 && g[0]?.attachments != null && g[0].attachments.Count > 0 ? g[0].attachments[0]?.aimPoint : null;
        }

        public static void Apply(GameObject inst, GameObject prefab, int id)
        {
            var dw = inst.GetComponent<DemoWeapon>(); var pdw = prefab.GetComponent<DemoWeapon>();
            var ap = AimPoint(dw); var pap = AimPoint(pdw);
            if (dw == null && pdw != null)
            {
                // 見た目だけの複製（ボット戦のボットの武器）：照準点は無いので、サイトの形だけ載せる
                try
                {
                    Optics.Restore(inst, prefab, id);
                    var e2 = Store.Equipped(id, Cat.Sight);
                    if (e2 != null && !Catalog.IsFactory(e2, id)) Optics.Apply(inst, prefab, id, e2);
                }
                catch (System.Exception e) { Main.Log("[sights] visual-only sight failed: " + e.Message); }
                return;
            }
            if (ap == null || pap == null)
            {
                // 照準点（スコープの枠）の無い武器（SR-20S）：サイトの形だけ載せる（目の線はゲームの決まった位置。Optics.MinReticle で模様の高さを合わせる）
                if (dw != null && pdw != null && Catalog.Realistic.ContainsKey(id))
                {
                    Optics.Restore(inst, prefab, id);
                    var e3 = Store.Equipped(id, Cat.Sight);
                    if (e3 != null && !Catalog.IsFactory(e3, id)) Optics.Apply(inst, prefab, id, e3);
                }
                return;
            }
            // まずゲームのまま（照準点の親に対する位置・向き）に戻す
            ap.localPosition = pap.localPosition; ap.localRotation = pap.localRotation;
            Optics.Restore(inst, prefab, id);
            var eq = Store.Equipped(id, Cat.Sight);
            if (eq != null && !Catalog.IsFactory(eq, id)) Optics.Apply(inst, prefab, id, eq);   // 別のサイトを載せる
            else if (eq == null && HasFactorySight(id)) ToIron(inst, prefab, id, ap, pap);
            if (eq == null || Catalog.IsFactory(eq, id)) Optics.LevelVanilla(inst, id, ap);   // MP-9C・PP-41：構えたとき模型が水平に
            Optics.RedDot(inst);
            PullEye(inst, prefab, id);
            // 構えたときの倍率（照準の aimFovZoom）：画面のレンズの付いたスコープ（ACOG・Burris）を載せたら、M16 Tactical のままの 1（拡大はレンズの中だけ）。ほかはゲームのまま
            try
            {
                var zsa = dw.scopeGroups[0].attachments[0]; var zpsa = pdw.scopeGroups[0].attachments[0];
                var lo = eq != null && !Catalog.IsFactory(eq, id) ? Optics.Get(eq) : null;
                zsa.aimFovZoom = lo?.LensGlass != null ? 1f : zpsa.aimFovZoom;
            }
            catch { }
            // 画面のレンズ（build 27479962 から）：手に持ったまま付け替えたときも、すぐ出す／隠す（ゲームの照準の更新を呼ぶ。Lens が外した武器では隠す）
            try { if (dw._screenLens != null) dw.UpdateAimPoint(); } catch { }
            // ストック付きのハンドガン：肩に当てて構える（ライフルと同じく、目からグリップの背中まで ShoulderReach。照準の線はそのまま前後だけ）
            var st = Store.Equipped(id, Cat.Stock);
            if (st != null && AssetParts.Supported(id, st) && AssetParts.StockAt.TryGetValue(id, out var sa))
            {
                var lp = inst.transform.InverseTransformPoint(ap.position);
                lp.z = sa.HeelZ - ShoulderReach;
                if (eq == null && IronLine.TryGetValue(id, out var il))    // アイアンサイト：目を前後のサイトを結ぶ線の上へ。照準点を決めた後に Stance が銃を肩へ引く（目がその分サイトに近づく）ので、その目の位置で合わせる
                {
                    var butt = Stance.ButtLocal(inst.transform, true); float z = lp.z;
                    lp = OnIronLine(il, z - Stance.PullBack(butt == Vector3.zero ? -0.306f : butt.z)); lp.z = z;
                }
                else if (eq == null && id == 9) lp.y -= 0.002f + EyeAbove;   // SP-320：前後の高さが同じで、照準点は照星の 2mm 上（ToIron）
                ap.position = inst.transform.TransformPoint(lp);
            }
        }

        public const float ShoulderReach = 0.16f;

        // ---------- ストック付きで構えたときの、前後のアイアンサイトの合わせ（2026-12-30 ユーザー指摘） ----------
        //   ゲームの照準点は、目がサイトから 20cm 以上後ろの構えに合わせてあり、サイトの線より 1〜7mm 高い。
        //   肩当ての構えは目が 10cm ほどまで近づくので、そのままの高さだと前と後ろのサイトがずれて見える（TT・Jericho で 1〜2 度）。
        //   前後のサイトの上端の中心（銃の座標、m。模型から：research/flux/sight.py）を結んだ線を目の位置まで延ばす。
        public static readonly Dictionary<int, (Vector3 Rear, Vector3 Front)> IronLine = new()
        {
            [1] = (new(0f, 0.0750f, -0.0784f), new(0f, 0.0750f, 0.0926f)),
            [5] = (new(0f, 0.0858f, -0.0814f), new(0f, 0.0858f, 0.2174f)),
            [6] = (new(-0.0013f, 0.0691f, -0.0747f), new(-0.0013f, 0.0663f, 0.1043f)),
            [7] = (new(-0.0012f, 0.0761f, -0.0592f), new(-0.0012f, 0.0764f, 0.1142f)),
            [8] = (new(0.0001f, 0.0706f, -0.0822f), new(0.0001f, 0.0698f, 0.0914f)),
            [13] = (new(0f, 0.0583f, -0.0646f), new(0f, 0.0583f, 0.0964f)),
            [22] = (new(0.0016f, 0.0720f, -0.0597f), new(0.0016f, 0.0681f, 0.0843f)),
            [23] = (new(0f, 0.0615f, -0.0743f), new(0f, 0.0606f, 0.0520f)),
            [24] = (new(0f, 0.0611f, -0.0897f), new(0f, 0.0617f, 0.0808f)),
            [25] = (new(0f, 0.0763f, -0.0640f), new(0f, 0.0743f, 0.0896f)),
            [37] = (new(-0.0002f, 0.0727f, -0.0878f), new(-0.0002f, 0.0735f, 0.0931f)),
        };
        const float EyeAbove = 0.0007f;   // 目は照準点より 0.7mm 上に来る（全ハンドガンで測って同じ）
        static Vector3 OnIronLine((Vector3 Rear, Vector3 Front) il, float z)
        {
            var r = il.Rear; var f = il.Front;
            var p = Vector3.LerpUnclamped(r, f, (z - r.z) / (f.z - r.z)); p.y -= EyeAbove;
            return p;
        }

        // ---------- 構えたときにカメラが前へ出る武器（PD-90） ----------
        //   エイムの層（cameraBlend = 1）はカメラを照準点へ動かす。PD-90 のゲームの照準点はサイトそのものの位置（腰だめの目より 12cm 前）で、
        //   構えるとカメラが 12cm 前へ出て、画面が 8% 大きく見える（他の武器は 1.00 倍。2026-12-19 ユーザー指摘・画面の比較で確認）。
        //   照準点を照準の線に沿って後ろへ下げる（線は同じなので、照準の合い方は変わらない）。値は照準の組ごと（[0] サイト、[1] ポイントエイム）
        public static readonly Dictionary<int, float[]> EyeBack = new() { [34] = new[] { 0.118f, 0.066f } };
        public static void PullEye(GameObject inst, GameObject prefab, int id)
        {
            if (!EyeBack.TryGetValue(id, out var back)) return;
            var dw = inst.GetComponent<DemoWeapon>(); var pdw = prefab.GetComponent<DemoWeapon>();
            if (dw?.scopeGroups == null || pdw?.scopeGroups == null) return;
            var fwd = inst.transform.TransformDirection(Mount.Frame(id) * Vector3.forward);
            for (int g = 0; g < back.Length && g < dw.scopeGroups.Count && g < pdw.scopeGroups.Count; g++)
            {
                try
                {
                    var ap = dw.scopeGroups[g].attachments[0].aimPoint; var pap = pdw.scopeGroups[g].attachments[0].aimPoint;
                    if (ap == null || pap == null) continue;
                    if (g > 0) { ap.localPosition = pap.localPosition; ap.localRotation = pap.localRotation; }   // [0] は Apply が戻して置き直した後
                    ap.position -= fwd * back[g];
                }
                catch { }
            }
        }

        static void ToIron(GameObject inst, GameObject prefab, int id, Transform ap, Transform pap)
        {
            // 最初のサイトを外した：アイアンサイトの高さへ
            var root = inst.transform; var proot = prefab.transform;
            var pos = proot.InverseTransformPoint(pap.position);
            var rot = Quaternion.Inverse(proot.rotation) * pap.rotation;
            if (IronFrom.TryGetValue(id, out var src) && AimPoint(Tracker.ItemById(src)?.Weapon?.gameObject?.GetComponent<DemoWeapon>()) is { } sap)
            {
                var sr = Tracker.ItemById(src).Weapon.gameObject.transform;
                pos = sr.InverseTransformPoint(sap.position);
                rot = Quaternion.Inverse(sr.rotation) * sap.rotation;
            }
            else if (IronY.TryGetValue(id, out var y)) pos.y = y;
            else if (IronPost.TryGetValue(id, out var post) && proot.Find(post) is { } pt) pos.y = Lab.MeshBounds(pt, proot).max.y + 0.002f;
            ap.position = root.TransformPoint(pos);
            ap.rotation = root.rotation * rot;
            LastAim = pos;
        }

        public static Vector3 LastAim;   // テスト用（武器の根元の座標）
    }
}

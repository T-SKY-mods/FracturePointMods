using System;
using FPModOption;
using HarmonyLib;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // スコープの画面上のレンズ（build 27479962 から。ScreenSpaceLens）。
    //   ゲームは最初から付いているスコープ（Swiss 751 のスコープなど）の武器に、構えたとき画面にレンズ（拡大・倍率切り替え・倍率ごとの感度）を出す。
    //   条件は「スコープの描画が有効」かつ「1 番目の照準（_scopeIndex 0）」だけなので、Mod でスコープを外した・ほかのサイトに替えた武器でも出てしまう。
    //   その武器ではレンズを隠し、倍率の切り替え・倍率ごとの感度・切り替えの案内も止める
    public static class Lens
    {
        public static int HiddenForTest;

        public static void Patch(HarmonyLib.Harmony h)
        {
            P(h, "UpdateAimPoint", null, nameof(UpdateAimPoint_Post));
            P(h, "SetScopeRenderActive", null, nameof(UpdateAimPoint_Post));   // 構えたときのスコープの描画の切り替えでもレンズを出す（custfx で出たまま残った）
            P(h, "ToggleMagnification", nameof(Toggle_Pre), null);
            P(h, "get_LensLookScale", null, nameof(LookScale_Post));
            P(h, "get_ShowMagnificationHint", null, nameof(Hint_Post));
        }

        static void P(HarmonyLib.Harmony h, string name, string pre, string post)
        {
            var m = AccessTools.Method(typeof(DemoWeapon), name);
            if (m == null) { Main.Log($"[lens] Weapon.{name} not found (older game?)"); SafePatcher.Track("FPCustom", "Weapon." + name, "not found"); return; }
            try { h.Patch(m, pre == null ? null : CoopGuard.Hm(typeof(Lens), pre), post == null ? null : CoopGuard.Hm(typeof(Lens), post)); }
            catch (Exception e) { Main.Log($"[lens] patch {name} failed: {e.Message}"); }
        }

        // 最初から付いているスコープを外した（別のサイト・アイアンサイト）か。画面のレンズの付いたスコープ（ACOG・Burris）を載せたときは、そのレンズを出す
        public static bool Removed(DemoWeapon dw)
        {
            if (dw == null) return false;
            int id = Weapons.IdOf(dw);
            if (id < 0 || !Sights.HasFactorySight(id)) return false;
            var eq = Store.Equipped(id, Cat.Sight);
            return eq == null || !Catalog.IsFactory(eq, id) && !(Optics.Get(eq)?.LensGlass != null && _orig.ContainsKey(dw.Pointer));
        }

        // ほかの武器の画面のレンズのスコープを載せる（ACOG・Burris）：武器のレンズのガラス・材質を複製したものに替え、ゲームに作り直させる
        //   （ゲームは構えたとき SetScopeRenderActive → PrepareScreenLens で、今のレンズが無ければガラス・材質から作る）
        static readonly System.Collections.Generic.Dictionary<IntPtr, (MeshRenderer glass, UnityEngine.Material mat, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Renderer> occ)> _orig = new();
        public static int AttachedForTest;
        static readonly System.Collections.Generic.Dictionary<IntPtr, UnityEngine.Material> _mats = new();
        public static void Attach(UnityEngine.GameObject inst, MeshRenderer glass, UnityEngine.Material mat)
        {
            var dw = inst.GetComponent<DemoWeapon>();
            if (dw == null) return;
            try
            {
                if (!_orig.ContainsKey(dw.Pointer)) _orig[dw.Pointer] = (dw.screenLensGlass, dw.screenLensMaterial, dw.screenLensOccluders);
                Drop(dw);
                // レンズの材質は武器ごとの複製にする（M16 Tactical・SR-20S のものと同じ材質を共有すると、
                //   ほかの武器でレンズを作り直したり捨てたりしたとき、もとの武器のレンズが出なくなるおそれ：2026-12-19 ユーザー指摘）
                if (_mats.TryGetValue(dw.Pointer, out var oldMat) && oldMat != null && oldMat != mat) UnityEngine.Object.Destroy(oldMat);
                var own = mat != null && Environment.GetEnvironmentVariable("FP_LENS_SHARED") != "1" ? new UnityEngine.Material(mat) { name = mat.name + "_FPC" } : mat;
                _mats[dw.Pointer] = own;
                dw.screenLensGlass = glass;
                dw.screenLensMaterial = own;
                dw.screenLensOccluders = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Renderer>(0);
                AttachedForTest++;
            }
            catch (Exception e) { Main.Log("[lens] attach failed: " + e.Message); }
        }

        // 載せたレンズを外して、武器のままのガラス・材質に戻す（サイトを付け直すたびに Optics.Restore から）
        public static void Detach(UnityEngine.GameObject inst, UnityEngine.GameObject prefab)
        {
            var dw = inst.GetComponent<DemoWeapon>();
            if (dw == null || !_orig.TryGetValue(dw.Pointer, out var o)) return;
            try
            {
                Drop(dw);
                dw.screenLensGlass = o.glass; dw.screenLensMaterial = o.mat; dw.screenLensOccluders = o.occ;
                if (_mats.TryGetValue(dw.Pointer, out var own) && own != null && own != o.mat && own.name.EndsWith("_FPC")) UnityEngine.Object.Destroy(own);
                _mats.Remove(dw.Pointer);
            }
            catch (Exception e) { Main.Log("[lens] detach failed: " + e.Message); }
            _orig.Remove(dw.Pointer);
        }

        static void Drop(DemoWeapon dw)
        {
            var l = dw._screenLens;
            if (l == null) return;
            try { l.Hide(); } catch { }
            try { l.Dispose(); } catch (Exception e) { Main.Log("[lens] dispose failed: " + e.Message); }
            dw._screenLens = null;
        }

        static void UpdateAimPoint_Post(DemoWeapon __instance)
        {
            try
            {
                var lens = __instance._screenLens;
                if (lens == null || !Removed(__instance)) return;
                lens.Hide();
                HiddenForTest++;
            }
            catch { }
        }

        static bool Toggle_Pre(DemoWeapon __instance, ref bool __result)
        {
            try { if (Removed(__instance)) { __result = false; return false; } } catch { }
            return true;
        }

        static void LookScale_Post(DemoWeapon __instance, ref float __result)
        {
            try { if (Removed(__instance)) __result = 1f; } catch { }
        }

        static void Hint_Post(DemoWeapon __instance, ref bool __result)
        {
            try { if (Removed(__instance)) __result = false; } catch { }
        }
    }
}

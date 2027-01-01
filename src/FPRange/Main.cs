using System;
using FPModOption;
using HarmonyLib;
using MelonLoader;

[assembly: MelonInfo(typeof(FPRange.Main), "FPRange", "1.0.0", "Claude")]
[assembly: MelonGame("Kyrylo Burlaka", "Fracture Point Release")]

namespace FPRange
{
    // 射撃場マネキン：拠点の射撃場の右の 3 レーンに、特殊部隊・美術館の警備・警備員（見た目・当たり判定・倍率・防具は本物と同じ）を置き、
    //   当たった所の横に、ゲームが計算したダメージ（弾速・距離・防具・レアリティ・アタッチメントこみ）を出す
    public class Main : MelonMod
    {
        public static bool Active;

        public override void OnInitializeMelon()
        {
            try
            {
                if (GameVersion.Disabled) { Core.Log("[range] all mods are disabled: OFF"); return; }
                if (!Settings.Enabled("FPRange")) { Core.Log("[range] turned off in the MOD tab"); return; }
                Active = Hits.Install(HarmonyInstance);
                if (!Active) { SafePatcher.Track("FPRange", "BulletHandler.BulletHit", "not found"); GameVersion.AddDegraded("射撃場のマネキン"); }
                CoopGuard.Entered += () => { Dummies.Remove(); Popups.Clear(); };
                RangeTest.Register();
                Core.Log($"[range] {(Active ? "ready" : "OFF (patch failed)")}");
            }
            catch (Exception e) { Active = false; Core.Log("[range] init failed: " + e); GameVersion.ModOff("FPRange", e.GetType().Name); }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            try { Dummies.Forget(); Popups.Clear(); Hits.Clear(); } catch { }
        }

        public override void OnLateUpdate()
        {
            if (!Active || CoopGuard.Off) return;
            try { Dummies.Tick(); if (TestMode.Active) RangeTest.Tick(); } catch (Exception e) { Core.LogOnce("range", "[range] " + e); }
        }
    }
}

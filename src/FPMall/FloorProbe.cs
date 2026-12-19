using System;
using Il2Cpp;

namespace FPMall
{
    // 調べ（FP_MALL_FLOORPROBE=1 のときだけ）：エンドレスの 2 階目以降がどの経路で作られるか、LevelElevator の呼び出しを記録する
    public static class FloorProbe
    {
        public static void Install(HarmonyLib.Harmony h)
        {
            if (Environment.GetEnvironmentVariable("FP_MALL_FLOORPROBE") != "1") return;
            foreach (var n in new[] { "StartMove", "Start", "SetupNormalFloor", "SetupEndlessFloor", "ConfigureCoopFloor", "MoveToNextFloor", "SetupNewLevel", "OnPostDungeonBuild", "PostDungeonBuild", "BuildDungeon", "ReturnToHub" })
            {
                try
                {
                    var m = HarmonyLib.AccessTools.Method(typeof(LevelElevator), n);
                    if (m == null) { Main.Log("[floorprobe] no method " + n); continue; }
                    h.Patch(m, new HarmonyLib.HarmonyMethod(typeof(FloorProbe), nameof(Pre)));
                    Main.Log("[floorprobe] patched " + n);
                }
                catch (Exception e) { Main.Log($"[floorprobe] {n}: {e.Message}"); }
            }
        }
        static void Pre(LevelElevator __instance, System.Reflection.MethodBase __originalMethod)
        {
            try { Main.Log($"[floorprobe] {__originalMethod.Name} on '{__instance?.name}' floor {__instance?.CurrentFloor}"); } catch { }
        }
    }
}

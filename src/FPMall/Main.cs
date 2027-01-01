using System;
using FPModOption;
using MelonLoader;

[assembly: MelonInfo(typeof(FPMall.Main), "FPExtraMaps", "1.0.0", "T-SKY")]
[assembly: MelonGame("Kyrylo Burlaka", "Fracture Point Release")]

namespace FPMall
{
    // マップ追加mod（FPExtraMaps、前の名前は FPMall）：エンドレスランに新しいマップ（閉鎖中・改装工事中のショッピングモール）を加える
    public class Main : MelonMod
    {
        public static void Log(string m) => Core.Log("[mall] " + m);

        public static string CurrentScene = "";
        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            Air.Forget(); LootBoost.ForgetTables();
            CurrentScene = sceneName; Keycard.OnScene();
            // 調査（2026-12-14）：拠点・メニューでも、階の部品（オフィスの生成器と部屋の部品）が読み込まれているか
            if (System.Environment.GetEnvironmentVariable("FP_MALL_HUBPROBE") == "1")
                try
                {
                    var cfgs = UnityEngine.Resources.FindObjectsOfTypeAll<Il2CppDungeonArchitect.Builders.Snap.SnapConfig>();
                    var names = new System.Collections.Generic.List<string>(); foreach (var c in cfgs) if (c != null) names.Add(c.gameObject.name + "(" + (c.Modules?.Length ?? -1) + ")");
                    int clean = 0; foreach (var g in UnityEngine.Resources.FindObjectsOfTypeAll<UnityEngine.GameObject>()) if (g != null && g.name == "Room_Clean") clean++;
                    Log($"[hubprobe] scene {sceneName}: snap configs {string.Join(", ", names)}; Room_Clean objects {clean}; loot points {UnityEngine.Resources.FindObjectsOfTypeAll<Il2Cpp.LootSpawnPoint>().Length}");
                }
                catch (System.Exception e) { Log("[hubprobe] " + e.Message); }
        }

        public override void OnInitializeMelon()
        {
            try
            {
                if (GameVersion.Disabled) { Log("all mods are disabled: mall OFF"); return; }
                if (!Settings.Enabled("FPExtraMaps")) { Log("turned off in the MOD tab: mall floors OFF"); return; }
                Config.Load(); SpawnConfig.Load();
                bool ok = Floor.Install(HarmonyInstance); FloorProbe.Install(HarmonyInstance);
                Keycard.Install(HarmonyInstance); LoadScreen.Install(HarmonyInstance);
                if (ok) Link.MallChance = () => Kit.Failed ? -1f : Floor.ChanceNow;
                Probe.Register();
                G1Test.Register(); BackTest.Register();
                GraphProbe.Register(); PlayTest.Register(); PerfTest.Register(); WalkPerf.Register(); ReRunTest.Register(); QualTest.Register(); Play6Test.Register(); KitProf.Register(); KeyProbe.Register(); KeycardTest.Register(); ShowTest.Register(); RideTest.Register(); Play7Test.Register();
                if (!ok) Floor.Degrade("the floor hooks could not be installed (game update?)");
                Log($"loaded, floor hook {(ok ? "ok" : "FAILED")}, chance {Config.Chance}");
            }
            catch (Exception e) { Log("init failed: " + e); GameVersion.ModOff("FPExtraMaps", e.GetType().Name); }
        }
    }
}

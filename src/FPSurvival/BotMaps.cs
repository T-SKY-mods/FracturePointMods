using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;

namespace FPSurvival
{
    // ボット戦の地図：屋上（サバイバルと同じ）と、エンドレスの階（オフィス・刑務所・ギャラリー・駐車場）。
    // エンドレスの階はゲームが部屋をつないで毎回ちがう形に作るので、種類（location）と seed を決めて、いつも同じ形にする。
    // その形に合わせて、出現地点・ふさぐ所・遮蔽物を BotLayouts に決めてある
    public static class BotMaps
    {
        public sealed class Map
        {
            public string Id, Ja, En;
            public int Location = -1;   // -1 = 屋上
            public uint Seed;
            public string LabelNow => Main.T(Ja, En);
        }

        public static readonly Map[] All =
        {
            new Map { Id = "roof", Ja = "屋上", En = "ROOFTOP" },
            // location：0 オフィス、1 ギャラリー、2 駐車場、3 刑務所（seed 101 は 1・3 でボスの階になるので使わない）
            new Map { Id = "office", Ja = "オフィス", En = "OFFICE", Location = 0, Seed = 202 },
            new Map { Id = "prison", Ja = "刑務所", En = "PRISON", Location = 3, Seed = 202 },
            new Map { Id = "gallery", Ja = "ギャラリー", En = "GALLERY", Location = 1, Seed = 202 },
            new Map { Id = "parking", Ja = "駐車場", En = "PARKING", Location = 2, Seed = 202 },
        };

        // 端末で選べる地図：いまは屋上だけ（ほかの地図はテストで ChooseMapForTest から使う）
        public static readonly string[] Offered = { "roof" };
        public static bool IsOffered(int i) => i >= 0 && i < All.Length && Array.IndexOf(Offered, All[i].Id) >= 0;
        public static Map ById(string id) => All.FirstOrDefault(m => m.Id == id) ?? All[0];
        // いま遊んでいる地図（ボット戦でなければ屋上）
        public static Map Current => Arena.Bots ? ById(Stash.Pending?.BotMap) : All[0];
        public static bool Dungeon => Arena.Bots && Current.Location >= 0;

        // テスト・調査用に、ボット戦でなくても種類と seed を決められる
        public static int ForceLocation = -1;
        public static float SeedAppliedAt = -1f;   // この階の seed を決めた時刻（階ができるのはこの後）
        public static uint ForceSeed;
        static bool _patched;

        public static void Patch(HarmonyLib.Harmony h)
        {
            if (_patched) return;
            _patched = true;
            SafePatcher.Patch(h, typeof(LevelElevator), "SetupEndlessFloor", null, nameof(Loc_Pre), null, typeof(BotMaps), gate: false);
            SafePatcher.Patch(h, typeof(Il2CppCoop.CoopFloors), "ResolveSeed", null, null, nameof(Seed_Post), typeof(BotMaps), gate: false);
        }

        static int WantLocation => ForceLocation >= 0 ? ForceLocation : Dungeon && Stash.InRun ? Current.Location : -1;
        static uint WantSeed => ForceLocation >= 0 ? ForceSeed : Dungeon && Stash.InRun ? Current.Seed : 0u;

        static void Loc_Pre(ref int forcedLocation)
        {
            int l = WantLocation;
            if (l < 0) return;
            forcedLocation = l;
            Main.Log($"[maps] floor type {l}");
        }

        static void Seed_Post(uint localSeed, ref uint __result)
        {
            if (WantLocation < 0 || WantSeed == 0u) return;
            Main.Log($"[maps] floor seed {__result} -> {WantSeed}");
            __result = WantSeed;
            SeedAppliedAt = Time.realtimeSinceStartup;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppEnemyAI;
using UnityEngine;

namespace FPSurvival
{
    // 調査用（survinfo）：サバイバルに出る敵の体力・弾の強さ・防具・死体の名前と、MP-9C の左手の枠を読むだけ
    internal static class EnemyInfo
    {
        static void L(string s) => Core.Log("[survinfo] " + s);
        static void Safe() { var p = UnityEngine.Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) { p.invincible = true; p.Health = p.MaxHealth; } }
        static void Dump(string when)
        {
            foreach (var h in Arena.AliveForTest().ToList())
            {
                var root = h.transform.parent != null ? h.transform.parent : h.transform; var c = root.GetComponentInChildren<StateController>(true); var cs = c?.classStats;
                L($"{when} {root.name}: type={h.enemyType} hp={h.health} stats={cs?.name} bullet={cs?.bulletDamage} rate={cs?.shotRateFactor} error={cs?.shotErrorRate} delay={cs?.startShootDelay} burst={c?.maximumBurst} mag={c?.bullets} armor={(h.Armor != null ? h.Armor.name + "/" + h.Armor.activeInHierarchy : "-")}");
                foreach (var w in root.GetComponentsInChildren<Il2CppBallistics.Weapon>(true)) L($"   muzzle {w.name} damage {w.MuzzleDamage} pellets {w.firePellets} {w.pelletCount} used={c?.Weapon != null && c.Weapon.Pointer == w.Pointer}");
                if (root.name.StartsWith("BossFirst")) { float md = root.GetComponentInChildren<Il2CppBallistics.Weapon>(true).MuzzleDamage; Core.Log($"[test] CHECK boss hp {h.health}, bullet {Arena.BossMuzzleForTest} -> {md} (wave x1.5): {(h.health == Waves.BossHp && Mathf.Abs(md - Arena.BossMuzzleForTest * Waves.BossDamage * 1.5f) < 0.01f ? "PASS" : "FAIL")}"); }
                foreach (var x in root.GetComponentsInChildren<LootableChanceItems>(true)) L($"   loot name '{x.Name}' ({(x.loot != null ? x.loot.name : "-")}) desc '{x.GetDescription()}'");
                L("   hit " + string.Join(" ", root.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).Select(k => $"{k.name}x{k.DamageMultiplier:0.##}")));
            }
        }
        static void Grip()
        {
            var dw = Weapons.ItemById(32)?.Weapon?.gameObject?.GetComponent<Il2CppDemo.Scripts.Runtime.Item.Weapon>(); var l = dw?.gripAttachments?.attachments;
            L($"MP-9C grip slots {(l == null ? -1 : l.Count)} active {dw?.gripAttachments?._activeIndex}");
            if (dw == null) return;
            for (int i = 0; l != null && i < l.Count; i++) L($"   slot {i} '{l[i]?.name}' settings {l[i]?.attachmentLayerSettings?.Count}");
            foreach (var mf in dw.GetComponentsInChildren<Renderer>(true)) L($"   part {mf.name} on {mf.transform.parent?.name} enabled {mf.enabled}");
            var g = Weapons.ItemById(2)?.Weapon?.gameObject?.transform.Find("GripMount");
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) L($"   AK-12 grip {mf.name} mesh {mf.sharedMesh?.name} readable {mf.sharedMesh?.isReadable} verts {mf.sharedMesh?.vertexCount}");
        }
        public static List<(string, System.Action)> Steps()
        {
            Arena.PrepSeconds = 600f; Arena.BreakSeconds = 600f; Arena.SpawnInterval = 0.5f; Arena.BossInterval = 0.5f;
            var s = SpawnProbe.StartSteps();
            s.Add(("grip", Grip));
            s.Add(("wave", () => { Safe(); Arena.SpecForTest = new WaveSpec { Office = 5, Gallery = 2, Special = 2, Boss = 1, MaxAlive = Waves.MaxAlive, Damage = 1.5f }; Arena.SkipTimerForTest(); }));
            for (int i = 0; i < 6; i++) s.Add(("wait", Safe));
            s.Add(("dump", () => Dump("alive"))); s.Add(("kill", () => SurvivalTest.KillAll(99))); s.Add(("wait", Safe)); s.Add(("wait", Safe));
            s.Add(("result", () => Core.Log("[test] CHECK enemy info read: PASS")));
            return s;
        }
    }
}

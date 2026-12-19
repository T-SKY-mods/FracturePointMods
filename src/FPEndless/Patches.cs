using System;
using System.Collections.Generic;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Random = System.Random;

namespace FPEndless
{
    public static class Patches
    {
        static readonly Random Rng = new();
        public static int SpawnCalls, SpawnAsked, SpawnGiven, LootRerolls, DamageScaled, LootCalls; public static double LootMs;   // テスト・ログ用

        public static bool Install(HarmonyLib.Harmony h)
        {
            var c = typeof(Patches);
            bool ok = SafePatcher.Patch(h, typeof(ButtonStartEndlessMode), "StartEndlessRun", null, nameof(StartRun_Pre), null, c);
            ok &= SafePatcher.Patch(h, typeof(EnemySpawner), "Spawn", null, nameof(Spawn_Pre), null, c);
            // 敵が受けるダメージ（体力の倍率）。2 つの入口があり、片方がもう片方を呼ぶかもしれないので、外側の 1 回だけ割る
            ok &= SafePatcher.Patch(h, typeof(Il2CppEnemyAI.EnemyHealth), "TakeDamage", new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(Collider), typeof(GameObject), typeof(bool) }, nameof(Hit6_Pre), nameof(Hit_Post), c);
            ok &= SafePatcher.Patch(h, typeof(Il2CppEnemyAI.EnemyHealth), "TakeDamage", new[] { typeof(float) }, nameof(Hit1_Pre), nameof(Hit_Post), c);
            if (!ok) return false;
            // 戦利品の運（欠けても遊べる）
            SafePatcher.Patch(h, typeof(SpawnableLoot), "GetLoot", null, null, nameof(Loot_Post), c);
            return true;
        }

        // ---------- 参加費 ----------
        static bool StartRun_Pre(ButtonStartEndlessMode __instance)
        {
            try
            {
                // サバイバルの開始・サバイバルのページはサバイバルmod の担当（調整は効かせない）
                if (Link.SurvivalPageOpen() || Link.InSurvival()) return true;
                if (Main.Scene != Core.HubScene || __instance.inProcess) return true;   // 開始の途中で押し直したときは二重に引かない
                var inv = Refs.Inv;
                if (inv == null) return true;
                int fee = Tuning.Mode ? Tuning.FeeSet : Tuning.VanillaFee;
                if (fee > Tuning.VanillaFee)
                {
                    if (inv.DollarsCount < fee)
                    {
                        Main.Notify(Main.T($"ドルが足りません。参加費は ${fee:N0} です", $"Not enough dollars. The entry fee is ${fee:N0}"), true);
                        return false;
                    }
                    // ゲームが $500 を引くので、残りをここで引く
                    inv.DeleteDollars(fee - Tuning.VanillaFee);
                    Main.Log($"[start] entry fee ${fee:N0} (paid ${fee - Tuning.VanillaFee:N0} here, ${Tuning.VanillaFee} by the game), left ${inv.DollarsCount:N0}");
                }
                Tuning.BeginRun();
            }
            catch (Exception e) { Main.Log("[start] failed: " + e); }
            return true;
        }

        // ---------- 敵の数 ----------
        static void Spawn_Pre(ref int enemiesCount)
        {
            try
            {
                SpawnCalls++; SpawnAsked += enemiesCount;
                Tuning.OnSpawn();   // 新しい敵の種類の弾のダメージも（湧く前に）
                if (Tuning.Active && Tuning.Count > 1f && enemiesCount > 0)
                {
                    float want = enemiesCount * Tuning.Count;
                    int n = (int)want;
                    if (Rng.NextDouble() < want - n) n++;   // 端数は確率で
                    enemiesCount = n;
                }
                SpawnGiven += enemiesCount;
            }
            catch (Exception e) { Core.LogOnce("endl-spawn", "[spawn] failed: " + e.Message); }
        }

        // ---------- 敵の体力（受けるダメージを割る） ----------
        [ThreadStatic] static int _depth;
        static void Hit6_Pre(ref float damage) => Scale(ref damage);
        static void Hit1_Pre(ref float damage) => Scale(ref damage);
        static void Scale(ref float damage)
        {
            if (_depth++ > 0) return;
            if (!Tuning.Active || Tuning.Hp <= 1f) return;
            damage /= Tuning.Hp;
            DamageScaled++;
        }
        static void Hit_Post() { if (_depth > 0) _depth--; }
        public static void ResetDepth() => _depth = 0;   // 途中で例外が出て後処理が呼ばれなかったときのため（毎フレーム）

        // ---------- 戦利品の運 ----------
        //   武器はレアリティmod があればそちらの抽選（Link.Luck）に任せる。弾薬・回復・防具・マガジン・お金は変えない
        static bool _inLoot;
        static void Loot_Post(SpawnableLoot __instance, Il2CppSystem.Collections.Generic.List<LootDrop> __result)
        {
            if (_inLoot || !Tuning.Active || Tuning.Luck <= 1.001f || __result == null || __instance == null) return;
            _inLoot = true;
            var sw = System.Diagnostics.Stopwatch.StartNew(); LootCalls++;
            try
            {
                for (int i = 0; i < __result.Count; i++)
                {
                    var d = __result[i];
                    if (d == null) continue;
                    bool item = d.dropType == LootDrop.DropType.Item;
                    bool weapon = d.dropType == LootDrop.DropType.Weapon && !Link.RarityActive;
                    if (!item && !weapon) continue;
                    var pick = Reroll(__instance, d);
                    if (pick != null && pick.Pointer != d.Pointer) { __result[i] = pick; LootRerolls++; }
                }
            }
            catch (Exception e) { Core.LogOnce("endl-loot", "[loot] luck failed: " + e.Message); }
            finally { _inLoot = false; LootMs += sw.Elapsed.TotalMilliseconds; }
        }

        // play4（2026-12-13 ユーザー指定）：高レアが多く出るのは良いが、同じレアリティの中では偏らず「ランダム」に。
        //   1) レアリティ：本編の引き（GetSingleLoot。階が上がるほど高レアが出やすい本編の重みがそのまま入る）で候補を引き、
        //      運が高いほど高いレアリティの候補を選びやすくする → 選んだ候補の「レアリティ」だけを使う
        //   2) 物：その場所の表（この SpawnableLoot の lootDrop ＝ その場所に合う物）の中の、同じレアリティの物から等確率に 1 つ
        //      （表の中の重複・本編の重みで一部の物に偏らない）
        static readonly Dictionary<IntPtr, (int n, Dictionary<int, List<LootDrop>> tiers)> _tiers = new();
        public static void ClearTierCache() { _tiers.Clear(); _base.Clear(); LootIds.Clear(); }
        static Dictionary<int, List<LootDrop>> TiersOf(SpawnableLoot t, LootDrop.DropType type)
        {
            var list = t.lootDrop; int n = list != null ? list.Count : 0;
            if (_tiers.TryGetValue(t.Pointer, out var c) && c.n == n * 16 + (int)type) return c.tiers;
            var tiers = new Dictionary<int, List<LootDrop>>(); var seen = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                var d = list[i]; if (d == null || d.dropType != type || !seen.Add(d.ItemIndex)) continue;
                int r = RarityOf(t, d); if (!tiers.TryGetValue(r, out var l)) tiers[r] = l = new List<LootDrop>(); l.Add(d);
            }
            _tiers[t.Pointer] = (n * 16 + (int)type, tiers); return tiers;
        }
        public static int LastTier = -1;   // テスト用
        // レアリティの決め方：本編の表のレアリティの割合（その表を本編のまま引いた割合、本編の階の重みが入る）を LuckCurve で運に合わせる
        //   （2026-12-13 に弱めた 運^(0.5t) では運が最大でも低レアが多かった → 2026-12-15 ユーザー指定の割合にした）
        static readonly Dictionary<(IntPtr, int, int), float[]> _base = new();
        public static int Floor() { try { return Math.Max(1, PlayerPrefs.GetInt("currentFloor", 1)); } catch { return 1; } }
        static int GenFloor() { try { var g = SpawnableLoot.GeneratingFloor; return g.HasValue ? g.Value : -1; } catch { return -1; } }
        static float[] BaseShares(SpawnableLoot t, LootDrop.DropType type)
        {
            var key = (t.Pointer, (int)type, GenFloor());
            if (_base.TryGetValue(key, out var p)) return p;
            p = new float[5]; int n = 0;
            for (int k = 0; k < 400 && n < 160; k++) { var d = t.GetSingleLoot(); if (d == null || d.dropType != type) continue; int r = RarityOf(t, d); if (r >= 0 && r < 5) { p[r]++; n++; } }
            if (n > 0) for (int r = 0; r < 5; r++) p[r] /= n;
            _base[key] = p; return p;
        }
        public static float[] TierChances(SpawnableLoot t, LootDrop.DropType type, int floor, float luck)
        {
            var tiers = TiersOf(t, type); return LuckCurve.Apply(BaseShares(t, type), floor, luck, tiers.ContainsKey);
        }
        static LootDrop Reroll(SpawnableLoot t, LootDrop first)
        {
            var tiers = TiersOf(t, first.dropType); if (tiers.Count == 0) return first;
            var q = TierChances(t, first.dropType, Floor(), Tuning.Luck);
            float r = (float)Rng.NextDouble(); int tier = -1;
            for (int k = 0; k < 5; k++) { if (q[k] <= 0f) continue; tier = k; r -= q[k]; if (r <= 0f) break; }
            if (tier < 0 || !tiers.TryGetValue(tier, out var same) || same.Count == 0) return first;
            LastTier = tier;
            return same[Rng.Next(same.Count)];
        }

        public static int RarityOf(SpawnableLoot t, LootDrop d) => LootIds.Rarity(t, d);   // 番号（Id）で引く
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;

namespace FPEndless
{
    // 2026-12-18（ユーザーの指示）：調節の画面で、エンドレスランに出るマップを選ぶ（複数可）。選んでいないマップはそのランでは出ない
    //   階の種類は、ゲームが階を決める所（LevelElevator.SetupEndlessFloor）で、階ごとに選んだ中から抽選する
    //   出やすさの比は調節しないランと同じ（ボス部屋 10%、モールは残りの 25%、あとはゲームの 4 つに等分）。選ばれていない物を除いて割り直す
    //   ボス部屋はレアリティmod、モールはマップ追加mod が作る。その mod が無い・オフなら選択肢に出さない
    public static class Maps
    {
        public const int Office = 0, Gallery = 1, Parking = 2, Prison = 3, Mall = 4, Boss = 5, Count = 6;   // 0〜3 はゲームの forcedLocation と同じ番号
        static readonly string[] Ids = { "office", "gallery", "parking", "prison", "mall", "boss" };
        static readonly string[] GameNames = { "OFFICE", "ART GALLERY", "HIGHRISE PARKING", "REGIME PRISON" };   // ゲームの階の名前（訳もゲームの物）
        const float BossChance = 0.10f;
        public static bool Hooked;
        static readonly Random Rng = new();

        public static bool Install(HarmonyLib.Harmony h)
        {
            Hooked = SafePatcher.Patch(h, typeof(LevelElevator), "SetupEndlessFloor", null, nameof(Setup_Pre), null, typeof(Maps));
            if (!Hooked) { Main.Log("[maps] floor hook failed: map selection OFF"); return false; }
            Link.EndlessPick = Pick;
            Link.EndlessMallOff = () => Tuning.Active && !Link.InSurvival() && _run != null && !_run.Contains(Mall);
            return true;
        }

        public static string Name(int m)
        {
            if (m == Mall) return Main.T("ショッピングモール", "SHOPPING MALL");
            if (m == Boss) return Main.T("ボス部屋", "BOSS ROOM");
            try { var t = Il2CppGameLocalization.LocManager.Translate(GameNames[m]); if (!string.IsNullOrEmpty(t)) return t; } catch { }
            return GameNames[m];
        }

        static float MallChance() { try { return Link.MallChance?.Invoke() ?? -1f; } catch { return -1f; } }
        public static bool Available(int m) => m < Mall || (m == Mall ? MallChance() >= 0f : Link.BossFloorsActive);
        public static List<int> AllAvailable() => Enumerable.Range(0, Count).Where(Available).ToList();
        // 調節の画面で選べるマップ。ボス部屋は外せない（2026-12-19 ユーザー指示：「ボス部屋はフィルターできなくして」。使えるときはいつも抽選に入る）
        public static List<int> Choosable() => AllAvailable().Where(m => m != Boss).ToList();

        // 今の選択（使えるマップだけ。1 つも残らなければ全部）
        public static List<int> Selected()
        {
            var all = Choosable(); var on = all.Where(m => !Tuning.MapsOff.Contains(Ids[m])).ToList();
            if (on.Count == 0) on = all;
            if (Available(Boss)) on.Add(Boss);
            return on;
        }
        // 切り替える。最後の 1 つは外せない（false）
        public static bool Toggle(int m)
        {
            if (m == Boss) return true;
            var on = Selected(); on.Remove(Boss);
            if (!on.Remove(m)) on.Add(m);
            if (on.Count == 0) return false;
            Store(on); return true;
        }
        static void Store(List<int> on)
        {
            var all = Choosable(); on = on.Where(m => m != Boss).ToList();
            // 今使えないマップの選択は残す（ボス部屋は選べないので、前の設定の「外す」も消す）
            Tuning.SetMapsOff(Enumerable.Range(0, Count).Where(m => m != Boss && (all.Contains(m) ? !on.Contains(m) : Tuning.MapsOff.Contains(Ids[m]))).Select(m => Ids[m]).ToList());
        }
        public static void SetForTest(int[] on) => Store(on.ToList());

        // ---------- ラン ----------
        static List<int> _run;   // ランを始めたときの選択
        public static void BeginRun()
        {
            _run = Tuning.Active ? (RunForTest != null ? RunForTest.ToList() : Selected()) : null; _lastEl = null; _lastFrame = -1;
            if (_run != null) Main.Log($"[maps] this run: {string.Join(", ", _run.Select(m => Ids[m]))}");
        }
        public static void EndRun() { _run = null; _lastEl = null; _lastFrame = -1; }
        public static void SetRunForTest(int[] on) => _run = on.ToList();
        public static int[] RunForTest;   // テスト：ボス部屋だけの階など、画面では選べない組でランを始める

        static float WeightOf(int m)
        {
            float mall = MallChance(); if (mall < 0f) mall = 0f;
            return m == Boss ? BossChance : (1f - BossChance) * (m == Mall ? mall : (1f - mall) / 4f);
        }
        public static int Draw(List<int> from)
        {
            var l = from.Where(Available).ToList(); if (l.Count == 0) l = new List<int> { Office };   // 途中で作れなくなったとき
            float sum = l.Sum(WeightOf); if (sum <= 0f) return l[Rng.Next(l.Count)];
            double r = Rng.NextDouble() * sum; foreach (var m in l) { float w = WeightOf(m); if (w <= 0f) continue; if (r < w) return m; r -= w; }
            return l.Last(m => WeightOf(m) > 0f);
        }

        // この階の種類（-1 = 選択が効いていない）。同じ呼び出しの中では、どの mod が先に聞いても同じ答え
        static LevelElevator _lastEl; static int _lastFrame = -1, _last = -1;
        public static int Pick(LevelElevator el)
        {
            if (_run == null || !Tuning.Active || CoopGuard.Off || Link.InSurvival() || el == null) return -1;
            int f = UnityEngine.Time.frameCount;
            if (_lastFrame == f && _lastEl != null && _lastEl.Pointer == el.Pointer) return _last;
            _lastFrame = f; _lastEl = el; _last = Draw(_run);
            Main.Log($"[maps] next floor on '{el.name}': {Ids[_last]} (from {string.Join(", ", _run.Select(m => Ids[m]))})");
            return _last;
        }

        static void Setup_Pre(LevelElevator __instance, ref int forcedLocation)
        {
            try
            {
                int p = Pick(__instance); if (p < 0) return;
                // モール・ボス部屋はその mod が作る。作れなかったときだけここで決めた階になる（選んだ中から。無ければオフィス）
                if (p >= Mall) { var g = _run.Where(m => m < Mall).ToList(); p = g.Count > 0 ? Draw(g) : Office; }
                forcedLocation = p;
            }
            catch (Exception e) { Core.LogOnce("endl-maps", "[maps] failed: " + e); }
        }
    }
}

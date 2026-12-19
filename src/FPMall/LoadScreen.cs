using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using SnapConfig = Il2CppDungeonArchitect.Builders.Snap.SnapConfig;

namespace FPMall
{
    // 2026-12-17（ユーザーの指示）：エンドレスラン開始の待ちは、本編のロード画面を出したまま待つ。ゲージも全体の進み具合に合わせる。
    //   本編のロード画面は場面が替わると消えるので、同じ物の写しを重ねて持ち越す。場面が替わった後：
    //     部品作り（Kit.BuildSteps）を何コマにも分けて進める。その間、最初のエレベーターの Start を預かる（階の組み立ては、エレベーターで出発してから）
    //   部品作りは、起動して最初のランだけ。2 回目からは何もしない（本編のロード画面のまま）
    //   待っている間はゲーム内の時間と音を止める。写しが作れないときは何もしない（以前と同じく、開始の読み込みの中で作る）
    public static class LoadScreen
    {
        static void Log(string m) => Main.Log("[load] " + m);
        public static bool Covering { get; private set; }   // ロード画面が覆っている間
        public const double CoverBudgetMs = 100;
        public static int Holds; public static double LastSeconds, LongestFrameMs; public static bool LastFailed;
        public static readonly List<(float t, float v)> Trace = new();   // 試験用：ゲージの動き

        public static void Install(HarmonyLib.Harmony h)
        {
            if (Environment.GetEnvironmentVariable("FP_MALL_NOLOADSCREEN") == "1") return;
            bool ok = SafePatcher.Patch(h, typeof(SceneLoadingManager), "LoadSceneCore", null, nameof(Load_Pre), null, typeof(LoadScreen));
            ok &= SafePatcher.Patch(h, typeof(LevelElevator), "Start", null, nameof(Start_Pre), null, typeof(LoadScreen));
            _hooked = ok; Log(ok ? "hooks ok" : "hooks missing: the wait at the run start stays inside the game's own loading");
        }
        static bool _hooked, _pass; static LevelElevator _held, _started;

        static bool Wanted() => _hooked && !Kit.Ready && !Kit.Failed && !Covering && !CoopGuard.Off && !Link.InSurvival() && Floor.Hooked && Floor.WantedInRun && Il2CppCoop.CoopProgress.GetInt("ENDLESS_MODE", 0) == 1;
        static void Load_Pre(SceneLoadingManager __instance)
        {
            try { if (__instance == null || Main.CurrentScene != Core.HubScene || !Wanted()) return; _held = _started = null; MelonLoader.MelonCoroutines.Start(Run(__instance)); }
            catch (Exception e) { Log("not shown: " + e.Message); }
        }
        // 最初のエレベーターが階を作り始める前に止める。部品が出来たら呼び直す
        static bool Start_Pre(LevelElevator __instance)
        {
            if (_pass || !Covering) return true;
            if (Kit.Ready || _held != null || Office() == null) { _started = __instance; return true; }
            _held = __instance; return false;
        }
        static SnapConfig Office() => Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");

        sealed class Cover
        {
            public GameObject Go; public CanvasGroup Group; public Slider Bar; public AudioSource Music; public float MusicVol, Shown;
            readonly List<(Transform t, Vector3 v)> _spin = new();
            public static Cover Make(SceneLoadingManager m)
            {
                var src = m.LoadingCanvas.gameObject; var g = Object.Instantiate(src); g.name = "FPMall loading"; Object.DontDestroyOnLoad(g);
                var c = new Cover { Go = g, Group = g.GetComponent<CanvasGroup>(), Bar = g.GetComponentInChildren<Slider>(true) };
                var cv = g.GetComponent<Canvas>(); if (cv == null || c.Group == null || c.Bar == null) { Object.Destroy(g); return null; }
                cv.sortingOrder = 32000; foreach (var cg in g.GetComponentsInChildren<CanvasGroup>(true)) cg.alpha = 1f;
                // 回る印は、ゲーム内の時間を止めていても回す
                foreach (var r in g.GetComponentsInChildren<RotateObject>(true)) { r.enabled = false; c._spin.Add((r.transform, Spin(r))); }
                var ms = m.LoadingMusicSource;
                if (ms != null && ms.clip != null)
                {
                    var a = g.AddComponent<AudioSource>(); a.clip = ms.clip; a.outputAudioMixerGroup = ms.outputAudioMixerGroup; a.loop = true; a.spatialBlend = 0f; a.ignoreListenerPause = true; a.volume = 0f; c.MusicVol = Mathf.Max(0.01f, ms.volume);
                    a.Play(); try { a.time = ms.time; } catch { } c.Music = a;
                }
                return c;
            }
            static Vector3 Spin(RotateObject r) { try { var d = r.rotationAxis; return new Vector3(d.x, d.y, d.z) * r.rotationSpeed; } catch { return new Vector3(0f, 0f, -180f); } }
            // 目標まで滑らかに。戻らない
            public void Tick(float target, float dt)
            {
                Shown = Mathf.Max(Shown, Mathf.Min(target, Shown + Mathf.Max(0.02f, (target - Shown) * 8f) * dt)); Bar.value = Shown; foreach (var (t, v) in _spin) if (t != null) t.Rotate(v * Mathf.Min(dt, 0.1f));
                if (Trace.Count < 20000) Trace.Add((Time.realtimeSinceStartup, Shown));
            }
            public void Kill() { if (Go != null) Object.Destroy(Go); Go = null; }
        }

        static IEnumerator Run(SceneLoadingManager m)
        {
            Cover c = null; bool held = false; float ts = 1f; var cams = new List<(Camera, int)>(); PauseControl pc = null; bool pcWas = false; Covering = true; Trace.Clear(); LastFailed = false; LongestFrameMs = 0;
            const float wLoad = 0.35f, wKit = 0.65f; var sw = System.Diagnostics.Stopwatch.StartNew();
            void Hold() { if (held) return; held = true; Holds++; ts = Time.timeScale > 0f ? Time.timeScale : 1f; Time.timeScale = 0f; AudioListener.pause = true; pc = Object.FindObjectOfType<PauseControl>(); if (pc != null) { pcWas = pc.pauseOpened; pc.pauseOpened = true; } foreach (var cam in Camera.allCameras) if (cam != null && cam.cullingMask != 0) { cams.Add((cam, cam.cullingMask)); cam.cullingMask = 0; } }   // 覆われている画面の裏は描かない
            void Release() { if (!held) return; held = false; Time.timeScale = ts; AudioListener.pause = false; if (pc != null) pc.pauseOpened = pcWas; pc = null; foreach (var (cam, mask) in cams) if (cam != null) cam.cullingMask = mask; cams.Clear(); }
            float Dt() { float d = Time.unscaledDeltaTime; LongestFrameMs = Math.Max(LongestFrameMs, held ? d * 1000.0 : 0.0); return d; }
            try
            {
                // 本編のロード画面が出切るまで待ってから、同じ見た目の写しを重ねる
                float t0 = Time.realtimeSinceStartup;
                while (m != null && Main.CurrentScene == Core.HubScene && m.LoadingCanvas.alpha < 0.99f) { if (Time.realtimeSinceStartup - t0 > 60f) yield break; yield return null; }
                if (m == null || Main.CurrentScene != Core.HubScene) yield break;
                c = Cover.Make(m); if (c == null) { Log("the game's loading screen could not be copied"); yield break; }
                float musicFrom = c.MusicVol;
                while (Main.CurrentScene == Core.HubScene)
                {
                    if (m != null) { c.Tick(wLoad * m.progress.value, Dt()); if (c.Music != null && m.LoadingMusicSource != null) c.Music.volume = Mathf.Max(0f, musicFrom - m.LoadingMusicSource.volume); }
                    if (Time.realtimeSinceStartup - t0 > 180f) yield break; yield return null;
                }
                if (c.Music != null) c.Music.volume = musicFrom;
                for (float t1 = Time.realtimeSinceStartup; _held == null && _started == null && Time.realtimeSinceStartup - t1 < 3f;) { c.Tick(wLoad, Dt()); yield return null; }
                if (_held != null)
                {
                    Hold(); var office = Office(); Slice.Runner run = null; bool fail = office == null; if (!fail) run = new Slice.Runner(Kit.BuildSteps(office));
                    while (!fail && _held != null)
                    {
                        bool end = false; try { end = run.Step(CoverBudgetMs); } catch (Exception e) { Log("the parts could not be built: " + e); fail = true; Lib.FlushLater(); }
                        Time.timeScale = 0f; c.Tick(wLoad + wKit * Kit.Progress, Dt()); if (end) break; yield return null;
                    }
                    if (fail || !Kit.Ready) { Kit.Failed = LastFailed = true; }
                    Log($"parts built behind the loading screen in {sw.Elapsed.TotalSeconds:0.0} s since the start: {run?.Report(6)}");
                    Release(); var el = _held; if (el != null) { _pass = true; try { el.Start(); } catch (Exception e) { Log("handing over to the elevator: " + e); } finally { _pass = false; } }
                }
                LastSeconds = sw.Elapsed.TotalSeconds; Log($"ready after {LastSeconds:0.0} s (longest frame while waiting {LongestFrameMs:0} ms), gauge was at {c.Shown:0.00}");
                for (float t1 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t1 < 0.25f;) { c.Shown = Mathf.Max(c.Shown, Mathf.Lerp(c.Shown, 1f, (Time.realtimeSinceStartup - t1) / 0.2f)); c.Tick(1f, Dt()); yield return null; }
                c.Shown = 1f; c.Tick(1f, 0f); Covering = false;
                for (float t1 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t1 < 0.4f;) { float k = (Time.realtimeSinceStartup - t1) / 0.4f; c.Group.alpha = 1f - k; if (c.Music != null) c.Music.volume = musicFrom * (1f - k); yield return null; }
            }
            finally
            {
                Covering = false; Release(); try { c?.Kill(); } catch { }
                // 預かったまま終わらせない
                if (_held != null && !Kit.Ready && !Kit.Failed) { Kit.Failed = true; _pass = true; try { _held.Start(); } catch { } finally { _pass = false; } }
                _held = _started = null;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using FPSController = Il2CppDemo.Scripts.Runtime.Character.FPSController;
using FPSCameraController = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Camera.FPSCameraController;
using FPSPlayablesController = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController;

namespace FPModOption
{
    // リロード速度を変える仕組み（倍率は各 Mod が決める。どれも無ければバニラの速さ）。
    //   ゲームはリロード開始時に「アニメーションの長さ × 係数」秒後に OnActionEnded を呼ぶよう予約する。
    //   その予約を取り消して速さに合わせて予約し直し、武器と腕のアニメーションの再生速度も合わせる。
    //   係数は OnReload の本体から探す（SafePatcher.CodeFloats）。はっきり決まらないときはリロード速度を変えない
    public static class ReloadSpeed
    {
        static float _factor = -1f;              // -1 = まだ読んでいない、0 = 使えない

        static DemoWeapon _active;               // 速さを変えてリロード中の武器
        static AnimationClip _activeClip;        // 速さを変えた腕のアニメーション

        // FPRarity（ハンドガンのロール ±10% × 熟練度）がかける倍率
        public static Func<DemoWeapon, float> BaseMult;
        // FPCustom（アタッチメント）がかける倍率。ハンドガン以外にも効く
        public static Func<DemoWeapon, float> ExtraMult;
        // FPNewWeapon（銃そのものの速さ。STN は速い）
        public static Func<DemoWeapon, float> GunMult;

        public static void Install(HarmonyLib.Harmony h)
        {
            // 失敗してもリロードがバニラの速さになるだけ
            void P(string m, string pre, string post)
            {
                if (!SafePatcher.Patch(h, typeof(DemoWeapon), m, null, pre, post, typeof(ReloadSpeed))) GameVersion.AddDegraded("リロード速度");
            }
            P("OnReload", nameof(OnReload_Pre), nameof(OnReload_Post));
            P("OnActionEnded", null, nameof(ActionEnded_Post));
            P("OnUnEquip", nameof(UnEquip_Pre), null);
            // 本体の定数は起動時に読んでおく（初めてのリロードで読むと一瞬止まる）
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _ = Factor; ReloadSound.Volume();
            Core.Log($"[reload] constants read in {sw.Elapsed.TotalMilliseconds:0.0} ms");
        }

        static void Safe(Action a) { try { a(); } catch (Exception e) { Core.Log("[reload] ERROR " + e); } }
        static void OnReload_Pre(DemoWeapon __instance) => Safe(() => Before(__instance));
        static void OnReload_Post(DemoWeapon __instance, bool __result) => Safe(() => After(__instance, __result));
        static void ActionEnded_Post(DemoWeapon __instance) => Safe(() => End(__instance, actionEnded: true));
        static void UnEquip_Pre(DemoWeapon __instance) => Safe(() => End(__instance));

        public static float Factor
        {
            get
            {
                if (_factor >= 0f) return _factor;
                _factor = 0f;
                try
                {
                    // OnReload の中で掛け算に使う小数はこの係数 1 つだけ。関数の本体から探すので、ゲームが更新されても場所を直さなくてよい
                    var l = SafePatcher.CodeFloats(typeof(DemoWeapon), "OnReload", 0x59).Where(v => v > 0.2f && v < 2f).Distinct().ToList();
                    if (l.Count == 1) _factor = l[0];
                    Core.Log($"[reload] delay factor [{string.Join(", ", l.Select(v => v.ToString("0.###")))}] ({(_factor > 0f ? "ok" : "not clear: reload speed stays vanilla")})");
                    if (_factor <= 0f) GameVersion.AddDegraded("リロード速度");
                }
                catch (Exception e) { Core.Log("[reload] factor read failed: " + e.Message); }
                return _factor;
            }
        }

        // OnReload の前：空のマガジンからのリロードか（ゲームは別のアニメーションを使う）
        static bool _empty;
        static readonly Dictionary<IntPtr, (Vector3 pos, Quaternion rot)> _before = new();
        public static void Before(DemoWeapon w)
        {
            _rest = null;
            _empty = w?.SelectedMag != null && w.SelectedMag.AmmoCount <= 0;
            // ゲームは OnReload の中で武器の形をいったん最初に戻す。留める部品がその前にあった位置を覚えておく
            _before.Clear();
            if (_empty || w == null || Factor <= 0f || Tactical == null || w._weaponAnimator == null) return;
            var p = Tactical(w);
            if (p == null || !p.EaseHold || p.Hold == null) return;
            foreach (var t in w._weaponAnimator.GetComponentsInChildren<Transform>(true))
                if (Array.IndexOf(p.Hold, t.name) >= 0) _before[t.Pointer] = (t.localPosition, t.localRotation);
        }

        public static void After(DemoWeapon w, bool started)
        {
            if (!started || w == null) return;
            StartedAt = Time.time; CurrentSpeed = 1f;
            _rest = w; _restEnd = -1f;
            float m = 1f;
            try { m *= BaseMult?.Invoke(w) ?? 1f; } catch { }
            try { m *= ExtraMult?.Invoke(w) ?? 1f; } catch { }
            try { m *= GunMult?.Invoke(w) ?? 1f; } catch { }
            if (Factor <= 0f) return;
            CamStart(w, m);
            EndRun();
            // 弾が残っているマガジンからのリロード：後半（薬室に弾を送る動作）を省く形が決まっている武器か（FPCustom）
            TacticalPlan plan = null;
            if (!_empty) try { plan = Tactical?.Invoke(w); } catch (Exception e) { Core.Log("[reload] tactical: " + e.Message); }
            if (plan != null && StartTactical(w, plan, m)) return;
            if (MathF.Abs(m - 1f) < 0.005f) return;
            // 終わりの時間は空のマガジンからでも通常のリロードの長さで決まる（ゲームの作り）。腕の動きは実際に流れている方
            var length = w.reloadClip?.clip;
            var played = _empty && Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset.IsValid(w.reloadEmptyClip) ? w.reloadEmptyClip.clip : length;
            if (length == null) return;
            // ボルト操作の武器と「最後まで待つ」武器は、流れているアニメーションの長さ ÷ 再生の速さ（build 27479962 から）
            var asset = played == length ? w.reloadClip : w.reloadEmptyClip;
            float full = played.length / MathF.Max(0.01f, asset.blendTime.rateScale);
            bool both = w.doubleBarrelSalvo && w._internalReloadMagazine != null;   // 二連銃：途中で 2 発入れ、終わりは別の予約
            float vanilla = both || w.boltAction || w.waitForFullReload ? full : length.length * Factor;
            float delay = vanilla / m;
            if (both)
            {
                w.CancelInvoke("InsertBothShells"); w.CancelInvoke("FinishInternalReload");
                w.Invoke("InsertBothShells", delay * Mathf.Clamp(w.shellInsertionNormalizedTime, 0.05f, 0.95f));
                w.Invoke("FinishInternalReload", delay);
            }
            else { w.CancelInvoke("OnActionEnded"); w.Invoke("OnActionEnded", delay); }
            _active = w;
            _activeClip = played;
            SetAnimSpeed(w, played, m);
            // リロードの音は高さを変えずに、中の音の時刻を詰めて動きと合わせる
            try { ReloadSound.Start(w, m, played != length); }
            catch (Exception e) { Core.Log("[reload] audio: " + e.Message); }
            LastForTest = (vanilla, delay, m); CurrentSpeed = m;
            Core.Log($"[reload] {w.name} {(_empty ? "empty " : "")}reload x{m:0.00}: {vanilla:0.00}s -> {delay:0.00}s");
        }

        // リロードが終わった・武器を持ち替えた：速さを元に戻す
        public static void End(DemoWeapon w, bool actionEnded = false)
        {
            if (actionEnded) { EndedAt = Time.time; if (_rest != null && w != null && _rest.Pointer == w.Pointer && _restEnd < 0f) _restEnd = Time.time; }
            else _rest = null;
            // 途中で武器をしまった等：残りの区切りの処理はしない。普通に終わったときは、戻る動きの続きだけ最後まで見る
            if (_run != null && w != null && _run.W.Pointer == w.Pointer && (!actionEnded || !_run.CutDone)) EndRun();
            if (_active == null || w == null || _active.Pointer != w.Pointer) return;
            SetAnimSpeed(w, _activeClip, 1f);
            _active = null;
            _activeClip = null;
        }

        // 武器のアニメーションと、腕のアニメーション（リロードの動き）の再生速度
        static void SetAnimSpeed(DemoWeapon w, AnimationClip clip, float speed)
        {
            try { if (w._weaponAnimator != null) w._weaponAnimator.speed = speed; }
            catch (Exception e) { Core.Log("[reload] weapon animator: " + e.Message); }
            try
            {
                var pc = w._playablesController?.TryCast<FPSPlayablesController>();
                if (pc == null) return;
                int n = SetMixer(pc._slotMixer, clip, speed) + SetMixer(pc._overrideMixer, clip, speed);
                if (clip != null && n == 0 && speed != 1f) Core.Log("[reload] arm animation not found");
            }
            catch (Exception e) { Core.Log("[reload] arm animation: " + e.Message); }
        }

        static int SetMixer(Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimatorMixer mixer, AnimationClip clip, float speed, bool lastOnly = false, bool old = false)
        {
            var list = mixer?._playables;
            if (list == null) return 0;
            int n = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var p = list[i].playable;
                var h = p.GetHandle();
                if (!h.IsValid()) continue;
                // 速さを変える・戻すのはリロードの動きだけ
                if (clip == null || p.GetAnimationClip()?.Pointer != clip.Pointer) continue;
                n++;
                if (old && n == 1) continue;   // いま再生中の物（一番後ろ）はそのまま
                h.SetSpeed(speed);
                if (lastOnly) break;
            }
            return n;
        }

        // ---- 弾が残っているときのリロード：マガジンを入れた所で切り上げて、構えに戻す ----
        //   時刻はどれもリロードの動き（腕のアニメーション）の中の秒。速さの倍率で割った時刻に実行する
        public sealed class TacticalPlan
        {
            public float Start;          // ここから始める（最初にボルトを引く武器だけ 0 より後）
            public float Cut;            // マガジンが入った所。ここから構えに戻し始める
            public float Tail;           // 0 より後なら、薬室に弾を送る動作を飛ばして、動きの終わり（手を戻して構え直す所）のここへつなぐ。0 なら構えの姿勢へ直接戻す
            public float Blend = 0.3f;   // つなぐ・戻すのにかける時間
            public float Done;           // リロードの終わり（撃てるようになる）
            public float SoundEnd;       // これより後に始まる音は鳴らさない
            public string[] Hold;        // 動かさない部品（ボルト・コッキングハンドル・スライド）の名前
            public bool Still;           // （Tail のある武器）つなぐ間、元の動きを Cut の所で止める（止めないと、消えていく元の動きの続き＝ボルトを叩くときの傾きが混ざって見える）
            public bool EaseHold;        // 始める前の位置から留める位置へなめらかに動かす（リロードの後の位置が違う武器）
        }
        public static Func<DemoWeapon, TacticalPlan> Tactical;
        public static Action<DemoWeapon, TacticalPlan> OnReturn;   // マガジンを入れて戻り始めたとき

        sealed class Run
        {
            public DemoWeapon W; public TacticalPlan P; public float CutAt, EndAt; public bool CutDone, Silence; public float Length, Speed;
            public float T0 = Time.time;
            public AnimationCurve Curve; public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Keyframe> Keys;
            // 留める部品：リロードの動きの最後（閉じた形）の位置と、始める前の位置
            public readonly List<(Transform t, Vector3 pos, Quaternion rot, Vector3 from, Quaternion fromRot)> Hold = new();
        }
        static Run _run;
        static void EndRun() { var r = _run; _run = null; if (r != null) FreeHand(r); }

        // 構えへ直接戻す武器：左手をグリップに付ける強さは、リロードの動きに付いた曲線で決まる。止めた瞬間に曲線の最後の値（付ける）へ飛ぶので、
        //   戻す間だけ曲線を「離す」のままにして、戻す重みと一緒になめらかに付くようにする（終わったら必ず元の曲線に戻す）
        const string HandCurve = "MaskAttachHand";
        static void HoldHand(Run r)
        {
            var list = r.W.reloadClip?.curves;
            for (int i = 0; list != null && i < list.Count; i++)
            {
                var c = list[i];
                if (c.name != HandCurve || c.curve == null) continue;
                r.Curve = c.curve; r.Keys = c.curve.keys;
                c.curve.keys = new Keyframe[] { new(0f, 1f), new(1f, 1f) };
                return;
            }
        }
        static void FreeHand(Run r)
        {
            if (r.Curve == null) return;
            try { r.Curve.keys = r.Keys; } catch (Exception e) { Core.Log("[reload] hand curve: " + e.Message); }
            r.Curve = null;
        }
        static readonly int ReloadState = Animator.StringToHash("Reload");
        public static bool TacticalRunning => _run != null;
        public static float CurrentSpeed = 1f;   // いまのリロードの速さ（新武器mod の AR75 が手の動きを合わせる）

        static bool StartTactical(DemoWeapon w, TacticalPlan p, float m)
        {
            var an = w._weaponAnimator;
            var pc = w._playablesController?.TryCast<FPSPlayablesController>();
            var clip = w.reloadClip?.clip;
            if (an == null || pc == null || clip == null) return false;
            var run = new Run { W = w, P = p, CutAt = Time.time + (p.Cut - p.Start) / m, EndAt = Time.time + (p.Cut + (p.Tail > 0f ? Mathf.Max(p.Blend, clip.length - p.Tail) : p.Blend) - p.Start) / m + 0.05f, Speed = m };
            // 留める部品の、いまの位置と、リロードの動きの最後の位置（ボルト・スライドが閉じた形。始まりは開いたままの武器がある）
            var held = new List<(Transform t, Vector3 pos, Quaternion rot)>();
            if (p.Hold != null)
                foreach (var t in an.GetComponentsInChildren<Transform>(true))
                    if (Array.IndexOf(p.Hold, t.name) >= 0)
                        held.Add(_before.TryGetValue(t.Pointer, out var b) ? (t, b.pos, b.rot) : (t, t.localPosition, t.localRotation));
            an.Play(ReloadState, 0, 0.9999f); an.Update(0f);
            foreach (var (t, pos, rot) in held) run.Hold.Add((t, t.localPosition, t.localRotation, pos, rot));
            run.Length = an.GetCurrentAnimatorStateInfo(0).length;
            an.Play(ReloadState, 0, run.Length > 0f ? p.Start / run.Length : 0f); an.Update(0f);
            // 腕の動きを途中から：構えからのなめらかな入り方はゲームの再生の処理に任せる
            if (p.Start > 0f) w._playablesController.PlayAnimation(w.reloadClip, p.Start);
            float vanilla = p.Done - p.Start, delay = vanilla / m;
            w.CancelInvoke("OnActionEnded"); w.Invoke("OnActionEnded", delay);
            _active = w; _activeClip = clip; _run = run;
            SetAnimSpeed(w, clip, m);
            run.Silence = !SoundWindow(w, m, p);
            LastForTest = (vanilla, delay, m); CurrentSpeed = m;
            Core.Log($"[reload] {w.name} reload with rounds left x{m:0.00}: {vanilla:0.00}s -> {delay:0.00}s (cut {p.Start:0.00}-{p.Cut:0.00}, hold {run.Hold.Count})");
            return true;
        }

        static bool SoundWindow(DemoWeapon w, float m, TacticalPlan p)
        {
            try { return ReloadSound.Start(w, m, false, p.Start, p.SoundEnd); }
            catch (Exception e) { Core.Log("[reload] audio: " + e.Message); return false; }
        }

        // ---- リロードが終わった直後に構えたとき：残っているリロードのカメラの揺れを、なめらかに止める（2026-12-30 ユーザー指摘） ----
        //   カメラの揺れ（FPSCameraAnimation）はリロードの速さに関係なく元の速さで流れ、「終わった」後も残る（速くしたリロードほど長い）。
        //   その間に構えると、画面がサイトから 4〜7 度ずれたまま止まって見える
        public static Func<DemoWeapon, bool> SteadyFor;   // 止める武器か（FPCustom）。無ければゲームのまま
        const float SteadyBlend = 0.2f;
        static DemoWeapon _rest; static float _restEnd = -1f;
        static void Steady()
        {
            if (_rest == null || _restEnd < 0f || _run != null) return;
            var w = _rest;
            if (!w.isActiveAndEnabled || Time.time - _restEnd > 3f) { _rest = null; return; }
            var fps = w.GetComponentInParent<FPSController>();
            if (fps == null || fps._aimState != Il2CppDemo.Scripts.Runtime.Character.FPSAimState.Aiming) return;
            _rest = null;
            if (!(SteadyFor?.Invoke(w) ?? false)) return;
            var c = w._fpsCameraController;
            if (c == null || c._isStoppingCameraAnimation || c._animationPlayback >= c._animationLength) return;
            Core.Log($"[reload] {w.name} aimed right after the reload: camera motion {c._animationPlayback:0.00}/{c._animationLength:0.00}s stopped");
            c.StopCameraAnimation(SteadyBlend);
        }

        // ---- リロードのカメラの揺れも、リロードと同じ速さで進める（2026-12-31 ユーザー指摘「画面揺れだけ、速くなった分残っている」） ----
        //   ゲームは再生位置（_animationPlayback）を 1 秒に 1 ずつ進めるだけなので、残りの (倍率 - 1) の分を足す。揺れの大きさは変えない
        static FPSCameraController _cam; static IntPtr _camAsset; static float _camSpeed = 1f;
        public static bool CamOffForTest;
        static void CamStart(DemoWeapon w, float m)
        {
            _cam = null; if (MathF.Abs(m - 1f) < 0.005f || CamOffForTest) return;
            var c = w._fpsCameraController; if (c == null || c._cameraAnimationAsset == null || c._animationPlayback > 0.05f) return;   // このリロードで始まった揺れだけ
            _cam = c; _camAsset = c._cameraAnimationAsset.Pointer; _camSpeed = m;
        }
        static void CamTick()
        {
            if (_cam == null) return;
            // 別の揺れに替わった・終わった・止めている途中：何もしない
            if (_cam._cameraAnimationAsset == null || _cam._cameraAnimationAsset.Pointer != _camAsset || _cam._isStoppingCameraAnimation || _cam._animationPlayback >= _cam._animationLength) { _cam = null; return; }
            _cam._animationPlayback = Mathf.Clamp(_cam._animationPlayback + (_camSpeed - 1f) * Time.deltaTime, 0f, _cam._animationLength);
        }

        // 毎フレーム：マガジンが入った時刻になったら、腕も武器も構えの形へなめらかに戻す
        public static void Tick()
        {
            Safe(CamTick);
            Safe(Steady);
            var r = _run;
            if (r == null) return;
            if (r.W == null || !r.W.isActiveAndEnabled) { EndRun(); return; }
            if (!r.CutDone && Time.time >= r.CutAt)
            {
                r.CutDone = true;
                Return(r);
                try { OnReturn?.Invoke(r.W, r.P); } catch (Exception e) { Core.LogOnce("reloadret", "[reload] return: " + e.Message); }
                try { r.W.GetComponentInParent<FPSController>()?.GetComponentInChildren<FPSCameraController>()?.StopCameraAnimation(Mathf.Max(0.4f, r.P.Blend) / (CamOffForTest ? 1f : Mathf.Max(1f, r.Speed))); }   // 速いリロードでは止める時間も短く
                catch (Exception e) { Core.LogOnce("reloadcam", "[reload] camera: " + e.Message); }
                if (r.Silence) r.W.ReloadAudio?.Stop();   // 音を作り直せなかったときだけ、元の音をここで止める
            }
            // 消えていく元の動きだけを短い間（0.1 秒）で止める。腕が戻り切るまで毎フレーム（途中の OnActionEnded が速さを 1 に戻すため）。
            //   Tail の無い武器では使えない：ゲームは再生中の動きの時刻で構えへ戻す割合を決めるので、止めると傾いたまま戻らない（2026-12-23 測定）
            if (r.CutDone && r.P.Still && r.P.Tail > 0f && !NoStillForTest)
                try { var pc = r.W._playablesController?.TryCast<FPSPlayablesController>(); if (pc != null) { float k = Mathf.Clamp01(1f - (Time.time - r.CutAt) * r.Speed / 0.1f); SetMixer(pc._slotMixer, r.W.reloadClip.clip, r.Speed * k, old: true); SetMixer(pc._overrideMixer, r.W.reloadClip.clip, r.Speed * k, old: true); } }
                catch (Exception e) { Core.LogOnce("reloadstill", "[reload] still: " + e.Message); }
            if (r.CutDone && Time.time >= r.EndAt) { EndRun(); return; }
            // 戻る途中で撃った等：ボルト・スライドはその動きに任せる
            if (r.CutDone && Time.time > r.CutAt + 0.05f)
            {
                var an = r.W._weaponAnimator;
                if (an.GetCurrentAnimatorStateInfo(0).shortNameHash != ReloadState || an.IsInTransition(0) && an.GetNextAnimatorStateInfo(0).shortNameHash != ReloadState) EndRun();
            }
        }

        // マガジンを入れた後：リロードの動きの終わりの部分につなぐ（無ければ構えの姿勢へ戻す）
        static void Return(Run r)
        {
            var w = r.W; var p = r.P; var asset = w.reloadClip;
            var pc = w._playablesController.TryCast<FPSPlayablesController>();
            if (p.Tail > 0f && pc != null && asset != null)
            {
                var keep = asset.blendTime; var bt = keep; bt.blendInTime = p.Blend;
                bool ok;
                try { asset.blendTime = bt; ok = w._playablesController.PlayAnimation(asset, p.Tail); }
                finally { asset.blendTime = keep; }
                if (ok)
                {
                    SetMixer(pc._slotMixer, asset.clip, r.Speed, true); SetMixer(pc._overrideMixer, asset.clip, r.Speed, true);
                    w._weaponAnimator.CrossFadeInFixedTime(ReloadState, p.Blend, 0, p.Tail);
                    return;
                }
            }
            HoldHand(r);
            w._playablesController.StopAnimation(p.Blend);
            w._weaponAnimator.CrossFadeInFixedTime(ReloadState, p.Blend, 0, r.Length * 0.9999f);   // リロードの動きの最後の形へ（終わった後の銃の状態はバニラと同じ）
        }

        // アニメーションの後：ボルトなどの部品を閉じた位置に留める
        public static void LateTick()
        {
            if (_run == null) return;
            float k = _run.P.EaseHold ? Mathf.Clamp01((Time.time - _run.T0) / 0.15f) : 1f;
            foreach (var (t, pos, rot, from, fromRot) in _run.Hold)
                if (t != null) { t.localPosition = k < 1f ? Vector3.Lerp(from, pos, k) : pos; t.localRotation = k < 1f ? Quaternion.Slerp(fromRot, rot, k) : rot; }
        }

        public static (float vanilla, float delay, float speed) LastForTest;
        public static bool NoStillForTest;
        public static float StartedAt = -1f, EndedAt = -1f;   // テスト用：最後のリロードの開始と、OnActionEnded の時刻
    }
}

using System;
using FPModOption;
using HarmonyLib;
using UnityEngine;
using CamCtl = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Camera.FPSCameraController;
using ShakeSet = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Camera.FPSCameraShake;
using RecoilAnim = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Recoil.RecoilAnimation;

namespace FPCustom
{
    // ハンドガンを構えて連射したとき、サイトを画面の中心へ戻す（2026-12-30 ユーザー指摘）。
    //   ゲームの跳ね上がりの動き（RecoilAnimation）は 1 発で 20〜30 度跳ねて戻るが、戻り切る前に次を撃つと残りが重なり、
    //   サイトが中心より数度上に浮いたまま撃ち続ける（弾と画面の反動はカメラの中心に従うので、サイトだけ合わない）。
    //   → 跳ねの山（撃って 0.03〜0.045 秒）はそのまま、戻りを次の弾の間隔（銃の連射速度、0.075〜0.11 秒）までに終わらせる。
    //     前の弾の残りは次の弾の跳ねから差し引く（重ならない）。
    //   画面の反動（RecoilPattern）・弾の飛び方・腰だめは変えない。プレイヤーの構え中のハンドガンだけ
    public static class SightReturn
    {
        public static bool On = Environment.GetEnvironmentVariable("FP_NO_SIGHTRETURN") != "1";
        const float Hold = 0.045f, Carry = 0.015f;   // 跳ねをそのまま見せる時間・前の弾の動きから滑らかにつなぐ時間
        static IntPtr _of; static float _shotTime = -1f, _lastShot = -10f, _back = 0.11f; static Vector3 _baseRot, _baseLoc, _rawRot, _rawLoc, _outRot, _outLoc, _fromRot, _fromLoc;
        public static float LastShot => _lastShot;
        static void Clear() { _shotTime = -1f; _baseRot = _baseLoc = _rawRot = _rawLoc = _outRot = _outLoc = _fromRot = _fromLoc = Vector3.zero; }

        public static void Install(HarmonyLib.Harmony h)
        {
            if (!FPModOption.SafePatcher.Raw(h, AccessTools.Method(typeof(RecoilAnim), "Play"), CoopGuard.Hm(typeof(SightReturn), nameof(Play_Pre)), null, "FPCustom", "RecoilAnim.Play")) return;
            if (!FPModOption.SafePatcher.Raw(h, AccessTools.Method(typeof(RecoilAnim), "Update"), null, CoopGuard.Hm(typeof(SightReturn), nameof(Update_Post)), "FPCustom", "RecoilAnim.Update")) return;
            if (!FPModOption.SafePatcher.Raw(h, AccessTools.Method(typeof(CamCtl), "PlayCameraShake"), null, CoopGuard.Hm(typeof(SightReturn), nameof(Shake_Post)), "FPCustom", "CamCtl.PlayCameraShake")) return;
        }

        static bool Mine(RecoilAnim a)
        {
            var dw = Weapons.Active();
            return dw != null && dw._recoilAnimation != null && dw._recoilAnimation.Pointer == a.Pointer && Catalog.IsPistol(Weapons.IdOf(dw));
        }
        static void Play_Pre(RecoilAnim __instance)
        {
            try
            {
                if (!On || !Mine(__instance)) return;
                if (_of != __instance.Pointer) { _of = __instance.Pointer; Clear(); }
                _baseRot = _rawRot; _baseLoc = _rawLoc; _fromRot = _outRot; _fromLoc = _outLoc;   // 撃つ瞬間の残り（間が空いて戻り切っていれば 0）
                _shotTime = _lastShot = Time.time; _back = Mathf.Clamp(60f / Mathf.Max(1f, Weapons.Active().fireRate), 0.075f, 0.11f);
            }
            catch (Exception e) { Core.LogOnce("sightret", "[sightret] play failed: " + e.Message); }
        }
        static void Update_Post(RecoilAnim __instance)
        {
            try
            {
                if (!On || _shotTime < 0f || __instance.Pointer != _of) return;
                if (!Mine(__instance)) { Clear(); return; }
                var r = __instance.OutRot; var l = __instance.OutLoc; _rawRot = r; _rawLoc = l;
                float dt = Time.time - _shotTime;
                if (dt > 1f) { Clear(); return; }
                if (!__instance.isAiming) { _outRot = r; _outLoc = l; return; }
                float keep = 1f - Mathf.SmoothStep(0f, 1f, (dt - Hold * _back / 0.11f) / (_back - Hold * _back / 0.11f)), from = Mathf.Exp(-dt / Carry);
                _outRot = (r - Within(_baseRot, r)) * keep + _fromRot * from; _outLoc = (l - Within(_baseLoc, l)) * keep + _fromLoc * from;
                __instance.OutRot = _outRot; __instance.OutLoc = _outLoc;
            }
            catch (Exception e) { Core.LogOnce("sightret", "[sightret] update failed: " + e.Message); }
        }
        // ---------- 撃ったときの画面の揺れ（FPSCameraShake）の上下を、カメラだけでなく視線全体で動かす ----------
        //   ゲームの揺れはカメラだけを回すので、連射で重なると（F-57 で 1.5 度）画面だけ上がってサイトが下に残る。
        //   → 同じ曲線・同じ大きさの上下を視線（_playerInput.y）へ足す。画面の動きと弾の向きは同じまま、銃も一緒に動く。揺れは必ず 0 へ戻るので視線も元へ戻る
        static CamCtl _ctl; static ShakeSet _shake; static float _target, _x;
        static void Shake_Post(CamCtl __instance, ShakeSet newShake)
        {
            try
            {
                var dw = Weapons.Active(); if (dw == null || dw._fpsCameraController == null || dw._fpsCameraController.Pointer != __instance.Pointer) return;
                var ra = dw._recoilAnimation; _target = 0f;
                if (!On || newShake == null || ra == null || !ra.isAiming || !Mine(ra)) return;
                var v = __instance._cameraShakeTarget; _target = v.x; v.x = 0f; __instance._cameraShakeTarget = v;
                _ctl = __instance; _shake = newShake;
            }
            catch (Exception e) { Core.LogOnce("sightshake", "[sightret] shake failed: " + e.Message); }
        }
        public static void Tick()
        {
            if (_ctl == null) { _x = _target = 0f; return; }
            try
            {
                var fps = Refs.Fps; float dt = Time.deltaTime; if (fps == null || _shake == null || dt <= 0f) return;
                float want = _target == 0f ? 0f : _shake.shakeCurve.GetValue(_ctl._cameraShakePlayback).x * _target;
                float k = _shake.smoothSpeed > 0f ? 1f - Mathf.Exp(-_shake.smoothSpeed * dt) : 1f, x = Mathf.Lerp(_x, want, k);
                bool end = Mathf.Abs(x) < 0.001f && Time.time - _lastShot > 1f; if (end) x = 0f;
                var pi = fps._playerInput; pi.y += x - _x; fps._playerInput = pi; _x = x;   // 揺れの x も視線の y も上が負
                if (end) { _ctl = null; _shake = null; }
            }
            catch (Exception e) { _ctl = null; Core.LogOnce("sightshake2", "[sightret] shake tick failed: " + e.Message); }
        }
        static Vector3 Within(Vector3 d, Vector3 v) => new(One(d.x, v.x), One(d.y, v.y), One(d.z, v.z));
        static float One(float d, float v) => v >= 0f ? Mathf.Clamp(d, 0f, v) : Mathf.Clamp(d, v, 0f);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPCustom
{
    // 測って計算した取り付けの補正（docs/attach_fix.md）。値は tools/attachment_audit.py fix が FitTable.g.cs に書く（手で直さない）。
    //   Part ：部品の原点をずらす量（Canon、m）。ストック・グリップ・マズル・レーザー
    //   Sight：サイトの左右（x）・上下（y）をずらす量（Canon、m）。照準点も一緒に動く
    //   Aim  ：構えたときにゲームのカメラが照準点からずれる量（Canon、m。修正前の測定 attads の CAMOFF、武器とサイトごと。前後は 0）。照準点をその分だけ逆へ置く
    //   FP_ATTFIX=0 で全部止める（修正前の測定用）
    public static partial class FitTable
    {
        public static bool ForceOff;   // テスト用（attfinal の修正前の測定）
        public static bool On => !ForceOff && Environment.GetEnvironmentVariable("FP_ATTFIX") != "0";
        public static Vector3 Part(int id, string att) => On && att != null && PartData.TryGetValue((id, att), out var v) ? v : Vector3.zero;
        // サイトを直さない武器（ユーザー 2026-12-19「m16 と tactical と ER のサイトの修正は無しにして」）：左右・構えの照準点・爪の埋め込みをしない
        public static readonly HashSet<int> NoSightFix = new() { 10, 21, 36 };
        public static Vector2 Sight(int id, string att) => On && !NoSightFix.Contains(id) && att != null && SightData.TryGetValue((id, att), out var v) ? v : Vector2.zero;
        public static Vector3 Aim(int id, string att) => On && !NoSightFix.Contains(id) && att != null && AimData.TryGetValue((id, att), out var v) ? v : Vector3.zero;

        // 付けた部品を動かす（武器の根元 root の座標で。骨の子でも同じ量だけ動く）
        public static void Nudge(Transform root, GameObject g, int id, string att)
        {
            if (g == null || root == null) return;
            var off = Part(id, att);
            if (off == Vector3.zero) return;
            g.transform.position += root.TransformVector(Mount.Frame(id) * off);
        }
    }
}

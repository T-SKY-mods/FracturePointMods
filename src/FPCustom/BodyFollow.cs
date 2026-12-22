using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPCustom
{
    // 本体が武器の中の骨（Transform）ごと動く武器：付けた部品を毎フレーム、その骨の動きに合わせる（2026-12-20 ユーザー指摘：
    //   PD-90 のリロードで本体が傾くと、サイト・銃口の部品・レーザーがその場に残って浮いた）。
    //   部品の親は武器の根元のまま（ほかの処理は root.Find("FPC_…") で部品を探すので変えない）。
    //   骨に対する部品の位置は、動いていないプレハブ（休みの姿勢）で計算する（付けた瞬間が動きの途中でもずれない）
    public static class BodyFollow
    {
        // 武器 id → 本体を動かす骨（武器の根元からの道筋）
        public static readonly Dictionary<int, string> Bones = new()
        {
            [34] = "Model Alignment/weapon/root",   // PD-90（P90）：メッシュはすべてこの骨の下。リロード・持ち替え等で骨ごと動く
            [33] = "Model Alignment/weapon/root",   // PP-41（PPSh）：同じ作り。リロードでサイト・レーザーが置いていかれた（reloadprobe で確認）
            // 2026-12-22 水平点検（followcheck）：リロードで本体の骨が動く武器は、全 38 種のうちこの 6 種
            [32] = "weapon/WeaponRig/Main",         // MP-9C
            [35] = "Model Alignment/SR20 Mechanism/Source/WeaponRig.001/Root",   // SR-20S
            [30] = "pkpanim-edited/zenitco_pkp_rig/root",   // PK-Prime
            [31] = "weapon/Rig_ST12SL/root",        // Double-12（折れる銃身に付ける物は、その骨の子：Mount.LaserBody）
        };

        sealed class Rig
        {
            public Transform Root, Bone;
            public readonly List<(Transform part, Vector3 pos, Quaternion rot)> Parts = new();
        }
        static readonly Dictionary<IntPtr, Rig> _rigs = new();

        // Mount.Apply の最後に呼ぶ（部品を付け直すたび）
        public static void Bind(GameObject inst, GameObject prefab, int id)
        {
            _rigs.Remove(inst.Pointer);
            if (!Bones.TryGetValue(id, out var path)) return;
            var root = inst.transform; var bone = root.Find(path);
            var proot = prefab.transform; var pbone = proot.Find(path);
            if (bone == null || pbone == null) { Main.Log($"[follow] [{id}] bone '{path}' not found"); return; }
            var rig = new Rig { Root = root, Bone = bone };
            // 休みの姿勢での、根元 → 骨 の変換
            var toBone = pbone.worldToLocalMatrix * proot.localToWorldMatrix;
            var rotToBone = Quaternion.Inverse(pbone.rotation) * proot.rotation;
            for (int i = 0; i < root.childCount; i++)
            {
                var t = root.GetChild(i);
                var n = t.name;
                if (!n.StartsWith(Mount.Prefix) || n.StartsWith(Mount.Prefix + "cut_b") || n.StartsWith(Mount.Prefix + "slot_") || n.StartsWith(Mount.Prefix + "bone_")) continue;
                rig.Parts.Add((t, toBone.MultiplyPoint3x4(t.localPosition), rotToBone * t.localRotation));
            }
            if (rig.Parts.Count > 0) _rigs[inst.Pointer] = rig;
            Main.Log($"[follow] [{id}] {rig.Parts.Count} parts follow '{path}'");
        }

        // 毎フレーム（アニメーションの後：OnLateUpdate）
        public static bool OffForTest;
        public static void LateTick()
        {
            if (_rigs.Count == 0 || OffForTest) return;
            List<IntPtr> dead = null;
            foreach (var kv in _rigs)
            {
                var r = kv.Value;
                if (r.Root == null || r.Bone == null) { (dead ??= new()).Add(kv.Key); continue; }
                if (!r.Root.gameObject.activeInHierarchy) continue;
                // 根元からの相対で置く（このあとゲームが根元ごと揺らしても、骨と部品は一緒に動く）
                var m = r.Root.worldToLocalMatrix * r.Bone.localToWorldMatrix;
                var q = Quaternion.Inverse(r.Root.rotation) * r.Bone.rotation;
                foreach (var (part, pos, rot) in r.Parts)
                {
                    if (part == null) continue;
                    part.localPosition = m.MultiplyPoint3x4(pos);
                    part.localRotation = q * rot;
                }
            }
            if (dead != null) foreach (var k in dead) _rigs.Remove(k);
        }

        // テスト用：骨に対する、部品のいまの位置と決めた位置のずれ（m）の最大
        public static float MaxOffset(GameObject inst)
        {
            if (inst == null || !_rigs.TryGetValue(inst.Pointer, out var r)) return -1f;
            float m = 0f;
            foreach (var (part, pos, _) in r.Parts) if (part != null) m = Mathf.Max(m, (r.Bone.InverseTransformPoint(part.position) - pos).magnitude);
            return m;
        }
    }
}

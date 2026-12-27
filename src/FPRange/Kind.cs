using System.Collections.Generic;
using UnityEngine;

namespace FPRange
{
    // マネキンにする敵 1 種ぶんの表（中身は Kinds.cs）
    public sealed class Kind
    {
        // メッシュの名前、頂点の数、骨（Bones の番号）、材質（サブメッシュの順。null = 使わない）
        public readonly record struct Part(string Mesh, int Verts, int[] Bones, string[] Mats);
        // Auto = ゲームの材質が Autodesk Interactive（色・金属・ざらつきが別の画像）。画像の名前（「@材質|項目」は材質からたどる）、艶・金属・凹凸の強さ、色、貼る大きさとずれ
        public readonly record struct MatDef(bool Auto, string Base, string Mask, string Normal, string Occ, string Rough, Vector3 Smb, Vector4 Color, Vector4 St)
        { public IEnumerable<(string Name, bool Color)> Tex() { if (Base != null) yield return (Base, true); if (Mask != null) yield return (Mask, false); if (Normal != null) yield return (Normal, false); if (Occ != null) yield return (Occ, false); if (Rough != null) yield return (Rough, false); } }
        // Shape：0 = 箱、1 = カプセル（Size = 半径・長さ・向き）、2 = 球（Size.x = 半径）。Mat は弾の減り方の番号（9 = 体、5・6 = 防具）
        public readonly record struct Box(string Name, int Shape, bool Armor, Vector3 Pos, Quaternion Rot, Vector3 Scale, Vector3 Center, Vector3 Size, float Mult, int Mat, int Layer);

        public string Id; public Part[] Parts; public Dictionary<string, MatDef> Mats; public float[][] Bones; public Box[] Boxes;
    }
}

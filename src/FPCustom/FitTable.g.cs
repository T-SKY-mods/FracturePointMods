// tools/attachment_audit.py fix が書く。手で直さない（元：docs/attach_fix/audit_before.json）
using System.Collections.Generic;
using UnityEngine;

namespace FPCustom
{
    public static partial class FitTable
    {
        static readonly Dictionary<(int, string), Vector3> PartData = new()
        {
            [(15, "stock_mcx")] = new Vector3(0.00000f, 0.00000f, 0.01240f),
            [(15, "stock_moe")] = new Vector3(0.00000f, 0.00000f, 0.01230f),
            [(15, "stock_prs")] = new Vector3(0.00000f, 0.00000f, 0.01260f),
            [(15, "stock_sba3")] = new Vector3(0.00000f, 0.00000f, 0.00960f),
            [(21, "stock_prs")] = new Vector3(0.00000f, 0.00000f, -0.00270f),
            [(21, "stock_sba3")] = new Vector3(0.00000f, 0.00000f, -0.00270f),
            [(36, "stock_prs")] = new Vector3(0.00000f, 0.00000f, -0.00270f),
            [(36, "stock_sba3")] = new Vector3(0.00000f, 0.00000f, -0.00270f),
        };
        static readonly Dictionary<(int, string), Vector2> SightData = new()
        {
            [(30, "ace_sight")] = new Vector2(0.00200f, 0.00000f),
            [(30, "holo")] = new Vector2(0.00200f, 0.00000f),
            [(30, "sr20_scope")] = new Vector2(0.00200f, 0.00000f),
            [(32, "ace_sight")] = new Vector2(0.00240f, 0.00000f),
            [(32, "holo")] = new Vector2(0.00240f, 0.00000f),
            [(32, "sr20_scope")] = new Vector2(0.00240f, 0.00000f),
        };
        static readonly Dictionary<(int, string), Vector3> AimData = new()
        {
            [(15, "ace_sight")] = new Vector3(0.00098f, 0.00020f, 0.00000f),
            [(15, "sr20_scope")] = new Vector3(0.00132f, 0.00068f, 0.00000f),
            [(30, "ace_sight")] = new Vector3(0.00150f, 0.00007f, 0.00000f),
            [(30, "holo")] = new Vector3(0.00156f, 0.00022f, 0.00000f),
            [(30, "sr20_scope")] = new Vector3(0.00170f, 0.00001f, 0.00000f),
            [(32, "ace_sight")] = new Vector3(-0.00030f, -0.00055f, 0.00000f),
            [(32, "holo")] = new Vector3(-0.00010f, -0.00045f, 0.00000f),
            [(32, "sr20_scope")] = new Vector3(-0.00016f, -0.00070f, 0.00000f),
            [(33, "ace_sight")] = new Vector3(-0.00028f, -0.00037f, 0.00000f),
            [(33, "holo")] = new Vector3(0.00004f, -0.00024f, 0.00000f),
            [(33, "sr20_scope")] = new Vector3(-0.00021f, -0.00050f, 0.00000f),
            [(34, "ace_sight")] = new Vector3(0.00006f, -0.00012f, 0.00000f),
            [(34, "holo")] = new Vector3(0.00047f, 0.00002f, 0.00000f),
            [(34, "sr20_scope")] = new Vector3(0.00003f, -0.00025f, 0.00000f),
            [(37, "p_dot")] = new Vector3(0.00066f, 0.00007f, 0.00000f),
        };
    }
}

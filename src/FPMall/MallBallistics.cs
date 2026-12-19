using System;
using System.Collections.Generic;
using Il2CppBallistics;
using UnityEngine;

namespace FPMall
{
    // 跳弾・貫通・着弾の効果：ゲームの弾は当たった物の BallisticObject（MatID）で決まる。
    //   本編の部屋は当たり判定ごとに DefaultBallisticObject が付いている（壁・床 0 石、金属 1、木・箱 2、ガラス 8。isStatic は全部 false）。
    //   モールが作った壁・床・家具には付いておらず、部屋の根の 1 個（MatID 1＝金属）を共有していた（BalProbe 2026-12-12）。
    //   → 自分の BallisticObject が無い当たり判定に、名前と材質から本編と同じ分け方で付ける
    public static class MallBallistics
    {
        public static int Added, Kept;
        static readonly string[] Glass = { "glass", "window", "vitrine", "showcase_pane" };
        static readonly string[] Metal = { "metal", "steel", "iron", "shutter", "rack", "locker", "cage", "rail", "pipe", "duct", "vending", "fridge", "cooler", "atm", "cabinet", "scaffold", "barrel", "dumpster", "tool", "register", "cctv", "monitor", "generator", "tank", "truck", "trolley", "trash", "shelf", "escalator", "elevator", "lamp", "light", "fan", "radiator", "akkum", "spray", "vent", "electric", "utilit", "relay", "power", "drawer", "gear_case", "hand_truck", "car_body", "pc_", "printer", "safe", "mailbox", "grate", "beam", "column_steel" };
        static readonly string[] Wood = { "wood", "plywood", "pallet", "cardboard", "carton", "box", "crate", "door", "table", "desk", "bench", "parquet", "goods", "fold", "bag", "mannequin", "garment", "cloth", "fabric", "sofa", "paper", "book", "binder", "counter", "cash_desk", "ad_board", "partition", "sheet", "drywall" };

        // 本編の部屋で見た材質と MatID（BalProbe）
        static readonly System.Collections.Generic.Dictionary<string, int> Vanilla = new() { ["Rack_mtl"] = 2, ["RackA_mtl"] = 2, ["Boxes_mtl"] = 2, ["RingBinder_mtl"] = 2, ["Reception_mtl"] = 2, ["ReceptionTable_mtl"] = 2, ["ToiletCabin_mtl"] = 2, ["Case_mtl"] = 2, ["LockerRoom_mtl"] = 1, ["FileCabinet_mtl"] = 1, ["Cupboard"] = 1, ["PC__mtl"] = 1, ["PC_mtl"] = 1, ["TableWork_mtl"] = 1, ["Printer_mtl"] = 1, ["Cabinet_mtl"] = 1, ["Cooler_mtl"] = 1, ["RustyMetalTiled"] = 1, ["Wall_mtl"] = 0, ["Plants_mtl"] = 0, ["Window_mtl"] = 7 };
        static readonly string[] Stone = { "plaster", "concrete", "brick", "tile", "granite", "marble", "stone", "terrazzo", "asphalt", "cement", "rubble", "ceiling" };

        static int Match(string s)
        {
            s = s.ToLowerInvariant();
            foreach (var k in Glass) if (s.Contains(k)) return 8;
            if (s.Contains("wood") || s.Contains("cardboard") || s.Contains("crate")) return 2;
            if (s.Contains("duct") || s.Contains("beltbarrier")) return 1;   // AirductTiled は tile より先（金属）
            foreach (var k in Stone) if (s.Contains(k)) return 0;
            foreach (var k in Metal) if (s.Contains(k)) return 1;
            foreach (var k in Wood) if (s.Contains(k)) return 2;
            return -1;
        }
        // 材質の名前で決まればそれ、決まらなければ物の名前（自分と親）、どちらも無ければ石（壁・床・天井）
        public static int Id(string mat, string names)
        {
            var m = mat.Replace(" (Instance)", "").Trim();
            if (Vanilla.TryGetValue(m, out var v)) return v;
            int a = Match(m); if (a >= 0) return a;
            int b = Match(names); return b >= 0 ? b : 0;
        }

        public static System.Collections.IEnumerator Steps(IEnumerable<Transform> rooms)
        { int nB = 0; bool bad = false;
            foreach (var room in rooms)
            {
                if (room == null) continue;
                foreach (var c in room.GetComponentsInChildren<Collider>(true))
                {
                    if (++nB % 30 == 0) yield return null; if (c == null || c.isTrigger) continue;
                    if (c.GetComponent<BallisticObject>() != null) { Kept++; continue; }
                    // 材質：同じ物の描画、無ければ近い親（部屋の根まで）の描画。名前：自分と親 3 つ
                    string mat = "", names = "";
                    var r = c.GetComponent<Renderer>();
                    for (var p = c.transform; r == null && p != null && p != room; p = p.parent) r = p.GetComponentInChildren<Renderer>();
                    if (r != null && r.sharedMaterial != null) mat = r.sharedMaterial.name.Replace("FPMall ", "");
                    var t = c.transform; for (int i = 0; i < 4 && t != null && t != room; i++, t = t.parent) names += t.name + " ";
                    try
                    {
                        var bo = c.gameObject.AddComponent<Il2Cpp.DefaultBallisticObject>();
                        bo.MatID = Id(mat, names); bo.isStatic = false;
                        Added++;
                    }
                    catch (Exception e) { Main.Log("ballistics " + c.name + ": " + e.Message); bad = true; }
                    if (bad) yield break;
                }
            }
        }
    }
}

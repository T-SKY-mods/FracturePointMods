using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // 組み立てた地図（BotKit）に、その階に元からある家具・飾りを、部屋の種類（BotPlans の部屋の図）に合わせて置く。
    //   遮蔽物（設計の l・t の所）：その部屋らしい物（執務室なら机と椅子とモニター、食堂ならテーブル…）
    //   壁際：棚・ロッカー・自販機など、元の階で壁を背にしていた物を、同じ向きで壁に付ける
    //   壁：絵・時計・消火器・標識など（元の高さで）
    //   天井：ダクト・配管（当たりは無し）
    // 名前は元の階の物の名前（数字の付かない形）。その階に無い物は飛ばす
    public static class BotDecor
    {
        public sealed class Zone
        {
            public string[] Low = Array.Empty<string>(), Tall = Array.Empty<string>(), Wall = Array.Empty<string>(), Hang = Array.Empty<string>();
            public string[] Top = Array.Empty<string>(), Chair = Array.Empty<string>(), Ceiling = Array.Empty<string>();
            public string[] Set = Array.Empty<string>();   // 部屋の中に置くまとまり（机・テーブル…）。机なら椅子と上の物も付ける
            public float WallChance = 0.3f, HangChance = 0.2f, CeilChance = 0f, MaxWallDepth = 1.4f, SetFill = 0.6f;
        }

        // ---------- 部屋ごとの物（元の階で、その種類の部屋に置いてある物） ----------
        static readonly string[] OfficePictures = { "PictureCollage_B", "PictureCollage_C", "Picture_08", "Picture_02", "Picture_06", "Picture_04", "Picture_01", "SM_Paintings01", "SM_Paintings_NN_01c3" };
        static readonly string[] OfficeDucts = { "SM_Ventilation_stack_01a", "SM_Ventilation_stack_01a2", "SM_Ventilation_stack_01a3", "SM_Ventilation_stack_01a6", "SM_Ventilation_stack_01a19", "SM_Ventilation_stack_01e" };

        public static Dictionary<char, Zone> Catalog(string id) => id switch
        {
            "office" => new Dictionary<char, Zone>
            {
                ['S'] = new Zone { Low = new[] { "ReceptionTable_straight", "ReceptionTable_cornerOutside", "SM_Sofa_NN_01a", "Sofa" }, Tall = new[] { "Plant01", "ReceptionStandB" },
                    Wall = new[] { "WaterCooler", "Plant02", "ReceptionClosets", "VendingMachine2", "SM_Office_Bench01", "InformationDesk_B", "ATM" },
                    Hang = new[] { "Clock_01", "PictureCollage_B", "Picture_08", "Extinguisher", "Sign_FireExit", "CCTV_exterior" }, Top = new[] { "Plant03", "Monitor_1", "RingBinderB", "DeskLamp", "Microphone" },
                    Chair = new[] { "ChairOffice02_white" }, Ceiling = OfficeDucts, CeilChance = 0.12f },
                ['C'] = new Zone { Low = new[] { "SM_Office_Bench01", "ReceptionClosets", "PrinterPro", "FileCabinet_03" }, Tall = new[] { "Cases", "Plant01", "Plant02" },
                    Wall = new[] { "WaterCooler", "PrinterPro", "Plant02", "SM_Office_Bench01", "FileCabinet_02", "TrashCan", "Cases" }, MaxWallDepth = 0.7f, WallChance = 0.22f,
                    Hang = OfficePictures.Concat(new[] { "Extinguisher", "Clock_01", "Sign_FireExit" }).ToArray(), HangChance = 0.3f, Ceiling = OfficeDucts, CeilChance = 0.3f },
                ['O'] = new Zone { Low = new[] { "TableWorkingDouble", "TableWork" }, Tall = new[] { "Plant01", "StandTableWork" },
                    Wall = new[] { "FileCabinet_01", "FileCabinet_02", "FileCabinet_03", "SM_Office_Drawer01", "Cases", "PrinterPro", "WaterCooler", "Plant02" },
                    Hang = OfficePictures.Concat(new[] { "Clock_01", "Extinguisher" }).ToArray(), Top = new[] { "Monitor_1", "PC1", "Printer", "SystemUnit", "RingBinderB", "DeskLamp" },
                    Chair = new[] { "ChairOffice02_black" }, Ceiling = OfficeDucts, CeilChance = 0.1f },
                ['M'] = new Zone { Low = new[] { "TableRound_module", "TableWork" }, Tall = new[] { "Plant01" }, Wall = new[] { "ReceptionClosets", "SM_Office_Drawer11", "Plant02" },
                    Hang = new[] { "PictureCollage_B", "Clock_01", "SM_Paintings01" }, Top = new[] { "RingBinderB", "RingBinderStackA" }, Chair = new[] { "Chair", "ChairOffice02_black" }, WallChance = 0.4f },
                ['K'] = new Zone { Low = new[] { "TableRound_module", "SM_Sofa_NN_01a" }, Tall = new[] { "Plant01" },
                    Wall = new[] { "VendingMachine2", "VendingMachine1", "WaterCooler", "SM_Office_Drawer11", "SM_Air_Conditioner_NN_01b2", "Sofa" }, Hang = OfficePictures, Chair = new[] { "Chair" }, WallChance = 0.45f },
                ['L'] = new Zone { Low = new[] { "Sofa", "SM_Sofa_NN_01a", "TableRound_module" }, Tall = new[] { "Plant01" },
                    Wall = new[] { "Sofa", "Plant02", "SM_Air_Conditioner_NN_01b2", "WaterCooler", "SM_Office_Drawer11" }, Hang = OfficePictures, Top = new[] { "VaseDecorativeA", "RingBinderStackA" }, Chair = new[] { "Chair" }, WallChance = 0.4f },
                ['Q'] = new Zone { Low = new[] { "TableWork", "TableWorkingDouble" }, Tall = new[] { "Plant01" }, Wall = new[] { "FileCabinet_01", "Cabinet", "CoatRack", "Rack_1m", "FileCabinet_03" },
                    Hang = new[] { "Clock_01", "Picture_08", "PictureCollage_C" }, Top = new[] { "Monitor_1", "PC1", "DeskLamp", "RingBinderB" }, Chair = new[] { "ChairOffice02_black" }, WallChance = 0.45f },
                ['P'] = new Zone { Low = new[] { "PrinterPro", "BoxBig" }, Tall = new[] { "BoxBig", "PortableBox_A" }, Wall = new[] { "Rack", "Rack_1m", "Cases", "PrinterPro", "FileCabinet_02", "BoxBigOpen" },
                    Hang = new[] { "Extinguisher", "Clock_01" }, WallChance = 0.5f },
                ['V'] = new Zone { Low = new[] { "Table", "Cabinet", "Rack_1m" }, Tall = new[] { "Rack", "LockerRooms", "Cupboard" }, Wall = new[] { "LockerRoomA", "LockerRoom", "LockerRoomB", "Rack_1m", "CoatRackA", "Rack" },
                    Hang = new[] { "Extinguisher", "CCTV_exterior" }, WallChance = 0.55f },
            },
            "prison" => new Dictionary<char, Zone>
            {
                ['S'] = new Zone { Low = new[] { "Table_03", "Table_01" }, Tall = new[] { "Pillar" },
                    Wall = new[] { "Locker_02_C", "Shelf_09_Full", "Shelf_07", "Watercooler", "FileCabinet_01", "Radiator_SM", "VendingMachine2" },
                    Hang = PrisonSigns, Top = new[] { "PC_Monitor", "CCTVMonitor_01", "Box", "Folders_Row_01", "Clipboard_Filled" }, Chair = new[] { "Chair_01_Open", "Chair_02_B" }, WallChance = 0.45f },
                ['C'] = new Zone { Low = new[] { "Bench_01", "GarbageBin_01" }, Tall = new[] { "Pillar" },
                    Wall = new[] { "Bench_02", "Radiator_SM", "Radiator_LG", "GarbageBin_02", "Watercooler", "FireHoseReel", "Bench_04" }, MaxWallDepth = 0.8f, WallChance = 0.3f, Hang = PrisonSigns, HangChance = 0.25f },
                ['X'] = new Zone { Low = new[] { "Bench_02", "Table_03" }, Wall = new[] { "Bench_02", "Shelf_10", "GarbageBin_02", "Handsink_02", "Radiator_SM" }, WallChance = 0.6f, Hang = new[] { "FireBlanket", "Sign_KeepAway" }, HangChance = 0.1f },
                ['H'] = new Zone { Low = new[] { "Table_02", "Table_01", "Table_03", "Table_Foodservice" }, Tall = new[] { "Pillar", "CounterFridge_02" },
                    Wall = new[] { "CounterFridge_01", "CounterFridge_02", "CounterFridge_03", "Displayfridge", "Shelf_10", "GarbageBin_01", "Radiator_LG", "Watercooler", "VendingMachine2" },
                    Hang = PrisonSigns, Top = new[] { "FoodContainer", "Bustub", "Box_02" }, Chair = new[] { "Chair_01_Open", "Chair_02_B" }, WallChance = 0.4f },
                ['B'] = new Zone { Low = new[] { "Table_03" }, Top = new[] { "CCTVMonitor_01", "PC_Monitor" }, Chair = new[] { "Chair_02_B" } },
            },
            "gallery" => new Dictionary<char, Zone>
            {
                ['S'] = new Zone { Low = new[] { "ReceptionTable_straight", "ReceptionTable_cornerOutside", "Sofa", "Recliner" }, Tall = new[] { "Plant01", "stand_6" },
                    Wall = new[] { "ReceptionClosets", "Plant02", "WaterCooler", "InformationDesk_B", "VendingMachine2", "ATM" }, Hang = GallerySmall, HangChance = 0.35f,
                    Top = new[] { "Monitor_1", "Microphone", "RingBinderB", "DeskLamp" }, Chair = new[] { "ChairOffice02_white" } },
                ['G'] = new Zone { Low = new[] { "gallery_bench", "ReceptionStandA", "gallery_bench" }, Tall = new[] { "stand_5", "stand_6", "stand_2" }, Wall = new[] { "stand_5", "stand_2", "Plant02" }, WallChance = 0.25f, Hang = GalleryBig, HangChance = 0.85f },
                ['H'] = new Zone { Low = new[] { "gallery_bench", "ReceptionStandA", "gallery_bench", "TableD" }, Tall = new[] { "stand_6", "stand_5", "stand_2", "Plant01" }, Wall = new[] { "stand_5", "stand_2", "Plant02" }, WallChance = 0.25f, Hang = GalleryBig, HangChance = 0.85f },
                ['Y'] = new Zone { Low = new[] { "Sofa", "ReceptionStandA" }, Tall = new[] { "Plant01", "Plant02", "stand_6" }, Wall = new[] { "Plant02", "Plant01", "stand_5" }, WallChance = 0.35f, Hang = GallerySmall, HangChance = 0.6f },
            },
            "parking" => new Dictionary<char, Zone>
            {
                ['S'] = new Zone { Low = new[] { "Office table", "TableRound_corner" }, Tall = new[] { "Office table" },
                    Wall = new[] { "Metal_Shelf", "Rack", "Locker", "LockerRoom", "SM_Water_cooler_NN", "UtilitiesBox", "ElectricBox", "FileCabinet_03" }, Hang = new[] { "Extinguisher", "painting_7" },
                    Top = new[] { "SM_Set_Monitor01", "SM_Set_Monitor02", "SM_Set_Monitor03", "BoxBigA" }, Chair = new[] { "chair" }, WallChance = 0.45f },
                ['D'] = new Zone { Low = new[] { "Hatchback Car", "Sedan Car", "Car", "Station Wagon" }, Tall = new[] { "Cargo Van Car", "Crossover Car" },
                    Wall = new[] { "Metal_Shelf_Tarped", "Rack", "SM_Pallet", "Pallet", "Barrel_Blue", "GarbageBag_B", "Wooden_Crate", "Cardboard_Box_A", "Extinguisher" }, MaxWallDepth = 1.0f, WallChance = 0.3f,
                    Hang = new[] { "Extinguisher", "PowerLines_ZigZag_A" }, HangChance = 0.15f },
                ['P'] = new Zone { Low = Cars, Tall = new[] { "Cargo Van Car", "Hatchback Car", "Crossover Car" }, Wall = new[] { "Restrictive_column", "Cone", "Barrel_Green", "Extinguisher", "Corner_Limiter1-1" }, WallChance = 0.15f,
                    Hang = new[] { "Extinguisher", "PowerLines_ZigZag_A" }, HangChance = 0.1f },
                ['T'] = new Zone { Low = new[] { "Wooden Box", "Cardboard_Box_A" }, Tall = new[] { "Metal_Shelf_Tarped" }, Wall = new[] { "Metal_Shelf", "Rack", "SM_Bucket_01", "Trashcan_B" }, WallChance = 0.5f },
            },
            _ => null,
        };
        // 元の階の密度に合わせる（調査: 100m2 あたり 壁際 23〜26、部屋の中 22〜30（椅子込み）、壁 12〜23、机の上 12〜17）
        //   部屋の中のまとまり, その割合, 壁際の家具の割合, 壁の飾りの割合, 壁際に足す物, 壁に足す物
        static Dictionary<char, (string[], float, float, float, string[], string[])> Dense(string id) => id switch
        {
            "office" => new()
            {
                ['S'] = (new[] { "TableRound_module", "Sofa", "SM_Sofa_NN_01a", "ReceptionStandB", "Plant01" }, 0.8f, 0.85f, 0.45f, new[] { "Plant01" }, new[] { "PictureCollage_C", "Picture_02" }),
                ['M'] = (new[] { "TableRound_module", "TableWork", "TableRound_corner" }, 0.95f, 0.85f, 0.4f, new[] { "Plant01", "ReceptionClosets" }, null),
                ['K'] = (new[] { "TableRound_module", "TableRound_module", "Sofa" }, 0.85f, 0.9f, 0.4f, new[] { "Plant01", "TrashCan" }, new[] { "Clock_01" }),
                ['Q'] = (new[] { "TableWork", "TableWorkingDouble" }, 0.85f, 0.9f, 0.4f, new[] { "Plant02", "ReceptionClosets" }, null),
                ['O'] = (new[] { "TableWorkingDouble", "TableWork", "TableWorkingDouble", "StandTableWork" }, 0.95f, 0.85f, 0.4f, new[] { "Plant01", "TrashCan", "ReceptionClosets" }, null),
                ['P'] = (new[] { "BoxBig", "PrinterPro", "PortableBox_A" }, 0.4f, 0.95f, 0.3f, new[] { "BoxBig", "PortableBox_B", "Rack" }, null),
                ['L'] = (new[] { "Sofa", "SM_Sofa_NN_01a", "TableRound_module", "Plant01" }, 0.85f, 0.85f, 0.45f, new[] { "Plant01" }, new[] { "PictureCollage_B", "SM_Paintings01" }),
            },
            "prison" => new()
            {
                ['S'] = (new[] { "Table_03", "Table_01" }, 0.8f, 0.95f, 0.5f, new[] { "Locker_02_B", "Shelf_05", "Bench_04", "GarbageBin_02", "Radiator_SM", "Shelf_10_B" }, new[] { "FireAlarm", "Sign_RecordsIntake", "Sign_Administration", "Sign_RestrictedArea", "Sign_Contraband", "Siren_System", "Sign_NoInmatesAllowed", "FireHoseReel", "Keypad" }),
                ['X'] = (new[] { "Bench_01", "Table_03" }, 0.4f, 0.95f, 0.45f, new[] { "InfirmaryBed_A", "InfirmaryBed_B", "Locker_02_B", "Radiator_SM" }, new[] { "FireAlarm", "Sign_RecordsIntake", "Sign_Administration", "Sign_RestrictedArea", "Sign_Contraband", "Siren_System", "Sign_NoInmatesAllowed", "FireHoseReel", "Keypad" }),
                ['C'] = (new[] { "Bench_01" }, 0f, 0.75f, 0.5f, new[] { "Locker_02_B", "Shelf_05", "Bench_04", "GarbageBin_02", "Radiator_SM", "Shelf_10_B" }, new[] { "FireAlarm", "Sign_RecordsIntake", "Sign_Administration", "Sign_RestrictedArea", "Sign_Contraband", "Siren_System", "Sign_NoInmatesAllowed", "FireHoseReel", "Keypad" }),
                ['H'] = (new[] { "Table_02", "Table_01", "Table_02", "Table_Foodservice" }, 0.9f, 0.8f, 0.4f, new[] { "Shelf_05", "Displayfridge" }, new[] { "FireAlarm", "Sign_RecordsIntake", "Sign_Administration", "Sign_RestrictedArea", "Sign_Contraband", "Siren_System", "Sign_NoInmatesAllowed", "FireHoseReel", "Keypad" }),
            },
            "gallery" => new()
            {
                ['S'] = (new[] { "Sofa", "Plant01", "ReceptionStandA" }, 0.5f, 0.55f, 0.5f, null, null),
                ['G'] = (new[] { "stand_5", "stand_2", "ReceptionStandA", "stand_6" }, 0.35f, 0.25f, 0.8f, null, null),
                ['H'] = (new[] { "stand_6", "stand_5", "ReceptionStandA", "Sofa", "Recliner" }, 0.35f, 0.25f, 0.8f, null, null),
                ['Y'] = (new[] { "stand_6", "Plant01", "Sofa", "stand_2" }, 0.4f, 0.35f, 0.6f, null, null),
            },
            "parking" => new()
            {
                ['S'] = (new[] { "Office table", "TableRound_corner" }, 0.8f, 0.8f, 0.45f, new[] { "Metal_Shelf", "FileCabinet_03" }, new[] { "Electrical_board", "Electric_Panel", "extinguisher" }),
                ['D'] = (new[] { "Garbage_Set_D" }, 0f, 0.6f, 0.35f,
                    new[] { "Garbage_Set_D", "Garbage_Set_C", "Garbage_Set_B", "GarbageBag_B", "GarbageBag_A", "Metal_Shelf", "SM_Barrel_Red" },
                    new[] { "Firehose", "Fire_Axe", "Electrical_board", "extinguisher" }),
                ['P'] = (new[] { "Restrictive_column" }, 0.2f, 0.45f, 0.3f,
                    new[] { "Garbage_Set_D", "GarbageBag_B", "Metal_Shelf" }, new[] { "Firehose", "Electrical_board" }),
            },
            _ => null,
        };

        // 美術館の絵：ゲームに入っている絵（拾える戦利品の Picture_XX）を名前順に並べ、置く順に飛ばして選ぶ。
        //   元の階では毎回ランダムに変わるが、ここでは毎回同じ並びで、隣どうしが同じ絵にならない
        static readonly string[] GalleryBig = { "gallery_art" };
        static readonly string[] GallerySmall = { "gallery_art", "gallery_art", "Clock_01" };
        static readonly List<string> GalleryArt = new();   // ゲームに入っている絵（Picture_XX）から作った型の名前。名前順で固定
        static readonly string[] GallerySculpt = { "gallery_sculpt1", "gallery_sculpt2", "gallery_sculpt3", "gallery_sculpt4" };
        static int _artNext, _sculptNext;
        // 絵を選ぶときの飛ばし幅：枚数と割り切れない数（全部の絵を一巡し、隣どうしが同じにならない）
        static int ArtStep() { int c = GalleryArt.Count; foreach (var k in new[] { 5, 7, 3, 2 }) if (c > k && Gcd(k, c) == 1) return k; return 1; }
        static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
        static readonly string[] Cars = { "Car", "Sedan Car", "Station Wagon", "Hatchback Car", "Crossover Car", "Luxury Car", "topaz_low", "car_noname1" };
        static readonly string[] PrisonSigns = { "Sign_GuestHall", "Sign_EntryBeAware", "Sign_KeepAway", "Sign_FireHoseReel", "Sign_FireBlanket", "FireBlanket", "Clipboard_Filled", "Keypad", "SoapDispenser" };

        // ---------- 元の階の物の一覧 ----------
        sealed class Tmpl { public Transform T; public Vector3 Size; public float Lift; public Vector3? Back; }
        static Dictionary<string, Tmpl> _lib;
        static GameObject _root; static string _id; static readonly List<(GameObject, Bounds, Vector3)> _pics = new();
        static string[] _plan, _zones;
        static readonly HashSet<IntPtr> _attached = new(), _placed = new();   // _placed：元の階から複製して置いた物（点検の対象）   // 壁・天井に付けた物（点検で床へ下ろさない）
        public static int Lowered, Embedded, Overlapped;
        static float _fy, _height;
        public static int CoverPlaced, CoverWanted, WallPlaced, Hung, TopPlaced, Chairs, Ceil, Sets, DoorsPlaced, BayLines, RunPieces, RunDropped, PicLights;
        static bool[,] _res, _occ, _door;
        public static string Missing = "";
        public static readonly List<(Vector3 at, Vector3 wallDir, string name)> HungForTest = new();

        static string BaseName(string n) => Regex.Replace(n.Replace("(Clone)", ""), @"\s*\(\d+\)$", "").Trim();
        static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => r != null && r.enabled && r.GetIl2CppType().Name != "ParticleSystemRenderer").ToArray();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        // Blender で作った美術館の飾りを、元の階の物と同じように使えるよう一覧に足す（テンプレートは床の下の見えない所に置く）
        static GameObject _modHolder;
        static void AddGalleryModels(float fy)
        {
            if (_modHolder != null) Object.Destroy(_modHolder);
            _modHolder = new GameObject("FPSurvival kit gallery models");
            _modHolder.transform.position = new Vector3(0f, fy - 300f, 0f);
            int n = 0;
            int pics = 0;
            try { pics = AddGamePictures(); } catch (Exception e) { BotMatch.Log("decor game pictures failed: " + e.Message); }
            BotMatch.Log($"decor game pictures: {pics} ({string.Join(" ", GalleryArt)})");
            foreach (var name in GallerySculpt.Concat(new[] { "gallery_bench" }))
            {
                var rel = "gallery/" + name;
                if (!FPModOption.ModelLoader.Exists(rel + "/model.fpm")) { BotMatch.Log($"decor model missing: {rel}"); continue; }
                var m = FPModOption.ModelLoader.Load(rel);
                var go = new GameObject(name);
                go.transform.SetParent(_modHolder.transform, false);
                go.transform.localPosition = new Vector3(n * 4f, 0f, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = m.Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = m.Materials;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                bool art = name.StartsWith("gallery_art");
                // 弾が当たる・遮蔽物になるよう、絵以外には当たりを付ける
                if (!art) go.AddComponent<BoxCollider>();
                var b = m.Mesh.bounds;
                Vector3? back = null;
                if (art)
                {
                    // 絵の正面：canvas の面の向き。裏が壁
                    int ci = Array.IndexOf(m.MaterialNames, "canvas");
                    var nrm = m.Mesh.normals; var idx = ci >= 0 ? m.Mesh.GetTriangles(ci) : null;
                    var sum = Vector3.zero;
                    if (idx != null && nrm != null && nrm.Length > 0) foreach (var i in idx) sum += nrm[i];
                    if (sum.sqrMagnitude < 0.01f) sum = Vector3.back;
                    var f = Mathf.Abs(sum.x) > Mathf.Abs(sum.z) ? new Vector3(Mathf.Sign(sum.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(sum.z));
                    back = -f;
                }
                // 絵は真ん中が目の高さ（1.65m）になるように
                float lift = art ? 1.65f - b.size.y / 2f : 0f;
                _lib[name] = new Tmpl { T = go.transform, Size = b.size, Lift = lift, Back = back };
                n++;
            }
            BotMatch.Log($"decor gallery models: {n}");
        }

        // ゲームに入っている絵の型（Picture_XX のプレハブ）から、見た目だけの型を作る（拾える仕組みは付けない）。
        //   向き：この階に掛かっている元の絵（painting_* の子の Picture）の、壁の向きを絵の中の向きに直して使う
        static int AddGamePictures()
        {
            GalleryArt.Clear();
            Vector3 localBack = Vector3.zero;
            foreach (var kv in _lib)
            {
                if (!kv.Key.StartsWith("painting") || !kv.Value.Back.HasValue) continue;
                var pt = kv.Value.T;
                for (int i = 0; i < pt.childCount; i++)
                {
                    var ch = pt.GetChild(i);
                    if (ch != null && ch.gameObject.activeSelf && Regex.IsMatch(ch.name, @"^Picture_\d+"))
                    { localBack = ch.InverseTransformDirection(kv.Value.Back.Value); break; }
                }
                if (localBack != Vector3.zero) break;
            }
            var prefabs = Resources.FindObjectsOfTypeAll<GameObject>()
                .Where(g => g != null && g.transform.parent == null && !g.scene.IsValid() && Regex.IsMatch(g.name, @"^Picture_\d+$"))
                .GroupBy(g => g.name).Select(g => g.First()).OrderBy(g => g.name).ToList();
            int n = 0;
            foreach (var pf in prefabs)
            {
                var go = new GameObject("gallery_art " + pf.name);
                go.transform.SetParent(_modHolder.transform, false);
                go.transform.localPosition = new Vector3(-8f - n * 3f, 0f, 0f);
                foreach (var mf in pf.GetComponentsInChildren<MeshFilter>(true))
                {
                    var src = mf.GetComponent<MeshRenderer>();
                    if (mf.sharedMesh == null || src == null || !src.enabled) continue;
                    var part = new GameObject(mf.name);
                    part.transform.SetParent(go.transform, false);
                    // プレハブの根からの位置・向き・大きさをそのまま写す
                    var m = pf.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    part.transform.localPosition = m.GetColumn(3);
                    part.transform.localRotation = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
                    part.transform.localScale = new Vector3(((Vector3)m.GetColumn(0)).magnitude, ((Vector3)m.GetColumn(1)).magnitude, ((Vector3)m.GetColumn(2)).magnitude);
                    part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var mr = part.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = src.sharedMaterials;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                var b = BoundsOf(go.transform);
                if (b.size == Vector3.zero) { Object.Destroy(go); continue; }
                // 大きさをそろえる：横幅か高さの大きい方を 1.2m に
                float big = Mathf.Max(b.size.y, Mathf.Max(b.size.x, b.size.z));
                go.transform.localScale = Vector3.one * Mathf.Clamp(1.2f / Mathf.Max(big, 0.05f), 0.5f, 3f);
                b = BoundsOf(go.transform);
                // 向き：薄い向きが壁の向き。どちら側が裏かは元の絵から
                Vector3 thin = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
                float sgn = localBack != Vector3.zero ? Mathf.Sign(Vector3.Dot(localBack, thin)) : -1f;
                if (localBack != Vector3.zero && Mathf.Abs(Vector3.Dot(localBack.normalized, thin)) < 0.5f) BotMatch.Log($"decor picture {pf.name}: back {localBack} not along thin axis {thin}");
                var back = thin * (sgn == 0f ? -1f : sgn);
                _lib[go.name] = new Tmpl { T = go.transform, Size = b.size, Lift = 1.65f - b.size.y / 2f, Back = back };
                GalleryArt.Add(go.name);
                n++;
            }
            if (GalleryArt.Count > 0) _lib["gallery_art"] = _lib[GalleryArt[0]];   // 飾りの一覧の「gallery_art」＝ゲームの絵のどれか（置くときに順に選び直す）
            BotMatch.Log($"decor picture back from level: {localBack}");
            return n;
        }

        // 台座の上に彫刻を載せる（腰の高さの台座だけ。順に選ぶので毎回同じ並び）
        static void Sculptures()
        {
            int placed = 0;
            var stands = new List<Transform>();
            for (int i = 0; i < _root.transform.childCount; i++)
            {
                var ch = _root.transform.GetChild(i);
                if (ch != null && Regex.IsMatch(ch.name, "^FPSurvival kit (stand_|ReceptionStandA)")) stands.Add(ch);
            }
            foreach (var st in stands)
            {
                var sb = BoundsOf(st);
                float top = sb.max.y - _fy;
                if (top < 0.5f || top > 1.35f || Mathf.Min(sb.size.x, sb.size.z) < 0.35f) continue;
                var tp = Get(GallerySculpt[_sculptNext++ % GallerySculpt.Length]);
                if (tp == null) continue;
                var go = Clone(tp, Quaternion.Euler(0f, (_sculptNext * 67) % 360, 0f), sb.center, sb.max.y, true, false);
                if (go == null) continue;
                var gb = BoundsOf(go.transform);
                float fit = Mathf.Min(1f, Mathf.Min(sb.size.x, sb.size.z) * 0.95f / Mathf.Max(0.01f, Mathf.Max(gb.size.x, gb.size.z)));
                if (fit < 1f) { go.transform.localScale *= fit; gb = BoundsOf(go.transform); go.transform.position += new Vector3(sb.center.x - gb.center.x, sb.max.y - gb.min.y + 0.003f, sb.center.z - gb.center.z); }
                placed++;
            }
            BotMatch.Log($"decor sculptures {placed} on {stands.Count} stands");
        }

        static void BuildLibrary(float fy)
        {
            _lib = new Dictionary<string, Tmpl>();
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) return;
            var q = new Queue<(Transform t, int d)>();
            for (int i = 0; i < gl.transform.childCount; i++) q.Enqueue((gl.transform.GetChild(i), 0));
            while (q.Count > 0)
            {
                var (t, d) = q.Dequeue();
                if (t == null) continue;
                if (d > 0)
                {
                    var name = BaseName(t.name);
                    if (!_lib.ContainsKey(name) && t.gameObject.activeInHierarchy)
                    {
                        var b = BoundsOf(t);
                        if (b.size != Vector3.zero && Mathf.Max(b.size.x, b.size.z) < 6f && b.size.y < 4f)
                            _lib[name] = new Tmpl { T = t, Size = b.size, Lift = b.min.y - fy, Back = BackOf(t, b, fy) };
                    }
                }
                if (d < 6) for (int j = 0; j < t.childCount; j++) q.Enqueue((t.GetChild(j), d + 1));
            }
        }

        // 元の向き：どちら側が壁か（物の端から 0.35m 以内に高い当たりがある向き）
        static Vector3? BackOf(Transform t, Bounds b, float fy)
        {
            Vector3? best = null; float bestD = 0.35f;
            // 薄い物（絵・配線など）は、薄い向きのどちらかが壁
            bool thinX = b.size.x < 0.15f && b.size.z > 2f * b.size.x, thinZ = b.size.z < 0.15f && b.size.x > 2f * b.size.z;
            var dirs = thinX ? new[] { Vector3.right, Vector3.left } : thinZ ? new[] { Vector3.forward, Vector3.back } : new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            foreach (var dir in dirs)
            {
                float ext = Mathf.Abs(dir.x) > 0 ? b.extents.x : b.extents.z;
                var from = new Vector3(b.center.x, Mathf.Clamp(b.center.y, fy + 0.5f, fy + 2.2f), b.center.z);
                foreach (var h in Physics.RaycastAll(from, dir, ext + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider == null || h.transform.IsChildOf(t) || h.collider.bounds.size.y < 2.0f) continue;
                    float gap = h.distance - ext;
                    if (gap < bestD) { bestD = gap; best = dir; }
                }
            }
            return best;
        }

        static Tmpl Get(string name) { if (name != null && _lib.TryGetValue(name, out var t)) return t; if (name != null && !Missing.Contains(name + " ")) Missing += name + " "; return null; }
        static Tmpl Pick(string[] names, int h)
        {
            var have = names.Select(n => _lib.TryGetValue(n, out var t) ? t : null).Where(t => t != null).ToList();
            foreach (var n in names) if (!_lib.ContainsKey(n)) Get(n);
            return have.Count == 0 ? null : have[h % have.Count];
        }

        // ---------- 置く ----------
        // 複製：rot は元の向きからの回転（y 軸）。床の高さ y に、真ん中が at の所へ。overlap なら他の物と重なる所には置かない
        static GameObject Clone(Tmpl tp, Quaternion turn, Vector3 at, float y, bool collide, bool overlap, Transform ignore = null)
        {
            var go = Object.Instantiate(tp.T.gameObject, tp.T.position, turn * tp.T.rotation);
            go.name = "FPSurvival kit " + BaseName(tp.T.name);
            _placed.Add(go.Pointer);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null && !mb.GetIl2CppType().FullName.Contains("VolumetricLight")) Object.Destroy(mb);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            foreach (var tr in go.GetComponentsInChildren<Transform>(true)) if (tr != null && tr != go.transform && Regex.IsMatch(tr.name, "(?i)loot|spawn|enemy")) Object.Destroy(tr.gameObject);
            if (!collide) foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            go.SetActive(true);
            go.transform.SetParent(_root.transform, true);
            var b = BoundsOf(go.transform);
            go.transform.position += new Vector3(at.x - b.center.x, y - b.min.y + 0.005f, at.z - b.center.z);
            if (overlap)
            {
                Physics.SyncTransforms();
                b = BoundsOf(go.transform);
                var half = new Vector3(Mathf.Max(0.05f, b.extents.x - 0.06f), Mathf.Max(0.05f, b.extents.y - 0.12f), Mathf.Max(0.05f, b.extents.z - 0.06f));
                foreach (var h in Physics.OverlapBox(b.center + Vector3.up * 0.06f, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (h == null || h.transform.IsChildOf(go.transform) || (ignore != null && h.transform.IsChildOf(ignore))) continue;
                    Object.DestroyImmediate(go);
                    return null;
                }
            }
            return go;
        }

        // 長い方を z 向き（alongZ）か x 向きにする回転（元の向きから）
        static Quaternion AlongTurn(Tmpl tp, bool alongZ, int h) => Quaternion.Euler(0f, ((tp.Size.z > tp.Size.x) == alongZ ? 0f : 90f) + (h % 2 == 0 ? 0f : 180f), 0f);
        // 壁を背にする回転
        static Quaternion WallTurn(Tmpl tp, Vector3 wallDir) => tp.Back.HasValue ? Quaternion.FromToRotation(tp.Back.Value, wallDir) : Quaternion.Euler(0f, (tp.Size.z > tp.Size.x) == (Mathf.Abs(wallDir.x) > 0.5f) ? 0f : 90f, 0f);

        static char At(int x, int z) => x < 0 || z < 0 || z >= _plan.Length || x >= _plan[z].Length ? '#' : _plan[z][x];
        static char ZoneAt(int x, int z) => _zones == null || x < 0 || z < 0 || z >= _zones.Length || x >= _zones[z].Length ? '-' : _zones[z][x];
        static readonly (int, int)[] Dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        public static bool Build(string id, GameObject root, string[] plan, float fy, float height)
        {
            var cat = Catalog(id);
            if (cat != null && Dense(id) is { } dense)
                foreach (var kv in dense)
                    if (cat.TryGetValue(kv.Key, out var zz))
                    {
                        var (set, fill, wallC, hangC, wallMore, hangMore) = kv.Value;
                        zz.Set = set; zz.SetFill = fill; zz.WallChance = wallC; zz.HangChance = hangC;
                        if (wallMore != null) zz.Wall = zz.Wall.Concat(wallMore).ToArray();
                        if (hangMore != null) zz.Hang = zz.Hang.Concat(hangMore).ToArray();
                    }
            _zones = BotPlans.ZonesFor(id);
            if (cat == null || _zones == null) return false;
            _root = root; _id = id; _plan = plan; _fy = fy; _height = height;
            CoverPlaced = CoverWanted = WallPlaced = Hung = TopPlaced = Chairs = Ceil = Sets = DoorsPlaced = BayLines = RunPieces = RunDropped = PicLights = 0; _artNext = _sculptNext = 0; Missing = ""; HungForTest.Clear(); _attached.Clear(); _placed.Clear(); Lowered = Embedded = Overlapped = Cluttered = 0;
            BuildLibrary(fy);
            if (id == "gallery") try { AddGalleryModels(fy); } catch (Exception e) { BotMatch.Log("decor gallery models failed: " + e.Message); }
            BotMatch.Log($"decor library {_lib.Count} kinds");
            int w = plan[0].Length, h = plan.Length;
            Reserve(w, h);

            // 1. 遮蔽物（設計の l・t）
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, z);
                    if (c != 'l' && c != 't') continue;
                    CoverWanted++;
                    if (!cat.TryGetValue(ZoneAt(x, z), out var zone)) zone = cat.Values.First();
                    var at = BotKit.CellPos(x, z);
                    int hs = BotArena.Hash(at);
                    bool alongZ = BotKit.Walkable(At(x, z - 1)) && BotKit.Walkable(At(x, z + 1)) && !(BotKit.Walkable(At(x - 1, z)) && BotKit.Walkable(At(x + 1, z)));
                    var names = c == 'l' ? zone.Low : zone.Tall;
                    // 壁に接していない所には、元の階でも壁から離して置いてある物だけ
                    bool byWall = Dirs.Any(d => At(x + d.Item1, z + d.Item2) == '#');
                    if (!byWall)
                    {
                        // 無ければ低い物で（壁を背にする家具を部屋の真ん中に立てない）
                        var free = names.Where(n => _lib.TryGetValue(n, out var tt) && !tt.Back.HasValue).ToArray();
                        if (free.Length == 0) free = zone.Low.Where(n => _lib.TryGetValue(n, out var tt) && !tt.Back.HasValue).ToArray();
                        if (free.Length > 0) names = free;
                    }
                    GameObject placed = null;
                    for (int k = 0; k < names.Length && placed == null; k++)
                    {
                        var tp = Pick(names, hs + k);
                        if (tp == null) break;
                        float big = Mathf.Max(tp.Size.x, tp.Size.z);
                        foreach (var off in Offsets(big > 2.5f ? 1.6f : 0.4f))
                        {
                            placed = Clone(tp, AlongTurn(tp, alongZ, hs), at + off, fy, true, true);
                            if (placed != null && BlocksPath(BoundsOf(placed.transform), _door)) { Object.DestroyImmediate(placed); placed = null; }
                            if (placed != null) break;
                        }
                    }
                    if (placed == null) continue;
                    CoverPlaced++;
                    // 机・テーブルなら、上に物を載せて、椅子を添える
                    if (Regex.IsMatch(BaseName(placed.name.Replace("FPSurvival kit ", "")), "(?i)table|desk") && zone.Top.Length + zone.Chair.Length > 0) Furnish(placed, zone, hs);
                }

            // 2. 壁際の家具 → 3. 部屋の中のまとまり → 4. 壁の飾り・天井
            for (int phase = 0; phase < 3; phase++)
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    if (phase == 1) { PlaceSet(cat, x, z); continue; }
                    char c = At(x, z);
                    if (c != '.') continue;
                    if (!cat.TryGetValue(ZoneAt(x, z), out var zone)) continue;
                    var cell = BotKit.CellPos(x, z);
                    int hs = BotArena.Hash(cell);
                    bool nearOpening = false, nearCover = false;
                    for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                        {
                            char n = At(x + dx, z + dz);
                            if ((dx == 0 || dz == 0) && "dwxAE".IndexOf(n) >= 0) nearOpening = true;
                            if (n == 'l' || n == 't' || n == 'A' || n == 'E') nearCover = true;
                        }
                    bool usedWall = false;
                    foreach (var (dx, dz) in Dirs)
                    {
                        if (At(x + dx, z + dz) != '#') continue;
                        var wallDir = new Vector3(dx, 0f, -dz);
                        var face = cell + wallDir * (BotKit.Cell / 2f);
                        float halfRoom = WallHalf(x, z, dx, dz);   // この壁の面の、真ん中から左右に使える幅
                        int fh = BotArena.Hash(face);
                        // 壁際の家具
                        if (phase == 0 && !usedWall && !nearOpening && zone.Wall.Length > 0 && (fh % 1000) < zone.WallChance * 1000f)
                        {
                            var tp = Pick(zone.Wall, fh / 7);
                            if (tp != null)
                            {
                                var turn = WallTurn(tp, wallDir);
                                var sz = turn * tp.Size; float depth = Mathf.Abs(Mathf.Abs(wallDir.x) > 0.5f ? sz.x : sz.z), width = Mathf.Abs(Mathf.Abs(wallDir.x) > 0.5f ? sz.z : sz.x);
                                float maxDepth = _res[x, z] ? Mathf.Min(0.6f, zone.MaxWallDepth) : zone.MaxWallDepth;   // 通り道の脇は薄い物だけ
                                GameObject wgo = depth <= maxDepth && width / 2f <= halfRoom ? Clone(tp, turn, face - wallDir * (depth / 2f + 0.03f), fy, true, true) : null;
                                if (wgo != null)
                                {
                                    WallPlaced++; usedWall = true;
                                    // 低い棚・机・カウンターの上に小物
                                    var wb = BoundsOf(wgo.transform);
                                    if (zone.Top.Length > 0 && wb.size.y < 1.3f && Regex.IsMatch(BaseName(tp.T.name), "(?i)cabinet|drawer|counter|table|desk|closet|fridge|reception|bench") && fh % 3 != 0)
                                    {
                                        var tt = Pick(zone.Top, fh / 13);
                                        if (tt != null && Clone(tt, Quaternion.Euler(0f, fh % 4 * 90f, 0f), wb.center, wb.max.y, true, false) != null) TopPlaced++;
                                    }
                                }
                            }
                        }
                        // 壁の飾り（元の高さで、元の向きのまま壁に付ける）
                        else if (phase == 2 && !nearOpening && zone.Hang.Length > 0 && ((fh / 3) % 1000) < zone.HangChance * 1000f)
                        {
                            var tp = Pick(zone.Hang, fh / 11);
                            if (_id == "gallery" && tp != null && tp.T.name.StartsWith("gallery_art") && GalleryArt.Count > 0) tp = Get(GalleryArt[(_artNext++ * ArtStep()) % GalleryArt.Count]) ?? tp;
                            var hturn = tp != null && tp.Back.HasValue ? Quaternion.FromToRotation(tp.Back.Value, wallDir) : Quaternion.identity;
                            var hsz = hturn * (tp?.Size ?? Vector3.zero);
                            // 向きの情報が横向きの物（壁から突き出す）は 90 度回して壁に沿わせる
                            if (tp != null && Mathf.Abs(Mathf.Abs(wallDir.x) > 0.5f ? hsz.x : hsz.z) > 2f * Mathf.Abs(Mathf.Abs(wallDir.x) > 0.5f ? hsz.z : hsz.x))
                            { hturn = Quaternion.Euler(0f, 90f, 0f) * hturn; hsz = hturn * tp.Size; }
                            if (tp != null && tp.Back.HasValue && Mathf.Abs(Mathf.Abs(wallDir.x) > 0.5f ? hsz.z : hsz.x) / 2f <= halfRoom)
                            {
                                var turn = hturn;
                                var sz = hsz; float depth = Mathf.Abs(Mathf.Abs(wallDir.x) > 0.5f ? sz.x : sz.z);
                                float lift = _id == "gallery" && tp.T.name.StartsWith("painting") ? Mathf.Max(tp.Lift, 0.9f) : tp.Lift;   // 美術館の大きな絵は目の高さに
                                var go = Clone(tp, turn, face - wallDir * (depth / 2f + 0.01f), fy + Mathf.Clamp(lift, 0f, _height - tp.Size.y - 0.1f), false, false);
                                // 家具や他の飾りと重なるなら置かない（壁・幅木は除く）
                                if (go != null && _id == "gallery" && tp.T.name.StartsWith("painting"))
                                {
                                    // 天井の高い美術館では絵を大きく：1.6 倍にして、目の高さで壁にぴったり付ける
                                    // 元の絵は毎回ちがう大きさ（0.4〜1m）なので、横幅か高さの大きい方が 1.1m 前後になるようそろえる
                                    var ob = BoundsOf(go.transform);
                                    float big = Mathf.Max(ob.size.y, Mathf.Max(ob.size.x, ob.size.z));
                                    go.transform.localScale *= big > 0.05f ? Mathf.Clamp(1.1f / big, 1f, 2.4f) : 1f;
                                    var nb = BoundsOf(go.transform);
                                    float gap = Vector3.Dot(face - nb.center, wallDir) - Vector3.Dot(nb.extents, new Vector3(Mathf.Abs(wallDir.x), 0f, Mathf.Abs(wallDir.z)));
                                    go.transform.position += wallDir * (gap - 0.01f) + Vector3.up * (fy + 1.8f - nb.center.y);
                                }
                                if (go != null)
                                {
                                    Physics.SyncTransforms();
                                    var hb = BoundsOf(go.transform);
                                    // 下にも 0.3m 空きが要る（棚の上に乗ったように見えないように）
                                    bool clash = Physics.OverlapBox(hb.center - Vector3.up * 0.15f, hb.extents * 0.9f + Vector3.up * 0.15f, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                        .Any(o => o != null && !o.transform.IsChildOf(go.transform) && !o.name.StartsWith("FPSurvival kit wall") && !o.name.StartsWith("FPSurvival kit floor") && !o.name.StartsWith("FPSurvival kit ceiling"));
                                    if (clash) Object.DestroyImmediate(go); else { Hung++; _attached.Add(go.Pointer); HungForTest.Add((face, wallDir, BaseName(tp.T.name))); if (_id == "gallery" && (tp.T.name.StartsWith("painting") || tp.T.name.StartsWith("gallery_art")) && hb.size.y > 0.2f) { _pics.Add((go, hb, wallDir)); } }
                                }
                            }
                        }
                    }
                    // 天井のダクト・配管（通り道の向きに沿わせる）
                    if (phase == 2 && zone.Ceiling.Length > 0 && (hs / 13 % 1000) < zone.CeilChance * 1000f)
                    {
                        var tp = Pick(zone.Ceiling, hs / 17);
                        if (tp != null)
                        {
                            int runX = 0, runZ = 0;
                            for (int k = -3; k <= 3; k++) { if (BotKit.Walkable(At(x + k, z)) || At(x + k, z) == 'l') runX++; if (BotKit.Walkable(At(x, z + k)) || At(x, z + k) == 'l') runZ++; }
                            var turn = AlongTurn(tp, runZ > runX, 0);
                            var go = Clone(tp, turn, cell, fy + _height - tp.Size.y - 0.02f, false, false);
                            if (go != null) { Ceil++; _attached.Add(go.Pointer); }
                        }
                    }
                }
            if (id == "gallery") try { Sculptures(); } catch (Exception e) { BotMatch.Log("decor sculptures failed: " + e.Message); }
            // 絵の照明は最後に、残っている絵にだけ
            foreach (var (pg, pb, pw) in _pics) if (pg != null && pg.activeInHierarchy && BoundsOf(pg.transform).size.y > 0.2f) PictureLight(pg, pb, pw);
            _pics.Clear();
            try { Doors(id); } catch (Exception e) { BotMatch.Log("decor doors failed: " + e.Message); }
            try { CeilingRuns(id); } catch (Exception e) { BotMatch.Log("decor ceiling runs failed: " + e.Message); }
            if (id == "parking") try { ParkingBays(); } catch (Exception e) { BotMatch.Log("decor bays failed: " + e.Message); }
            try { Audit(); } catch (Exception e) { BotMatch.Log("decor audit failed: " + e.Message); }
            BotMatch.Log($"decor '{id}': doors {DoorsPlaced}, parking lines {BayLines}, ceiling runs {RunPieces}, dropped {RunDropped}, picture lights {PicLights}");
            int cells = 0; for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) if (BotKit.Walkable(At(x, z))) cells++;
            float per = 100f / Mathf.Max(1f, cells * BotKit.Cell * BotKit.Cell);
            BotMatch.Log($"decor '{id}': cover {CoverPlaced}/{CoverWanted}, sets {Sets}, wall furniture {WallPlaced}, wall items {Hung}, on top {TopPlaced}, chairs {Chairs}, ceiling {Ceil}; not on this floor: {Missing}");
            BotMatch.Log($"decor '{id}' per 100m2: wall-side {WallPlaced * per:0.0}, free {(CoverPlaced + Sets + Chairs) * per:0.0}, hung {Hung * per:0.0}, on top {TopPlaced * per:0.0}, ceiling {Ceil * per:0.0}");
            return true;
        }

        // 空けておく所：出入口の内側 2 マス、出現地点のまわり、部屋の出入口どうしを結ぶ最短の道
        static void Reserve(int w, int h)
        {
            _res = new bool[w, h]; _occ = new bool[w, h]; _door = new bool[w, h];
            bool In(int x, int z) => x >= 0 && z >= 0 && x < w && z < h;
            bool Room(char c) => c == '.' || c == 'A' || c == 'E' || c == 'l' || c == 't';
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, z);
                    if (c == 'd' || c == 'x')
                        foreach (var (dx, dz) in Dirs)
                            for (int k = 1; k <= 2; k++) { int nx = x + dx * k, nz = z + dz * k; if (!In(nx, nz) || !Room(At(nx, nz))) break; _res[nx, nz] = true; _door[nx, nz] = true; }
                    if (c == 'A' || c == 'E') for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (In(x + dx, z + dz)) _res[x + dx, z + dz] = _door[x + dx, z + dz] = true;
                    if (c == 'l' || c == 't') _occ[x, z] = true;
                }
            var rid = new int[w, h];
            for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) rid[x, z] = -1;
            int n = 0;
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    if (rid[x, z] >= 0 || !Room(At(x, z))) continue;
                    var cells = new List<(int, int)>(); var q = new Queue<(int, int)>(); q.Enqueue((x, z)); rid[x, z] = n;
                    while (q.Count > 0)
                    {
                        var (cx, cz) = q.Dequeue(); cells.Add((cx, cz));
                        foreach (var (dx, dz) in Dirs) { int nx = cx + dx, nz = cz + dz; if (In(nx, nz) && rid[nx, nz] < 0 && Room(At(nx, nz))) { rid[nx, nz] = n; q.Enqueue((nx, nz)); } }
                    }
                    var doors = cells.Where(p => Dirs.Any(d => { char o = At(p.Item1 + d.Item1, p.Item2 + d.Item2); return o == 'd' || o == 'x'; })).ToList();
                    for (int i = 0; i < doors.Count; i++)
                        for (int j = i + 1; j < doors.Count; j++)
                        {
                            // 最短の道（物の無い床だけを通る）
                            var prev = new Dictionary<(int, int), (int, int)>(); var bq = new Queue<(int, int)>(); bq.Enqueue(doors[i]); prev[doors[i]] = doors[i];
                            while (bq.Count > 0 && !prev.ContainsKey(doors[j]))
                            {
                                var (cx, cz) = bq.Dequeue();
                                foreach (var (dx, dz) in Dirs)
                                {
                                    var np = (cx + dx, cz + dz);
                                    if (!In(np.Item1, np.Item2) || prev.ContainsKey(np) || rid[np.Item1, np.Item2] != n) continue;
                                    char oc = At(np.Item1, np.Item2); if (oc == 'l' || oc == 't') continue;
                                    prev[np] = (cx, cz); bq.Enqueue(np);
                                }
                            }
                            if (!prev.ContainsKey(doors[j])) continue;
                            for (var p = doors[j]; ; p = prev[p]) { _res[p.Item1, p.Item2] = true; if (p == doors[i]) break; }
                        }
                    n++;
                }
        }

        // 部屋の中のまとまり：空けておく所でなく、まわり 1 マスに他の物・出入口・窓が無い床に
        static void PlaceSet(Dictionary<char, Zone> cat, int x, int z)
        {
            if (At(x, z) != '.' || _res[x, z] || _occ[x, z]) return;
            if (!cat.TryGetValue(ZoneAt(x, z), out var zone) || zone.Set.Length == 0) return;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nx = x + dx, nz = z + dz;
                    if (nx >= 0 && nz >= 0 && nx < _occ.GetLength(0) && nz < _occ.GetLength(1) && _occ[nx, nz]) return;
                    if ("dwx=".IndexOf(At(nx, nz)) >= 0) return;
                }
            var cell = BotKit.CellPos(x, z);
            int hs = BotArena.Hash(cell + new Vector3(0.37f, 0f, 0.71f));
            if ((hs / 19) % 1000 >= zone.SetFill * 1000f) return;
            // 部屋の長い向きにそろえる
            int runX = 0, runZ = 0;
            for (int k = -3; k <= 3; k++) { if (At(x + k, z) != '#') runX++; if (At(x, z + k) != '#') runZ++; }
            for (int k = 0; k < zone.Set.Length; k++)
            {
                var tp = Pick(zone.Set, hs / 23 + k);
                if (tp == null) return;
                GameObject go = null;
                foreach (var off in Offsets(0.4f)) if ((go = Clone(tp, AlongTurn(tp, runZ > runX, 0), cell + off, _fy, true, true)) != null) break;
                if (go == null) continue;
                if (BlocksPath(BoundsOf(go.transform), _res)) { Object.DestroyImmediate(go); continue; }
                _occ[x, z] = true; Sets++;
                if (Regex.IsMatch(BaseName(tp.T.name), "(?i)table|desk") && zone.Top.Length + zone.Chair.Length > 0) Furnish(go, zone, hs);
                return;
            }
        }

        // 壁の面の幅：隣のマスも同じ側が壁で床が続く限り広がる（柱の細い面から絵がはみ出さないように）
        static float WallHalf(int x, int z, int dx, int dz)
        {
            int ax = dz != 0 ? 1 : 0, az = dx != 0 ? 1 : 0;
            int Run(int s)
            {
                int k = 1;
                for (; k <= 3; k++)
                {
                    int cx = x + ax * k * s, cz = z + az * k * s;
                    char c = At(cx, cz);
                    if (!(c == '.' || c == 'l' || c == 't' || c == 'A' || c == 'E') || At(cx + dx, cz + dz) != '#') break;
                }
                return k - 1;
            }
            return (0.5f + Mathf.Min(Run(1), Run(-1))) * BotKit.Cell - 0.05f;
        }

        // 空けておく道のマスの真ん中（±0.25m）に掛かるか
        static bool BlocksPath(Bounds b, bool[,] keep)
        {
            for (int z = 0; z < keep.GetLength(1); z++)
                for (int x = 0; x < keep.GetLength(0); x++)
                {
                    if (!keep[x, z]) continue;
                    var c = BotKit.CellPos(x, z);
                    if (b.max.x > c.x - 0.25f && b.min.x < c.x + 0.25f && b.max.z > c.z - 0.25f && b.min.z < c.z + 0.25f) return true;
                }
            return false;
        }

        static bool KitShell(Collider o) => o.name.StartsWith("FPSurvival kit wall") || o.name.StartsWith("FPSurvival kit floor") || o.name.StartsWith("FPSurvival kit ceiling")
            || o.name.StartsWith("FPSurvival kit skirting") || o.name.StartsWith("FPSurvival kit door frame");
        static bool Room(char c) => c == '.' || c == 'A' || c == 'E' || c == 'l' || c == 't';

        // 出入口に、その階の扉を開けた形で立てる（横の壁に沿って部屋の側へ。当たりは無し）
        static void Doors(string id)
        {
            var tp = Get(id switch { "prison" => "Door_02", "parking" => "door", _ => "Door" });
            if (tp == null) return;
            float leaf = Mathf.Max(tp.Size.x, tp.Size.z);
            if (leaf > 1.4f || leaf < 0.6f) return;
            int w = _plan[0].Length, h = _plan.Length;
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    if (At(x, z) != 'd') continue;
                    int hs = BotArena.Hash(BotKit.CellPos(x, z));
                    // 通る向き：その向きの先が部屋の床
                    foreach (var (px, pz) in new[] { (0, 1), (0, -1), (1, 0), (-1, 0) }.OrderBy(d => (hs + d.Item1 * 3 + d.Item2 * 5) % 4))
                    {
                        if (!Room(At(x + px, z + pz))) continue;
                        // 蝶番の側：横が壁
                        var sides = new[] { (pz, px), (-pz, -px) }.Where(s => At(x + s.Item1, z + s.Item2) == '#').ToArray();
                        if (sides.Length == 0) continue;
                        var (sx, sz) = sides[hs % sides.Length];
                        var c = BotKit.CellPos(x, z);
                        var pW = BotKit.CellPos(x + px, z + pz) - c; pW.y = 0f; pW.Normalize();
                        var sW = BotKit.CellPos(x + sx, z + sz) - c; sW.y = 0f; sW.Normalize();
                        var at = c + sW * (BotKit.Cell / 2f - 0.09f) + pW * (BotKit.Cell / 2f + leaf / 2f + 0.03f);
                        var go = Clone(tp, AlongTurn(tp, Mathf.Abs(pW.z) > 0.5f, 0), at, _fy, false, false);
                        if (go == null) break;
                        Physics.SyncTransforms();
                        var b = BoundsOf(go.transform);
                        bool clash = Physics.OverlapBox(b.center, b.extents * 0.9f, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(o => o != null && !o.transform.IsChildOf(go.transform) && !KitShell(o));
                        if (clash) Object.DestroyImmediate(go); else { DoorsPlaced++; _attached.Add(go.Pointer); }
                        break;
                    }
                }
        }

        // 最後の点検：現実にありえない置き方を直す
        //   ・床に置く物が浮いている → 真下の床か台の上まで下ろす
        //   ・壁や柱にめり込んでいる → 取り除く
        //   ・背の高い物どうし（車・棚など）が重なっている → 後から置いた方を取り除く
        static readonly Regex Structural = new("^FPSurvival kit (wall|low wall|floor|ceiling|skirting|door frame|window|paint|picture light|trim|lamp|exposed|exit|gallery models)");
        static readonly Regex Surface = new("(?i)table|desk|counter|shelf|cabinet|stand|drawer|closet|rack|bench|box|crate|pallet|reception|locker|fridge");
        static void Audit()
        {
            var items = new List<(GameObject go, Bounds b)>();
            for (int i = 0; i < _root.transform.childCount; i++)
            {
                var ch = _root.transform.GetChild(i);
                if (ch == null || !ch.gameObject.activeSelf || !_placed.Contains(ch.gameObject.Pointer) || _attached.Contains(ch.gameObject.Pointer) || Structural.IsMatch(ch.name)) continue;
                var b = BoundsOf(ch);
                if (b.size == Vector3.zero || b.min.y - _fy > 1.6f) continue;   // 高い所の物は壁・天井に付いた物
                items.Add((ch.gameObject, b));
            }
            var gone = new HashSet<int>();
            Physics.SyncTransforms();
            // めり込み
            for (int i = 0; i < items.Count; i++)
            {
                var (go, b) = items[i];
                var half = new Vector3(Mathf.Max(0.02f, b.extents.x - 0.12f), Mathf.Max(0.02f, b.extents.y - 0.12f), Mathf.Max(0.02f, b.extents.z - 0.12f));
                var hit = Physics.OverlapBox(b.center, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .FirstOrDefault(c => c != null && !c.transform.IsChildOf(go.transform) && c.name.StartsWith("FPSurvival kit wall") && !c.name.StartsWith("FPSurvival kit wall item"));
                if (hit != null) { if (Embedded++ < 8) BotMatch.Log($"decor audit: '{go.name}' in a wall -> removed"); gone.Add(i); }
            }
            // 背の高い物どうしの重なり
            // 小さい物が大きい物（車など。机・棚は除く：椅子や上の物があってよい）の中に入っている
            for (int i = 0; i < items.Count; i++)
            {
                var a = items[i].b;
                for (int j = 0; j < items.Count && !gone.Contains(i); j++)
                {
                    if (j == i || gone.Contains(j)) continue;
                    var c = items[j].b;
                    if (c.size.x * c.size.z <= a.size.x * a.size.z || Surface.IsMatch(items[j].go.name)) continue;
                    bool inside = a.center.x > c.min.x + 0.05f && a.center.x < c.max.x - 0.05f && a.center.z > c.min.z + 0.05f && a.center.z < c.max.z - 0.05f;
                    float yo = Mathf.Min(a.max.y, c.max.y) - Mathf.Max(a.min.y, c.min.y);
                    if (inside && yo > 0.15f) { if (Overlapped++ < 12) BotMatch.Log($"decor audit: '{items[i].go.name}' inside '{items[j].go.name}' -> removed"); gone.Add(i); }
                }
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (gone.Contains(i) || items[i].b.size.y < 0.95f) continue;
                for (int j = 0; j < i; j++)
                {
                    if (gone.Contains(j) || items[j].b.size.y < 0.95f) continue;
                    var a = items[i].b; var c = items[j].b;
                    float ox = Mathf.Min(a.max.x, c.max.x) - Mathf.Max(a.min.x, c.min.x), oz = Mathf.Min(a.max.z, c.max.z) - Mathf.Max(a.min.z, c.min.z);
                    float oy = Mathf.Min(a.max.y, c.max.y) - Mathf.Max(a.min.y, c.min.y);
                    if (ox <= 0.1f || oz <= 0.1f || oy <= 0.1f) continue;
                    float small = Mathf.Min(a.size.x * a.size.z, c.size.x * c.size.z);
                    if (ox * oz > 0.2f * small) { if (Overlapped++ < 8) BotMatch.Log($"decor audit: '{items[i].go.name}' overlaps '{items[j].go.name}' -> removed"); gone.Add(i); break; }
                }
            }
            foreach (var i in gone) { items[i].go.SetActive(false); Object.Destroy(items[i].go); }
            // 浮いている物を下ろす
            for (int i = 0; i < items.Count; i++)
            {
                if (gone.Contains(i)) continue;
                var (go, b) = items[i];
                // 支え：床か、机・棚などの上だけ（車や箱の角の上に乗せたままにしない）
                float sup = _fy;
                for (int j = 0; j < items.Count; j++)
                {
                    if (j == i || gone.Contains(j)) continue;
                    var s = items[j].b;
                    // 机・棚などの上か、ちょうどその上に載っている物
                    if (!Surface.IsMatch(items[j].go.name) && Mathf.Abs(s.max.y - b.min.y) > 0.06f) continue;
                    if (s.max.y <= b.min.y + 0.08f && s.max.y > sup && b.center.x > s.min.x && b.center.x < s.max.x && b.center.z > s.min.z && b.center.z < s.max.z) sup = s.max.y;
                }
                float gap = b.min.y - sup;
                if (gap > 0.05f)
                {
                    go.transform.position -= Vector3.up * (gap - 0.005f);
                    if (Lowered++ < 12) BotMatch.Log($"decor audit: '{go.name}' floated {gap:0.00}m -> lowered");
                    // 下ろした先が他の物の中なら取り除く
                    var nb = BoundsOf(go.transform);
                    for (int j = 0; j < items.Count; j++)
                    {
                        if (j == i || gone.Contains(j) || Surface.IsMatch(items[j].go.name)) continue;
                        var c = items[j].b;
                        if (nb.center.x > c.min.x && nb.center.x < c.max.x && nb.center.z > c.min.z && nb.center.z < c.max.z && nb.min.y < c.max.y - 0.1f)
                        { BotMatch.Log($"decor audit: '{go.name}' lowered into '{items[j].go.name}' -> removed"); go.SetActive(false); Object.Destroy(go); gone.Add(i); break; }
                    }
                }
            }
            // 撃ち合いの邪魔になる物を除く（隠れるのに使える物は残す）
            Clutter(items, gone);
            BotMatch.Log($"decor audit: lowered {Lowered}, in walls {Embedded}, overlaps {Overlapped}, clutter {Cluttered} (of {items.Count})");
        }

        //   残す：隠れられる大きさ（高さ 0.85m 以上・幅 0.9m 以上：車・机・棚・木箱）、壁ぎわの物、机のそばの椅子、台の上の物
        //   除く：部屋の中ほどにある小物（つまずく・弾は防げない）、細く高い物（植木・柱状の物：視界だけ遮る）、出入口・出撃地点のそばの物
        public static int Cluttered;
        static readonly Regex ChairName = new("(?i)chair|stool|recliner");
        static void Clutter(List<(GameObject go, Bounds b)> items, HashSet<int> gone)
        {
            Physics.SyncTransforms();
            var tables = items.Where((x, i) => !gone.Contains(i) && Surface.IsMatch(x.go.name)).Select(x => x.b).ToList();
            for (int i = 0; i < items.Count; i++)
            {
                if (gone.Contains(i)) continue;
                var (go, b) = items[i];
                if (b.min.y - _fy > 0.3f) continue;   // 机・棚・台の上の物
                bool cover = !Regex.IsMatch(go.name, "(?i)plant") &&   // 植木は弾が抜ける
                    (b.size.y >= 0.6f && Mathf.Max(b.size.x, b.size.z) >= 0.9f      // しゃがめば隠れられる机の高さから
                    || b.size.y >= 1.6f && Mathf.Max(b.size.x, b.size.z) >= 0.5f);   // 柱・ロッカー：立って隠れられる
                // 上に物が載っている台（彫刻の台座など）は展示として残す
                bool carries = items.Where((x, j) => j != i && !gone.Contains(j)).Any(x => Mathf.Abs(x.b.min.y - b.max.y) < 0.08f && b.Contains(new Vector3(x.b.center.x, b.center.y, x.b.center.z)));
                // 出入口・出撃地点のそば（通り道）
                bool atDoor = false;
                for (float fx = b.min.x; fx <= b.max.x + 0.01f && !atDoor; fx += Mathf.Max(0.3f, b.size.x / 3f))
                    for (float fz = b.min.z; fz <= b.max.z + 0.01f && !atDoor; fz += Mathf.Max(0.3f, b.size.z / 3f))
                    {
                        int gx = Mathf.FloorToInt((fx - BotKit.Origin.x) / BotKit.Cell), gz = Mathf.FloorToInt(-(fz - BotKit.Origin.z) / BotKit.Cell);
                        // 小物：出入口・出撃地点のそば 2 マス。隠れられる大きな物：出入口のすぐ前のマスだけ（車や机で通り道をふさがない）
                        if (!cover) { if (gx >= 0 && gz >= 0 && gx < _door.GetLength(0) && gz < _door.GetLength(1) && _door[gx, gz]) atDoor = true; }
                        else foreach (var (dx, dz) in Dirs) { char nc = At(gx + dx, gz + dz); if (At(gx, gz) == 'd' || nc == 'd' || nc == 'A' || nc == 'E') atDoor = true; }
                    }
                string why = null;
                if (atDoor) why = "by a doorway";
                else if (!cover && !carries)
                {
                    // 壁ぎわ（0.35m 以内に壁）なら邪魔にならない
                    var probe = new Vector3(b.extents.x + 0.35f, Mathf.Max(0.05f, b.extents.y * 0.5f), b.extents.z + 0.35f);
                    bool byWall = Physics.OverlapBox(b.center, probe, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Any(c => c != null && c.name.StartsWith("FPSurvival kit wall") && !c.name.StartsWith("FPSurvival kit wall item"));
                    bool atTable = ChairName.IsMatch(go.name) && tables.Any(tb => { var e = tb; e.Expand(new Vector3(1.0f, 0f, 1.0f)); return e.Contains(new Vector3(b.center.x, e.center.y, b.center.z)); });
                    if (!byWall && !atTable) why = b.size.y >= 0.85f ? "thin and tall in the open" : "small in the open";
                }
                if (why == null) continue;
                // 上に載っている物もいっしょに
                for (int j = 0; j < items.Count; j++)
                    if (j != i && !gone.Contains(j) && Mathf.Abs(items[j].b.min.y - b.max.y) < 0.08f && b.Contains(new Vector3(items[j].b.center.x, b.center.y, items[j].b.center.z)))
                    { items[j].go.SetActive(false); Object.Destroy(items[j].go); gone.Add(j); }
                if (Cluttered++ < 15) BotMatch.Log($"decor clutter: '{go.name}' {b.size:F1} {why} -> removed");
                go.SetActive(false); Object.Destroy(go); gone.Add(i);
            }
        }

        // 天井の配管・ダクト：部屋ごとに長い向きへ、元の階の部品を端から端までつなげる（影は落とさない）
        //   オフィス：真ん中に換気ダクト、壁寄りに赤いスプリンクラー配管（吊り天井の無い部屋）。刑務所：ダクト。駐車場：配管 2 本
        static void CeilingRuns(string id)
        {
            var lines = id switch
            {
                "office" => new[] { ("SM_Ventilation_Stack01_LOD0", 0f, "SOLP"), ("SM_Firefighting_pipes_01a3", 0.42f, "SOLP") },
                "prison" => new[] { ("Duct_SM", 0f, "CH"), ("Duct_SM", 0.4f, "SX") },
                "parking" => new[] { ("Pipe_3m", -0.44f, "DP"), ("Pipe_3m", 0.44f, "DP") },   // 壁ぎわの天井に沿って
                _ => null,
            };
            if (lines == null) return;
            int w = _plan[0].Length, h = _plan.Length;
            var seen = new bool[w, h];
            for (int z0 = 0; z0 < h; z0++)
                for (int x0 = 0; x0 < w; x0++)
                {
                    if (seen[x0, z0] || !Room(At(x0, z0))) continue;
                    // 部屋（つながった床）と、その外枠
                    var cells = new List<(int, int)>(); var q = new Queue<(int, int)>(); q.Enqueue((x0, z0)); seen[x0, z0] = true;
                    int minX = x0, maxX = x0, minZ = z0, maxZ = z0;
                    while (q.Count > 0)
                    {
                        var (cx, cz) = q.Dequeue(); cells.Add((cx, cz));
                        minX = Math.Min(minX, cx); maxX = Math.Max(maxX, cx); minZ = Math.Min(minZ, cz); maxZ = Math.Max(maxZ, cz);
                        foreach (var (dx, dz) in Dirs) { int nx = cx + dx, nz = cz + dz; if (nx >= 0 && nz >= 0 && nx < w && nz < h && !seen[nx, nz] && Room(At(nx, nz))) { seen[nx, nz] = true; q.Enqueue((nx, nz)); } }
                    }
                    char zone = ZoneAt(cells[cells.Count / 2].Item1, cells[cells.Count / 2].Item2);
                    bool alongX = maxX - minX >= maxZ - minZ;
                    var a = BotKit.CellPos(minX, minZ); var b = BotKit.CellPos(maxX, maxZ);
                    var mid = (a + b) / 2f;
                    float halfW = (alongX ? Mathf.Abs(a.z - b.z) : Mathf.Abs(a.x - b.x)) / 2f + BotKit.Cell / 2f;
                    var dir = alongX ? Vector3.right : Vector3.forward;
                    var across = alongX ? Vector3.forward : Vector3.right;
                    float len = (alongX ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.z - a.z)) + BotKit.Cell - 0.3f;
                    foreach (var (name, off, zonesOk) in lines)
                    {
                        if (zonesOk.IndexOf(zone) < 0) continue;
                        var tp = Get(name);
                        if (tp == null) continue;
                        float piece = Mathf.Max(tp.Size.x, tp.Size.z);
                        if (piece < 0.5f || halfW < 1.4f) continue;
                        int n = Mathf.FloorToInt(len / piece);
                        if (n < 3) continue;   // 1〜2 本だけの配管は途切れて浮いて見えるので付けない
                        var start = mid - dir * (n * piece / 2f) + across * (off * halfW * 2f * (off >= 0f ? 1f : 1f));
                        for (int i = 0; i < n; i++)
                        {
                            var at = start + dir * (piece * (i + 0.5f));
                            // 柱や壁の中なら飛ばす
                            int gx = Mathf.FloorToInt((at.x - BotKit.Origin.x) / BotKit.Cell), gz = Mathf.FloorToInt(-(at.z - BotKit.Origin.z) / BotKit.Cell);
                            if (!Room(At(gx, gz)) && At(gx, gz) != 'd') continue;
                            var go = Clone(tp, AlongTurn(tp, !alongX, 0), at, _fy + _height - tp.Size.y - 0.03f, false, false);
                            if (go == null) continue;
                            // 縦に立った配管（部品の向きが違う物）は天井から垂れ下がって見えるので除く
                            var gb = BoundsOf(go.transform);
                            if (gb.size.y > Mathf.Max(gb.size.x, gb.size.z) || gb.size.y > 0.6f) {   // 縦・斜めの配管（天井から垂れ下がって見える）
                                 if (RunDropped++ < 3) BotMatch.Log($"decor run dropped '{name}' size {gb.size:F1} min {gb.min.y - _fy:F1}"); go.SetActive(false); Object.Destroy(go); continue; }
                            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            RunPieces++; _attached.Add(go.Pointer);
                        }
                    }
                }
        }

        // 美術館の絵の照明：絵の上・手前の天井から、絵へ向けた小さなスポット（影なし）
        static void PictureLight(GameObject pic, Bounds hb, Vector3 wallDir)
        {
            var go = new GameObject("FPSurvival kit picture light");
            go.transform.SetParent(_root.transform, true);
            go.transform.position = new Vector3(hb.center.x, _fy + _height - 0.15f, hb.center.z) - wallDir * 1.4f;
            go.transform.rotation = Quaternion.LookRotation(hb.center - go.transform.position);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.spotAngle = 38f; l.innerSpotAngle = 18f; l.range = 6f; l.intensity = 9f;
            l.color = new Color(1f, 0.9f, 0.75f); l.shadows = LightShadows.None;
            PicLights++;
        }

        // 駐車場の区画：壁際に 2.5m 毎の白線と、区画ごとの車止め
        static void ParkingBays()
        {
            if (BotKit.Trim == null) return;
            var paint = new Material(BotKit.Trim) { name = "FPSurvival kit paint" };
            var white = new Color(0.82f, 0.82f, 0.78f); paint.color = white; if (paint.HasProperty("_BaseColor")) paint.SetColor("_BaseColor", white);
            var stop = Get("Limiter");
            int w = _plan[0].Length, h = _plan.Length;
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    if (ZoneAt(x, z) != 'P' || !Room(At(x, z))) continue;
                    foreach (var (dx, dz) in Dirs)
                    {
                        if (At(x + dx, z + dz) != '#') continue;
                        bool open = true;
                        for (int k = 0; k <= 2; k++) if (!Room(At(x - dx * k, z - dz * k))) open = false;
                        if (!open) continue;
                        var wallDir = new Vector3(dx, 0f, -dz);
                        var face = BotKit.CellPos(x, z) + wallDir * (BotKit.Cell / 2f);
                        var a = new Vector3(Mathf.Abs(wallDir.z), 0f, Mathf.Abs(wallDir.x));
                        float u = Vector3.Dot(face, a), u0 = u - BotKit.Cell / 2f, u1 = u + BotKit.Cell / 2f;
                        for (float un = Mathf.Ceil(u0 / 2.5f) * 2.5f; un < u1; un += 2.5f)
                        {
                            var p = face + a * (un - u);
                            BotKit.Box("paint", p - a * 0.05f + Vector3.up * 0.001f, p + a * 0.05f - wallDir * 4.4f + Vector3.up * 0.012f, paint, false);
                            BayLines++;
                        }
                        if (stop != null)
                            for (float ub = Mathf.Ceil((u0 - 1.25f) / 2.5f) * 2.5f + 1.25f; ub < u1; ub += 2.5f)
                                if (ub >= u0) Clone(stop, AlongTurn(stop, a.z > 0.5f, 0), face + a * (ub - u) - wallDir * 0.75f, _fy, false, true);
                    }
                }
        }

        static IEnumerable<Vector3> Offsets(float max)
        {
            yield return Vector3.zero;
            for (float r = 0.4f; r <= max + 0.01f; r += 0.4f)
                foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }) yield return d * r;
        }

        // 机の上の物と椅子
        static void Furnish(GameObject desk, Zone zone, int hs)
        {
            var b = BoundsOf(desk.transform);
            int n = 0;
            if (zone.Top.Length > 0)
            {
                var spots = new[] { new Vector2(-0.25f, -0.2f), new Vector2(0.25f, 0.2f), new Vector2(0.25f, -0.25f), new Vector2(-0.25f, 0.25f) };
                int count = 2 + hs % 2;
                for (int i = 0; i < count; i++)
                {
                    var tp = Pick(zone.Top, hs / 5 + i * 3);
                    if (tp == null) break;
                    var s = spots[(hs + i) % spots.Length];
                    var at = new Vector3(b.center.x + s.x * b.size.x, 0f, b.center.z + s.y * b.size.z);
                    var go = Clone(tp, Quaternion.Euler(0f, (hs + i * 90) % 4 * 90f, 0f), at, b.max.y, true, false);
                    if (go != null) { TopPlaced++; n++; }
                }
            }
            if (zone.Chair.Length > 0)
            {
                // 長い辺の両側に 1 脚ずつ（入らなければ置かない）
                bool longX = b.size.x >= b.size.z;
                var side = longX ? Vector3.forward : Vector3.right;
                float off = (longX ? b.extents.z : b.extents.x) + 0.35f;
                for (int i = 0; i < 2; i++)
                {
                    var tp = Pick(zone.Chair, hs + i);
                    if (tp == null) break;
                    var dir = i == 0 ? side : -side;
                    var turn = tp.Back.HasValue ? Quaternion.FromToRotation(tp.Back.Value, dir) : Quaternion.Euler(0f, (hs + i) % 4 * 90f, 0f);
                    var cp = b.center + dir * off;
                    int cx = Mathf.FloorToInt((cp.x - BotKit.Origin.x) / BotKit.Cell), cz = Mathf.FloorToInt(-(cp.z - BotKit.Origin.z) / BotKit.Cell);
                    if (cx < 0 || cz < 0 || cx >= _res.GetLength(0) || cz >= _res.GetLength(1) || _res[cx, cz] || At(cx, cz) != '.') continue;   // 通り道に椅子を出さない
                    if (Clone(tp, turn, cp, _fy, true, true, desk.transform) != null) Chairs++;
                }
            }
        }
    }
}

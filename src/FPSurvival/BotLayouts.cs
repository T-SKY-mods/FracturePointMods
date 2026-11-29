using System.Collections.Generic;
using UnityEngine;

namespace FPSurvival
{
    // エンドレスの階をチームデスマッチ用に作り直す設計（seed を決めて形を固定してあるので、座標で決められる）。
    // 考え方（CoD の 3 本道）：
    //   ・両チームの出現地点は地図の両端。真ん中を通る道と、左右の回り道の 3 本で行き来できるようにする（薄い壁を抜いて回り道を作る）
    //   ・遠い行き止まり（長い廊下の先・小部屋の奥）はふさいで、広すぎない範囲（端から端まで 40〜55m）にする
    //   ・長く見通せる廊下には、途中に低い物・高い物を互い違いに置いて、撃ち合いを区切る
    //   ・出現地点の前には、出てすぐ隠れられる物を置く
    public static class BotLayouts
    {
        public sealed class Opening { public string Name; public Vector3 At; public bool AlongX; public float Width = 2.2f, MaxLen = 6.5f, MinHeight = 1.8f; }
        public sealed class Cover { public char Kind; public Vector3 At; public bool AlongZ; }
        public sealed class Layout
        {
            public Vector3 Ally, Enemy;
            public float MinX = -999f, MaxX = 999f, MinZ = -999f, MaxZ = 999f;   // 遊ぶ範囲（この外の床は出現・うろつきに使わない）
            public bool InArea(Vector3 p) => p.x >= MinX && p.x <= MaxX && p.z >= MinZ && p.z <= MaxZ;
            public void Area(float x1, float x2, float z1, float z2) { MinX = x1; MaxX = x2; MinZ = z1; MaxZ = z2; }
            public readonly List<Opening> Openings = new();
            public readonly List<(Vector3 a, Vector3 b)> Blocks = new();
            // 遮蔽物に使う家具：記号、名前の型、高さの範囲（L 低い物、T 高い物、W 長い物）
            public readonly List<(char key, string pattern, float lo, float hi)> Props = new();
            public readonly List<Cover> Cover = new();
            public void Open(string name, float x, float z, bool alongX, float width = 2.2f, float minHeight = 1.8f) => Openings.Add(new Opening { Name = name, At = new Vector3(x, 0f, z), AlongX = alongX, Width = width, MinHeight = minHeight });
            public void Block(float x1, float z1, float x2, float z2) => Blocks.Add((new Vector3(x1, 0f, z1), new Vector3(x2, 0f, z2)));
            public void C(char kind, float x, float z, bool alongZ = false) => Cover.Add(new Cover { Kind = kind, At = new Vector3(x, 0f, z), AlongZ = alongZ });
        }

        public static Layout For(string id) => id switch
        {
            "office" => Office(),
            "prison" => Prison(),
            "gallery" => Gallery(),
            "parking" => Parking(),
            _ => null,
        };

        // オフィス（location 0、seed 202）：西の受付（味方）→ 廊下 → 中央の休憩室 → 北の長い廊下 → 北東の倉庫・休憩室（敵）。
        //   回り道：北の廊下と北の休憩室の間のブラインドの壁、廊下と東の受付の間を抜く（3 本の道）。南の長い行き止まりの廊下・北の小部屋はふさぐ
        static Layout Office()
        {
            var l = new Layout { Ally = new Vector3(-8.5f, 0f, 0f), Enemy = new Vector3(27f, 0f, 14f) };
            l.Area(-13f, 35f, -9f, 18f);
            l.Props.Add(('L', "^(Sofa|ReceptionTable|TableRound|TableWorkingDouble|Cabinet|FileCabinet|TrashBin)", 0.5f, 1.3f));
            l.Props.Add(('T', "^(Rack|Cupboard|LockerRoomA|WaterCooler)", 1.5f, 2.6f));
            l.Open("blinds", 19.2f, 10.6f, false, 2.8f);
            l.Open("reception", 15.4f, 7.2f, false, 2.0f);
            l.Open("column", 29.2f, 10.5f, false, 1.6f);
            l.Block(6.0f, -8.5f, 9.2f, -8.5f);
            l.Block(12.0f, 17.6f, 14.6f, 17.6f);
            l.Block(25.4f, 17.6f, 27.9f, 17.6f);
            l.C('L', 0.5f, -4.4f);
            l.C('L', 6.0f, 4.5f);
            l.C('L', 13.5f, 9.8f);
            l.C('T', 22.5f, 8.4f);
            l.C('L', 20.5f, 4.0f);
            l.C('T', 24.0f, 12.5f, true);
            l.C('L', 17.0f, 14.0f);
            return l;
        }

        // 刑務所（location 3、seed 202）：西の厨房（味方）→ 食堂（テーブルが並ぶ 25×19m の広間）→ 東の通路 → 北への廊下 → 独房の棟（敵）。
        //   回り道：厨房と食堂の南側の棚を抜く（食堂の南の壁沿いの道）、東の通路と北の監視所のまわりの壁を抜く（廊下を通らない道）
        static Layout Prison()
        {
            var l = new Layout { Ally = new Vector3(11f, 0f, -7f), Enemy = new Vector3(43f, 0f, 33f) };
            l.Area(5f, 53f, -17f, 45f);
            l.Props.Add(('L', "^(Table|Bench|Trolley|GarbageBin)", 0.6f, 1.3f));
            l.Props.Add(('T', "^(Locker|Shelf)", 1.6f, 2.6f));
            l.Open("kitchen south", 15.5f, -14.8f, true, 2.0f);
            l.Open("guard post", 45.2f, 4.7f, false, 3.0f);
            l.Open("checkpoint", 44.3f, 1.5f, true, 6.0f, 0.4f);
            l.Open("corridor door", 46.2f, 17.45f, false, 1.8f);
            l.Block(52f, -1.8f, 52f, 4.9f);
            l.Block(36.9f, 44f, 49.4f, 44f);
            l.C('L', 18.5f, -4f);
            l.C('T', 38f, -2f, true);
            l.C('L', 47f, 1.5f);
            l.C('L', 43.2f, 9f);
            l.C('T', 46f, 14.5f, true);
            l.C('L', 43f, 20f);
            l.C('L', 41f, 27f);
            l.C('L', 46f, 28.5f);
            return l;
        }

        // ギャラリー（location 1、seed 202）：南の大広間（味方）→ 仕切りのある幅 7m・長さ 24m の廊下 → 北の大広間（敵）。
        //   廊下の中ほどに背の高い物を並べて、左右 2 本の道に分ける。北の広間から西の倉庫への道はふさぐ
        static Layout Gallery()
        {
            var l = new Layout { Ally = new Vector3(3.5f, 0f, 9f), Enemy = new Vector3(3.5f, 0f, 53f) };
            l.Area(-8f, 24f, -8f, 58.5f);
            l.Props.Add(('L', "^(PlasticCover|stand|ReceptionTable|Sofa|BoxBigOpenA)", 0.5f, 1.3f));
            l.Props.Add(('T', "^(Horus|Moai|VendingMachine|stand)", 1.5f, 3.2f));
            l.Block(-6.8f, 46.0f, -6.8f, 55.0f);
            l.C('T', 3.8f, 24.5f, true);
            l.C('T', 3.8f, 30.5f, true);
            l.C('T', 3.8f, 38.5f, true);
            l.C('L', 1.5f, 34.5f);
            l.C('L', 6.0f, 27.5f);
            l.C('L', 0.0f, 16.0f);
            l.C('L', 8.0f, 13.0f);
            l.C('L', 0.0f, 47.0f);
            l.C('L', 8.0f, 49.5f);
            l.C('T', 10.5f, 8.0f, true);
            l.C('T', -3.5f, 52.0f, true);
            return l;
        }

        // 駐車場（location 2、seed 202）：西の物置（味方）→ 短い通路 → 36×18m の駐車場（車が 2 列）→ 東の通路（敵）。
        //   真ん中の通路（車の列の間）は端から端まで見通せるので、低い物を互い違いに置いて区切る。車の列の外側が左右の回り道
        static Layout Parking()
        {
            var l = new Layout { Ally = new Vector3(40f, 0f, -5f), Enemy = new Vector3(95f, 0f, -3f) };
            l.Area(35f, 102f, -13f, 7f);
            l.Props.Add(('L', "^(barrel|Barrel|TableRound|Cone)", 0.6f, 1.3f));
            l.Props.Add(('T', "^(Rack|Locker|LockerRoom|FileCabinet)", 1.4f, 2.6f));
            l.C('L', 62f, -2.2f);
            l.C('T', 70f, -4.2f);
            l.C('L', 77f, -1.8f);
            l.C('T', 84f, -3.6f);
            l.C('L', 57.5f, -4.8f);
            l.C('L', 88.5f, -1.5f);
            return l;
        }
    }
}

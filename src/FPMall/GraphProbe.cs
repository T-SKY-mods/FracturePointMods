using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppDungeonArchitect.Builders.Snap;
using Il2CppDungeonArchitect.Frameworks.Snap;
using UnityEngine;

namespace FPMall
{
    // 調査（autotest -Dev -Scenario mallgraph、FP_MALL_CHANCE=0）：オフィスの文法（どのカテゴリが何回・どこにつながるか）と、
    //   実際に作った階でどの部品のどのつなぎ目同士がつながったかを記録する。部品の割り当て（5-1）を決めるため
    public static class GraphProbe
    {
        public static void Register() { TestMode.ExternalScenarios["mallgraph"] = Steps; TestMode.ExternalScenarios["mallstart"] = StartSteps; }
        // 開始部屋だけ・開始部屋以外だけを差し替えて、生成器が置けるか（部品の数）を見る
        static List<(string, Action)> StartSteps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4);
            s.Add(("start run", () => { if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun(); }));
            Wait(s, 18);
            s.Add(("ride up", () => { var el = Start; if (el != null) el.MoveToNextFloor(); }));
            Wait(s, 20);
            s.Add(("bounds", () =>
            {
                try
                {
                    var cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
                    if (_orig == null) { _orig = cfg.Modules.ToArray().ToList(); Kit.Build(cfg); }
                    foreach (var m in _orig.Take(30)) { var b = Il2CppDungeonArchitect.Frameworks.Snap.SnapUtils.GetSnapModuleBounds(m.module); Log($"bounds game [{m.category}] {m.module.name}: center {m.module.transform.InverseTransformPoint(b.center):F1} size {b.size:F1} active {m.module.activeInHierarchy}"); }
                    foreach (var kv in Kit.ByCategory) foreach (var g in kv.Value) { var b = Il2CppDungeonArchitect.Frameworks.Snap.SnapUtils.GetSnapModuleBounds(g); Log($"bounds kit [{kv.Key}] {g.name}: center {g.transform.InverseTransformPoint(b.center):F1} size {b.size:F1}"); }
                }
                catch (Exception e) { Log("bounds failed: " + e); }
            }));
            var cases = new List<(string name, Func<SnapConfig, List<SnapModuleEntry>> make)>();
            cases.Add(("game only", c => _orig.Select(m => new SnapModuleEntry { category = m.category, module = m.module }).ToList()));
            foreach (var off in new[] { 0f, 0.93f, 1.6f, 2.5f, -1.26f })
                cases.Add(($"start room only, elevator offset {off}", c => { var l = _orig.Where(m => m.category != "Reception").Select(m => new SnapModuleEntry { category = m.category, module = m.module }).ToList(); l.Add(new SnapModuleEntry { category = "Reception", module = Kit.StartRoomTest(off) }); return l; }));
            foreach (var cat in new[] { "Corridor_Straight", "Corridor", "Office_Medium", "Office_Thin" })
                cases.Add(($"kit {cat} only", c => { var l = _orig.Where(m => m.category != cat).Select(m => new SnapModuleEntry { category = m.category, module = m.module }).ToList(); foreach (var g in Kit.ByCategory[cat]) l.Add(new SnapModuleEntry { category = cat, module = g }); return l; }));
            cases.Add(("kit all but Reception", c => { var l = _orig.Where(m => !Kit.ByCategory.ContainsKey(m.category) || m.category == "Reception").Select(m => new SnapModuleEntry { category = m.category, module = m.module }).ToList(); foreach (var kv in Kit.ByCategory) if (kv.Key != "Reception") foreach (var g in kv.Value) l.Add(new SnapModuleEntry { category = kv.Key, module = g }); return l; }));
            foreach (var cs in cases)
                foreach (var seed in new[] { 11, 222 })
                {
                    var c0 = cs; int sd = seed;
                    s.Add(("case " + c0.name, () =>
                    {
                        try
                        {
                            var cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
                            if (_orig == null) { _orig = cfg.Modules.ToArray().ToList(); Kit.Build(cfg); }
                            var list = c0.make(cfg);
                            var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SnapModuleEntry>(list.Count);
                            for (int i = 0; i < list.Count; i++) arr[i] = list[i];
                            cfg.Modules = arr;
                            var d = Start.LevelBuilder; d.SetSeed(sd); d.Build();
                        }
                        catch (Exception e) { Log("case failed: " + e); }
                    }));
                    s.Add(("count " + c0.name, () =>
                    {
                        var lp = Start.levelParent; var names = new List<string>();
                        for (int i = 0; i < lp.childCount; i++) names.Add(lp.GetChild(i).name.Replace("(Clone)", ""));
                        Log($"case '{c0.name}' seed {sd}: modules {lp.childCount}: {string.Join(", ", names)}");
                        var cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
                        var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SnapModuleEntry>(_orig.Count);
                        for (int i = 0; i < _orig.Count; i++) arr[i] = _orig[i];
                        cfg.Modules = arr;
                    }));
                    Wait(s, 2);
                }
            return s;
        }
        static List<SnapModuleEntry> _orig;
        static void Log(string m) => Main.Log("[graph] " + m);
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static LevelElevator Start => Core.FindAll<LevelElevator>().FirstOrDefault(e => e.LevelBuilder != null);

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4);
            s.Add(("start run", () => { if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun(); }));
            Wait(s, 18);
            s.Add(("grammar", () => { try { Grammar(); } catch (Exception e) { Log("grammar failed: " + e); } }));
            s.Add(("ride up", () => { var el = Start; if (el != null) el.MoveToNextFloor(); }));
            Wait(s, 20);
            foreach (var seed in new[] { 0u, 101u, 202u, 303u })
            {
                uint sd = seed;
                if (sd != 0) { s.Add(("rebuild", () => { var d = Start?.LevelBuilder; if (d == null) return; d.SetSeed((int)sd); d.Build(); })); Wait(s, 4); }
                s.Add(("adjacency", () => { try { Adjacency(sd); } catch (Exception e) { Log("adjacency failed: " + e); } }));
            }
            Wait(s, 2);
            return s;
        }

        static void Grammar()
        {
            var cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
            var f = cfg?.snapFlow; if (f == null) { Log("no flow"); return; }
            Log($"flow '{f.name}': node types {string.Join(", ", f.nodeTypes.Select(t => t?.nodeName))}");
            string G(Il2CppDungeonArchitect.Grammar.GrammarGraph g)
            {
                if (g == null) return "null";
                var nodes = g.Nodes; var names = new Dictionary<IntPtr, string>();
                var parts = new List<string>();
                foreach (var n in nodes)
                {
                    var t = n.TryCast<Il2CppDungeonArchitect.Grammar.GrammarTaskNode>();
                    var nm = t != null ? $"{t.NodeType?.nodeName}#{t.executionIndex}" : n.GetIl2CppType().Name;
                    names[n.Pointer] = nm; parts.Add(nm);
                }
                var links = new List<string>();
                foreach (var l in g.Links) { var a = l.Output?.Node; var b = l.Input?.Node; links.Add($"{(a != null && names.TryGetValue(a.Pointer, out var x) ? x : "?")}->{(b != null && names.TryGetValue(b.Pointer, out var y) ? y : "?")}"); }
                return $"nodes [{string.Join(", ", parts)}] links [{string.Join(", ", links)}]";
            }
            foreach (var r in f.productionRules)
            {
                if (r == null) continue;
                Log($"rule '{r.ruleName}': LHS {G(r.LHSGraph)}");
                foreach (var w in r.RHSGraphs) Log($"   RHS w {w.weight}: {G(w.graph)}");
            }
            var ex = f.executionGraph;
            if (ex != null)
                foreach (var n in ex.Nodes)
                {
                    var rn = n.TryCast<Il2CppDungeonArchitect.Grammar.GrammarExecRuleNode>();
                    if (rn != null) Log($"exec '{rn.rule?.ruleName}': mode {rn.runMode}, p {rn.runProbability}, iterate {rn.iterateCount} ({rn.minIterateCount}..{rn.maxIterateCount})");
                }
        }

        static void Adjacency(uint seed)
        {
            var el = Start; var lp = el?.levelParent; if (lp == null) return;
            var cons = new List<(string mod, string cat, Vector3 p, Vector3 fwd)>();
            var mods = new List<string>();
            for (int i = 0; i < lp.childCount; i++)
            {
                var m = lp.GetChild(i); var mn = m.name.Replace("(Clone)", "").Trim() + "@" + i; mods.Add(mn);
                foreach (var c in m.GetComponentsInChildren<SnapConnection>(true)) cons.Add((mn, string.IsNullOrEmpty(c.category) ? "-" : c.category, c.transform.position, c.transform.forward));
            }
            Log($"seed {seed}: modules {string.Join(", ", mods)}");
            var pairs = new List<string>(); var used = new HashSet<int>();
            for (int a = 0; a < cons.Count; a++)
                for (int b = a + 1; b < cons.Count; b++)
                    if (cons[a].mod != cons[b].mod && (cons[a].p - cons[b].p).magnitude < 0.6f) { pairs.Add($"{cons[a].mod}[{cons[a].cat}] = {cons[b].mod}[{cons[b].cat}]"); used.Add(a); used.Add(b); }
            Log($"seed {seed}: links {string.Join(" | ", pairs)}");
            Log($"seed {seed}: open {string.Join(" | ", cons.Select((c, i) => (c, i)).Where(x => !used.Contains(x.i)).Select(x => $"{x.c.mod}[{x.c.cat}]"))}");
            // 開始のエレベーターに一番近いつなぎ目
            var ep = el.transform.position;
            var near = cons.OrderBy(c => (c.p - ep).magnitude).Take(3).Select(c => $"{c.mod}[{c.cat}] {(c.p - ep).magnitude:0.0} m");
            Log($"seed {seed}: start elevator at {ep:F1}; nearest connections {string.Join(", ", near)}");
        }
    }
}

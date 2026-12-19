using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace FPMall
{
    // 2026-12-16：階の組み立てを何コマにも分ける（エレベーターの中で 4.6〜9.8 秒固まっていた）。
    //   yield return null ＝ 区切って良い所。yield return 別の手順 ＝ 中へ。Slice.Try ＝ 中で失敗しても記録して続ける
    public static class Slice
    {
        public sealed class Guarded { public IEnumerator It; public string What; public Action OnFail; }
        public static object Try(string what, IEnumerator it, Action onFail = null) => new Guarded { It = it, What = what, OnFail = onFail };
        public static IEnumerator Do(Action a) { a(); yield break; }
        // 分けずに最後まで（監査・写真・部品作り）
        public static void Drain(IEnumerator it) { var r = new Runner(it); r.Step(double.MaxValue); }

        public sealed class Runner
        {
            readonly Stack<(IEnumerator it, Guarded g)> _st = new();
            public readonly Dictionary<string, (double max, double sum, int n)> Cost = new();   // 区切りから区切りまで（手順の名前ごと）
            public double Longest, Total; public string LongestIn = ""; public int Steps;
            public Runner(IEnumerator it) { _st.Push((it, null)); }
            static string Name(IEnumerator it) { var n = it.GetType().Name; int a = n.IndexOf('<'), b = n.IndexOf('>'); return (it.GetType().DeclaringType?.Name ?? "") + "." + (a >= 0 && b > a ? n.Substring(a + 1, b - a - 1) : n); }
            // 予算の時間だけ進める。終わったら true
            public bool Step(double budgetMs)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); double last = 0; Steps++;
                while (_st.Count > 0)
                {
                    var (it, g) = _st.Peek(); bool more; object cur = null;
                    try { more = it.MoveNext(); if (more) cur = it.Current; }
                    catch (Exception e)
                    {   // 見張りの付いた手順まで戻って続ける。見張りが無ければ外へ
                        Guarded hit = null; while (_st.Count > 0) { var (i2, g2) = _st.Pop(); try { (i2 as IDisposable)?.Dispose(); } catch { } if (g2 != null) { hit = g2; break; } }
                        if (hit == null) { Total += sw.Elapsed.TotalMilliseconds; throw; }
                        Main.Log(hit.What + " failed (rest continues): " + e); try { hit.OnFail?.Invoke(); } catch { }
                        continue;
                    }
                    double now = sw.Elapsed.TotalMilliseconds, d = now - last; last = now;
                    var nm = Name(it); Cost.TryGetValue(nm, out var c); Cost[nm] = (Math.Max(c.max, d), c.sum + d, c.n + 1); if (d > Longest) { Longest = d; LongestIn = nm; }
                    if (!more) _st.Pop();
                    else if (cur is Guarded gg) _st.Push((gg.It, gg));
                    else if (cur is IEnumerator sub) _st.Push((sub, null));
                    if (now >= budgetMs) break;
                }
                Total += sw.Elapsed.TotalMilliseconds; return _st.Count == 0;
            }
            // 途中でやめる（拠点へ戻った等）：finally を動かして元に戻す
            public void Abort() { while (_st.Count > 0) { var (it, _) = _st.Pop(); try { (it as IDisposable)?.Dispose(); } catch { } } }
            public string Report(int top = 12) => $"work {Total:0} ms in {Steps} slices, longest piece {Longest:0} ms ({LongestIn}); " + string.Join(", ", Cost.OrderByDescending(k => k.Value.max).Take(top).Select(k => $"{k.Key} max {k.Value.max:0} sum {k.Value.sum:0}"));
        }
    }
}

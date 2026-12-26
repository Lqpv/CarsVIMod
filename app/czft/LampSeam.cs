// LampSeam.cs: tail lamps that go over the gap between the boot lid and the wing. A designer draws such a lamp in two, one
// half on the lid and one on the body, but a lamp's bone hangs on one of them only: with the lid open its half stayed in the
// air. The game's own cars give the lid's half bones of its own (taillight_m on the left and taillight_m1 on the right,
// reversinglight_m and _m1, indicator_lr1 and _rr1): so do we. The shared light sets shine on these for all but the brake;
// for the brake the car gets a set of its own (CarRecord.BrakeOnLid).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    static class LampSeam
    {
        // a lamp's bone on the body, and its half's on the lid
        static readonly Dictionary<string, string> OnLid = new Dictionary<string, string> {
            { "taillight_l", "taillight_m" }, { "taillight_r", "taillight_m1" }, { "brakelight_l", "taillight_m" }, { "brakelight_r", "taillight_m1" },
            { "reversinglight_l", "reversinglight_m" }, { "reversinglight_r", "reversinglight_m1" }, { "indicator_lr", "indicator_lr1" }, { "indicator_rr", "indicator_rr1" } };

        /// <summary>the bones of the lid's halves</summary>
        public static readonly string[] Bones = { "taillight_m", "taillight_m1", "reversinglight_m", "reversinglight_m1", "indicator_lr1", "indicator_rr1" };

        /// <summary>the car built last has a tail lamp on its lid: its brake needs a set of its own</summary>
        public static bool Brake;

        static bool OnBoot(Piece p) { return p.Rigid == "boot" || p.Rigid == "bone:boot"; }

        public static void Apply(List<Piece> pieces, Func<Piece, Func<double, bool>, Piece> pick, Action<string> log)
        {
            Brake = false; List<Piece> lid = pieces.Where(p => p.Tris > 0 && OnBoot(p) && !Lamps.Glows(p)).ToList();
            var halves = new Dictionary<string, List<Piece>>(); var rest = new HashSet<string>(); int cut = 0;
            if (lid.Count > 0)
                foreach (Piece p in pieces.Where(q => q.Tris > 0 && Lamps.Glows(q)).ToList())
                {
                    string head = LampWords.Head(p); if (!OnLid.ContainsKey(head)) continue;
                    if (OnBoot(p)) { Add(halves, head, p); continue; }                     // (its maker says so)
                    int side = head.EndsWith("_l") || head.EndsWith("_lr") ? -1 : 1; double lo = 1e9, hi = -1e9, y = 0, z0 = 1e9, z1 = -1e9;
                    for (int i = 0; i < p.Verts; i++) { double x = p.P[i * 3] * side, z = p.P[i * 3 + 2]; lo = Math.Min(lo, x); hi = Math.Max(hi, x); y += p.P[i * 3 + 1] / p.Verts; z0 = Math.Min(z0, z); z1 = Math.Max(z1, z); }
                    double edge = Edge(lid, side, y, z0, z1);
                    if (edge < lo + 0.02) { rest.Add(head); continue; }
                    if (edge > hi - 0.03) { Add(halves, head, p); continue; }
                    // over the gap in one piece
                    Piece inner = pick(p, x => x * side < edge), outer = pick(p, x => x * side >= edge);
                    if (inner == null || outer == null) { if (outer == null) Add(halves, head, p); else rest.Add(head); continue; }
                    int at = pieces.IndexOf(p); pieces[at] = outer; pieces.Add(inner); Add(halves, head, inner); rest.Add(head); cut++;
                }
            foreach (var kv in halves)
            {
                // a lamp that is all on the lid keeps its bone, hung on the lid; only of a parted one the lid's half gets another
                string to = rest.Contains(kv.Key) ? OnLid[kv.Key] : kv.Key;
                foreach (Piece p in kv.Value) { p.Rigid = "bone:boot"; p.Name = to + p.Name.Substring(kv.Key.Length); }
                if (kv.Key != to || kv.Key.StartsWith("brakelight")) log(" lamp on the boot lid: " + kv.Key + " -> " + to + ", " + kv.Value.Count + " pieces");
                else log(" lamp on the boot lid: " + kv.Key + " opens with it, " + kv.Value.Count + " pieces");
            }
            foreach (Piece p in pieces) if (p.Tris > 0 && Lamps.Glows(p) && LampWords.Head(p).StartsWith("taillight_m")) { Brake = true; if (string.IsNullOrEmpty(p.Rigid)) p.Rigid = "bone:boot"; }
            if (cut > 0) log(" " + cut + " lamp pieces over the lid's gap cut at it");
        }

        static void Add(Dictionary<string, List<Piece>> d, string k, Piece p) { List<Piece> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<Piece>(); l.Add(p); }

        // how far out the lid reaches on one side at the lamp's height (the middle one of five heights), or 0
        static double Edge(List<Piece> lid, int side, double y, double z0, double z1)
        {
            const int N = 5; var far = new double[N];
            foreach (Piece p in lid)
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = p.T[t + k] * 3, b = p.T[t + (k + 1) % 3] * 3; double za = p.P[a + 2], zb = p.P[b + 2];
                        if (Math.Abs(p.P[a + 1] - y) > 0.25 || Math.Abs(p.P[b + 1] - y) > 0.25) continue;
                        for (int i = 0; i < N; i++)
                        {
                            double z = z0 + (z1 - z0) * (i + 0.5) / N; if ((za - z) * (zb - z) > 0) continue;
                            double s = Math.Abs(zb - za) < 1e-9 ? 0 : (z - za) / (zb - za), x = (p.P[a] + s * (p.P[b] - p.P[a])) * side; if (x > far[i]) far[i] = x;
                        }
                    }
            Array.Sort(far); return far[N / 2];
        }
    }
}

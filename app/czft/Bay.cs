// Bay.cs: the game car's engine room under the model's bonnet.
// The game car's engine and what stands around it stay in the car (they are among the parts that are kept), as
// high as the game car's bonnet lets them be. Under a lower bonnet their top would stand out of it. So:
//   the engine itself (what hangs under the bone "engineblock") goes down as one piece, by as much as the
//     model's bonnet is lower than the game car's and a little more (the bone is moved: Hinge.cs);
//   what stands still around it (hoses, bottles, the battery: vertices on the body's own bones) is pressed down:
//     under the model's bonnet, the top 30 cm of the room is brought under the bonnet, the higher the more.
// The user may add a change of their own to both (Extra: metres further down, less than zero is up), and sees it
// in the window's picture before the car is built: the picture and the car are worked out by the same lines here.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    class BayPlan
    {
        public double Auto;             // the engine's own change of height (zero or less): what the bonnets ask for
        public double Roof, Floor;      // the room's top is brought under Roof; nothing at or under Floor moves
        public Box3 Bonnet;             // the model's bonnet
        public bool[] Skip, Carried;    // a bone: not of the room; under the engine's bone

        // A vertex's kind: 0 stays, 1 goes with the engine, 2 is pressed down with the room.
        public byte[] Kinds(Part p, int[] bb)
        {
            var k = new byte[p.Count];
            for (int i = 0; i < p.Count; i++)
            {
                int b = bb[i];
                if (b < 0 || b >= Skip.Length) continue;
                if (Carried[b]) { k[i] = 1; continue; }
                double x = p.Points[i * 3], y = p.Points[i * 3 + 1];
                if (!Skip[b] && x > Bonnet.Lo[0] && x < Bonnet.Hi[0] && y > Bonnet.Lo[1] && y < Bonnet.Hi[1]) k[i] = 2;
            }
            return k;
        }

        // How high the room goes in this part.
        public static double Top(Part p, byte[] kinds)
        {
            double top = double.MinValue;
            for (int i = 0; i < p.Count; i++) if (kinds[i] == 2) top = Math.Max(top, p.Points[i * 3 + 2]);
            return top;
        }
    }

    static class Bay
    {
        public const string Engine = "engineblock";
        public const double Least = -0.10, Most = 0.25;     // the user's own change, metres
        public static double Extra;                         // metres further down (the user's own)
        public static bool Carry = true;                    // false: the engine's bone cannot move, it is pressed like the rest

        static readonly Regex Out = new Regex(@"^(Interior|bonnet.*|door_.*|boot.*|wheel_.*|hub_.*|axle_.*|sus.*|steer.*|camber_.*|spacer_.*|window_.*|wiper.*|mirror.*)$", RegexOptions.IgnoreCase);
        static readonly Regex BonnetBone = new Regex(@"^bonnet(_?mesh)?$");

        // A kept part is kept for the game car's machinery (engine, frame, axles, exhaust). It may hold pieces of
        // the game car's body as well (the windscreen's frame and wipers, a bumper, the grille, the bonnet's
        // lining): those would show beside the model's own, so their triangles are left out. Null: none are.
        static readonly Regex Body = new Regex(@"^(bodyshell|bumper_.*|bonnet.*|boot.*|wing_.*|door_[dp]side_[fr]|quarter.*|roof.*|grill.*|windscreen.*|window_.*|wiper.*|mirror.*|headlight.*|taillight.*|indicator.*)$", RegexOptions.IgnoreCase);
        // The game car whose engine the user chose (a car of its own): its file of the same distance, so the engine
        // under the bonnet is that car's and not the base car's. Null: the base car's engine stays.
        public static Stock Motor;
        // (the engine was changed in this file: the base car's own engine triangles are left out)
        public static bool Swapped;
        // (the bones of the changed engine that turn about themselves, and where they now are; null: none)
        public static Dictionary<string, double[]> MotorBones;
        // The engine itself by its bones' names (not the soft bones Group counts in, which some cars have all along the frame).
        public static bool Motor_(string bone) { return bone != null && (bone.StartsWith("engine") || bone.StartsWith("radiator")); }

        // The engine and the soft hoses about it.
        static bool Room(string bone) { return bone != null && Regex.IsMatch(bone, @"^(engine|deform_skinbone|radiator)", RegexOptions.IgnoreCase); }

        // the bone most of a triangle's corners hang on (its first corner's when all three differ)
        public static int TriBone(int[] bb, int[] tris, int t)
        {
            int a = bb[tris[t]], b = bb[tris[t + 1]], c = bb[tris[t + 2]];
            return b == c ? b : a;
        }

        public static int[] Machinery(Part p, List<Bone> bones)
        {
            if (p.Count == 0 || p.Tris == null) return null;
            int[] bb = p.BonesAny();
            if (bb == null) return null;
            // nothing of the game car stays but its engine under the bonnet
            var res = new List<int>();
            for (int t = 0; !Swapped && t + 2 < p.Tris.Length; t += 3)
            {
                int n = 0, b = TriBone(bb, p.Tris, t);
                for (int k = 0; k < 3; k++) { int v = bb[p.Tris[t + k]]; if (v >= 0 && v < bones.Count && Body.IsMatch(bones[v].Name)) n++; }
                if (n >= 2 || b < 0 || b >= bones.Count || !Room(bones[b].Name)) continue;
                res.Add(p.Tris[t]); res.Add(p.Tris[t + 1]); res.Add(p.Tris[t + 2]);
            }
            return res.ToArray();
        }

        // Null when the model brings no bonnet of its own, or the game car has none.
        public static BayPlan Plan(IEnumerable<Part> stock, List<Bone> bones, List<Piece> pieces)
        {
            var m = new Box3(); var s = new Box3();
            foreach (var q in pieces)
                if (q.Rigid != null && q.Rigid.Contains("bonnet"))
                    for (int i = 0; i < q.Verts; i++) m.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]);
            if (m.Count < 30) return null;
            int n = bones.Count;
            var plan = new BayPlan { Bonnet = m, Skip = new bool[n], Carried = new bool[n] };
            var lid = new bool[n];
            for (int b = 0; b < n; b++)
                for (int up = b, hops = 0; up >= 0 && hops < 32; up = bones[up].Parent, hops++)
                {
                    if (bones[up].Name == Engine) plan.Carried[b] = true;
                    if (Out.IsMatch(bones[up].Name)) plan.Skip[b] = true;
                    if (BonnetBone.IsMatch(bones[up].Name)) lid[b] = true;
                }
            foreach (Part p in stock)
            {
                if (p.Count == 0 || p.Points == null) continue;
                int[] bb = p.BonesAny();
                if (bb == null) continue;
                for (int i = 0; i < p.Count; i++)
                    if (bb[i] >= 0 && bb[i] < n && lid[bb[i]]) s.Add(p.Points[i * 3], p.Points[i * 3 + 1], p.Points[i * 3 + 2]);
            }
            if (s.Count == 0) return null;
            double auto = m.Hi[2] - s.Hi[2] - 0.02;
            plan.Auto = auto < -0.03 && auto >= -0.5 ? auto : 0;
            plan.Roof = m.Hi[2] - 0.05; plan.Floor = plan.Roof - 0.30;
            return plan;
        }

        // The engine's whole change of height.
        public static double Drop(BayPlan plan, double extra) { return plan.Auto - extra; }

        // Where a vertex of a kept part stands in the end. top: BayPlan.Top of its part. moved: the engine's
        // vertices are told as moved (the picture), or left to their bone (the car's file).
        public static double Z(BayPlan plan, byte kind, double z, double top, double extra, bool moved)
        {
            if (kind == 1 && Carry) return moved ? z + Drop(plan, extra) : z;
            if (kind == 0 || z <= plan.Floor) return z;
            double roof = Math.Max(plan.Floor + 0.02, plan.Roof - extra);
            // the engine, when its bone cannot move, is pressed against its own top
            double t = kind == 1 ? Math.Max(top, z) : top;
            if (t <= roof) return z;
            return plan.Floor + (z - plan.Floor) * (roof - plan.Floor) / (t - plan.Floor);
        }

        // A kept part's points with the room pressed down, or null when nothing of it moves.
        public static double[] Press(Part p, BayPlan plan)
        {
            if (plan == null || p.Count == 0 || p.Points == null) return null;
            int[] bb = p.BonesAny();
            if (bb == null) return null;
            byte[] kinds = plan.Kinds(p, bb);
            double top = BayPlan.Top(p, kinds);
            double[] pts = null;
            for (int i = 0; i < p.Count; i++)
            {
                double z = p.Points[i * 3 + 2], to = Z(plan, kinds[i], z, top, Extra, false);
                if (Math.Abs(to - z) < 1e-6) continue;
                if (pts == null) pts = (double[])p.Points.Clone();
                pts[i * 3 + 2] = to;
            }
            return pts;
        }

        // What the window needs to draw the kept parts with any change of the user's: the plan, and each drawn
        // part's top and kinds, in the order of the picture's first solids.
        public static void Save(string path, BayPlan plan, List<KeyValuePair<double, byte[]>> parts)
        {
            using (var w = new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.Write)))
            {
                w.Write(0x31594142); w.Write(parts.Count);                      // "BAY1"
                w.Write(plan.Auto); w.Write(plan.Roof); w.Write(plan.Floor);
                foreach (var kv in parts) { w.Write(kv.Key); w.Write(kv.Value.Length); w.Write(kv.Value); }
            }
        }

        public static BayPlan Load(string path, List<KeyValuePair<double, byte[]>> parts)
        {
            using (var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read)))
            {
                if (r.ReadInt32() != 0x31594142) throw new Failure(Two.T("ملف المعاينة قديم", "The preview file is an old one"));
                int n = r.ReadInt32();
                var plan = new BayPlan { Auto = r.ReadDouble(), Roof = r.ReadDouble(), Floor = r.ReadDouble() };
                for (int i = 0; i < n; i++) { double top = r.ReadDouble(); int c = r.ReadInt32(); parts.Add(new KeyValuePair<double, byte[]>(top, r.ReadBytes(c))); }
                return plan;
            }
        }
    }
}

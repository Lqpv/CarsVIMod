// ScratchVocab.cs: what stock cars taught, as numbers and names: which bones cars have and where, joint limits,
// collision patterns, vertex constants, and the material lists of the three files. Read from the resource
// scratchvocab.bin (vocab.py writes it: 'SCV1', then deflated fields in the order of the constructor below).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace Czft
{
    class ScratchVocab
    {
        public class BoneInfo { public int N; public uint Flags; public double Order; public List<KeyValuePair<string, int>> Parents = new List<KeyValuePair<string, int>>(); }
        public class PlaceInfo { public int N; public double[] Norm, Corner, Rotation; }        // Corner, Rotation: null when not known
        public class JointInfo { public int N; public double[] Min, Max; }
        public class ShapeInfo { public int Cars, Flags; public double Margin, Verts; public ulong Material; public double[] Size; }     // 0 / null: not known

        public int Cars;                                    // surveyed cars
        public readonly Dictionary<string, BoneInfo> Bones = new Dictionary<string, BoneInfo>(StringComparer.Ordinal);
        public readonly Dictionary<string, PlaceInfo> Places = new Dictionary<string, PlaceInfo>(StringComparer.Ordinal);
        public readonly Dictionary<string, JointInfo> Joints = new Dictionary<string, JointInfo>(StringComparer.Ordinal);
        public readonly Dictionary<string, ShapeInfo> Shapes = new Dictionary<string, ShapeInfo>(StringComparer.Ordinal);
        public readonly HashSet<string> Coincide = new HashSet<string>(StringComparer.Ordinal);                 // "parent>child": the two share one place
        readonly Dictionary<string, Dictionary<string, uint>> words = new Dictionary<string, Dictionary<string, uint>>(StringComparer.Ordinal);
        public readonly double[] PaintDensity = new double[2], LensDensity = new double[2], GlassDensity = new double[2], FlatSpot = new double[2];
        public double PaintAt0, PaintSlope, Grain, WheelRadius, WheelHalfWidth, DiscRadius, CellsU, CellsV, Float58, Float5C, Float64;
        public int Seats, Cabin, Cards, GlassWord60, GlassFlags;
        readonly List<ZwMaterial>[] materials = new List<ZwMaterial>[3];

        /// <summary>The vertex word most stock vertices of a shader's slot have on a bone ("389206d1.24").</summary>
        public uint Word(string key, string bone, uint other)
        {
            Dictionary<string, uint> e; uint v;
            return words.TryGetValue(key, out e) && (e.TryGetValue(bone, out v) || e.TryGetValue("*", out v)) ? v : other;
        }

        /// <summary>A copy of the material list of a file: 0 = _hi, 1 = _mid, 2 = the far file.</summary>
        public List<ZwMaterial> Materials(int file)
        {
            var res = new List<ZwMaterial>();
            foreach (ZwMaterial m in materials[file])
            {
                var c = new ZwMaterial { Shader = m.Shader, B18 = m.B18, Bucket = m.Bucket };
                foreach (ZwParam p in m.Params) c.Params.Add(new ZwParam { Name = p.Name, IsTexture = p.IsTexture, HasTexture = p.HasTexture, Hash32 = p.Hash32, Hash64 = p.Hash64, Value = p.Value });
                res.Add(c);
            }
            return res;
        }

        static ScratchVocab stock;
        /// <summary>The program's own table (resource scratchvocab.bin).</summary>
        public static ScratchVocab Stock
        {
            get
            {
                if (stock == null)
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("scratchvocab.bin"))
                    {
                        if (s == null) throw new InvalidDataException("scratchvocab.bin is not in the program");
                        stock = new ScratchVocab(s);
                    }
                return stock;
            }
        }

        static string Text(BinaryReader r) { return System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())); }
        static double[] Numbers(BinaryReader r, int n) { var v = new double[n]; for (int i = 0; i < n; i++) v[i] = r.ReadDouble(); return v; }
        static double[] Optional(BinaryReader r) { int n = r.ReadInt32(); return n == 0 ? null : Numbers(r, n); }

        public ScratchVocab(Stream file)
        {
            var head = new byte[4];
            if (file.Read(head, 0, 4) != 4 || head[0] != 'S' || head[1] != 'C' || head[2] != 'V' || head[3] != '1') throw new InvalidDataException("not a scratchvocab.bin");
            var all = new MemoryStream();
            using (var z = new DeflateStream(file, CompressionMode.Decompress)) z.CopyTo(all);
            all.Position = 0; var r = new BinaryReader(all); int n;
            Cars = r.ReadInt32();
            for (n = r.ReadInt32(); n > 0; n--)
            {
                string name = Text(r); var e = new BoneInfo { N = r.ReadInt32(), Flags = r.ReadUInt32(), Order = r.ReadDouble() };
                for (int k = r.ReadInt32(); k > 0; k--) { string p = Text(r); e.Parents.Add(new KeyValuePair<string, int>(p, r.ReadInt32())); }
                Bones[name] = e;
            }
            for (n = r.ReadInt32(); n > 0; n--) { string name = Text(r); Places[name] = new PlaceInfo { N = r.ReadInt32(), Norm = Optional(r), Corner = Optional(r), Rotation = Optional(r) }; }
            for (n = r.ReadInt32(); n > 0; n--) { string name = Text(r); Joints[name] = new JointInfo { N = r.ReadInt32(), Min = Numbers(r, 3), Max = Numbers(r, 3) }; }
            for (n = r.ReadInt32(); n > 0; n--)
            {
                string name = Text(r);
                Shapes[name] = new ShapeInfo { Cars = r.ReadInt32(), Flags = r.ReadInt32(), Margin = r.ReadDouble(), Verts = r.ReadDouble(), Material = r.ReadUInt64(), Size = Optional(r) };
            }
            for (n = r.ReadInt32(); n > 0; n--) { string a = Text(r); Coincide.Add(a + ">" + Text(r)); }
            for (n = r.ReadInt32(); n > 0; n--)
            {
                var e = words[Text(r)] = new Dictionary<string, uint>(StringComparer.Ordinal);
                for (int k = r.ReadInt32(); k > 0; k--) { string b = Text(r); e[b] = r.ReadUInt32(); }
            }
            foreach (double[] a in new[] { PaintDensity, LensDensity, GlassDensity }) { a[0] = r.ReadDouble(); a[1] = r.ReadDouble(); }
            PaintAt0 = r.ReadDouble(); PaintSlope = r.ReadDouble(); Seats = r.ReadInt32(); Cabin = r.ReadInt32(); Cards = r.ReadInt32();
            FlatSpot[0] = r.ReadDouble(); FlatSpot[1] = r.ReadDouble(); Grain = r.ReadDouble();
            WheelRadius = r.ReadDouble(); WheelHalfWidth = r.ReadDouble(); DiscRadius = r.ReadDouble();
            CellsU = r.ReadDouble(); CellsV = r.ReadDouble(); Float58 = r.ReadDouble(); Float5C = r.ReadDouble(); Float64 = r.ReadDouble(); GlassWord60 = r.ReadInt32(); GlassFlags = r.ReadInt32();
            for (int f = 0; f < 3; f++)
            {
                materials[f] = new List<ZwMaterial>();
                for (n = r.ReadInt32(); n > 0; n--)
                {
                    var m = new ZwMaterial { Shader = r.ReadUInt32(), B18 = r.ReadByte(), Bucket = r.ReadByte() };
                    for (int k = r.ReadInt32(); k > 0; k--)
                    {
                        uint name = r.ReadUInt32(); int kind = r.ReadByte();         // 0 an empty texture place, 1 a texture, else a constant of so many bytes
                        if (kind == 0) m.Params.Add(ZwParam.NoTexture(name));
                        else if (kind == 1) { uint h = r.ReadUInt32(); m.Params.Add(ZwParam.Texture(name, h, r.ReadUInt64())); }
                        else m.Params.Add(new ZwParam { Name = name, Value = r.ReadBytes(kind) });
                    }
                    materials[f].Add(m);
                }
            }
            if (all.Position != all.Length) throw new InvalidDataException("scratchvocab.bin: length");
        }
    }
}

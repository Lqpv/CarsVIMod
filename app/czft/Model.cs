// Model.cs: a car model read from a file, in one common form (pieces of triangles, Z up, metres or the file's units).
// Readers: Wavefront OBJ, glTF / GLB, and Grand Theft Auto V vehicle models (.yft, also inside an add-on dlc.rpf).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Czft
{
    class Failure : Exception
    {
        public Failure(string text) : base(text) { }
    }

    // One piece of the car: one object with one material.
    class Piece
    {
        public string Name = "", Material = "";
        public string Texture = "";         // the name of its first texture, when the file names one
        public string Bone;                 // the bone it hangs on in the source file, when the file says
        public string Role;                 // paint, trim, glass ... (Roles.cs), "wheel" and "drop" are left out
        public string Rigid;                // "door", "boot", "bonnet": moves as one piece on that kind of bone
        public string Part;                 // the game car's part it goes to ("1.0"), set when the car is fitted
        public bool Fault;                  // the check found something wrong with it on this car (red in the preview)
        public double[] P;                  // x y z a vertex
        public double[] N;                  // normals, or null
        public double[] UV;                 // u v a vertex: the file's own texture coordinates (v down), or null
        public int Image = -1;              // the picture it draws with (a number in the work folder's list), or -1
        public bool OnSheet;                // UV are already places on the car's sheet of pictures (Tex.cs)
        public bool Solid;                  // its file says it is not see-through
        public int[] T;                     // three vertex numbers a triangle
        public int Tris { get { return T.Length / 3; } }
        public int Verts { get { return P.Length / 3; } }

        /// <summary>how much of the surface looks along each axis, either way (shares of its area)</summary>
        public double[] Facing()
        {
            var s = new double[3]; double all = 0;
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3; double ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[c] - P[a], vy = P[c + 1] - P[a + 1], vz = P[c + 2] - P[a + 2];
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx; s[0] += Math.Abs(x); s[1] += Math.Abs(y); s[2] += Math.Abs(z); all += Math.Sqrt(x * x + y * y + z * z);
            }
            if (all > 0) for (int i = 0; i < 3; i++) s[i] /= all; return s;
        }

        public void Centre(out double x, out double y, out double z)
        {
            x = y = z = 0;
            int n = Verts;
            if (n == 0) return;
            for (int i = 0; i < n; i++) { x += P[i * 3]; y += P[i * 3 + 1]; z += P[i * 3 + 2]; }
            x /= n; y /= n; z /= n;
        }
    }

    class CarModel
    {
        public readonly List<Piece> Pieces = new List<Piece>();
        public string Kind = "";            // "gta5", "gltf", "obj"
        // Wheel centres when the file itself tells them (left front, right front, left rear, right rear), +Y forward.
        public double[][] Wheels;
        public double Radius;
        // The wheels of a file that keeps them apart from the body (GTA V): for the rim only, the body's measures leave them out.
        public readonly List<Piece> WheelPieces = new List<Piece>();
        public double WheelRadius;
        public bool FrontKnown;             // the file says where the front is (+Y)
        public int Doors = -1;              // door count when the file tells it
        public Dictionary<string, double[]> Textures;   // texture name -> its plain colour r g b and the see-through share
        public Dictionary<string, Func<Pic>> Pictures;  // texture name -> its pixels, read when asked for
        public Dictionary<string, double[]> Bones;      // bone name -> its place, when the file has a skeleton

        readonly Dictionary<string, Pic> read = new Dictionary<string, Pic>(StringComparer.OrdinalIgnoreCase);
        // The colour a piece shows: its picture where the piece lies on it (one picture often holds a car's every lamp, and
        // its mean colour is none of them), else the picture's or the material's one colour. False: not known.
        // A material left in the exporter's own grey, with no picture, that is called by a colour has that colour.
        internal static void ByWord(string name, double[] c)
        {
            if (name == null || Math.Abs(c[0] - c[1]) > 0.002 || Math.Abs(c[1] - c[2]) > 0.002 || Math.Abs(c[0] - 0.9035) > 0.004) return;
            Func<string, bool> said = w => System.Text.RegularExpressions.Regex.IsMatch(name, "(^|[^a-z])(" + w + ")([^a-z]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            double[] to = said("orange|amber|bort?[oq8]+al[iy]|brt[q8]al[iy]") ? new[] { 1.0, 0.5, 0.05 } : said("red|a[7h]a?ma?r") ? new[] { 0.8, 0.03, 0.03 } : said("black|aswa?d") ? new[] { 0.06, 0.06, 0.06 } : null;
            if (to != null) for (int a = 0; a < 3; a++) c[a] = to[a];
        }

        public bool LookOf(Piece p, out double[] c)
        {
            c = null; string tex = p.Texture ?? ""; Func<Pic> get; Pic pic = null;
            if (p.UV != null && p.UV.Length == p.P.Length / 3 * 2 && Pictures != null && Pictures.TryGetValue(tex, out get))
            {
                if (!read.TryGetValue(tex, out pic)) { try { pic = get(); } catch (Exception) { pic = null; } while (pic != null && (pic.W > 512 || pic.H > 512)) pic = pic.Half(); read[tex] = pic; }
            }
            if (pic != null && p.T.Length > 0)
            {
                double r = 0, g = 0, b = 0, o = 0, all = 0;
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int i = p.T[t], j = p.T[t + 1], k = p.T[t + 2];
                    double ux = p.P[j * 3] - p.P[i * 3], uy = p.P[j * 3 + 1] - p.P[i * 3 + 1], uz = p.P[j * 3 + 2] - p.P[i * 3 + 2], vx = p.P[k * 3] - p.P[i * 3], vy = p.P[k * 3 + 1] - p.P[i * 3 + 1], vz = p.P[k * 3 + 2] - p.P[i * 3 + 2];
                    double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, w = Math.Sqrt(nx * nx + ny * ny + nz * nz) / 13;
                    for (int s = 0; s < 13; s++)
                    {
                        // (thirteen places spread over the triangle)
                        double wa = Mix[s * 2], wb = Mix[s * 2 + 1], wc = 1 - wa - wb, u = wa * p.UV[i * 2] + wb * p.UV[j * 2] + wc * p.UV[k * 2], v = wa * p.UV[i * 2 + 1] + wb * p.UV[j * 2 + 1] + wc * p.UV[k * 2 + 1];
                        if (double.IsNaN(u) || double.IsNaN(v) || Math.Abs(u) > 1e6 || Math.Abs(v) > 1e6) continue;
                        int x = Math.Min(pic.W - 1, (int)((u - Math.Floor(u)) * pic.W)), y = Math.Min(pic.H - 1, (int)((v - Math.Floor(v)) * pic.H)), at = (y * pic.W + x) * 4;
                        r += w * pic.D[at]; g += w * pic.D[at + 1]; b += w * pic.D[at + 2]; o += w * pic.D[at + 3]; all += w;
                    }
                }
                if (all > 0) { c = new[] { r / all / 255, g / all / 255, b / all / 255, 1 - o / all / 255 }; return true; }
            }
            return Textures != null && Textures.TryGetValue(tex, out c);
        }
        static readonly double[] Mix = { 0.334, 0.333, 0.8, 0.1, 0.1, 0.8, 0.1, 0.1, 0.6, 0.3, 0.6, 0.1, 0.3, 0.6, 0.1, 0.6, 0.3, 0.1, 0.1, 0.3, 0.45, 0.45, 0.45, 0.1, 0.1, 0.45 };

        public static CarModel Load(string path, Action<int, string> say)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".obj") return ObjFile.Read(path);
            if (ext == ".glb" || ext == ".gltf") return Gltf.Read(path);
            if (ext == ".yft" || ext == ".ydr") return Gta5.ReadFile(path);
            if (ext == ".rpf") return Gta5.ReadArchive(path);
            if (ext == ".blend" || ext == ".fbx")
                throw new Failure(Two.T("ملفات ", "Files of type ") + ext + Two.T(" ما تنقرى بدون بلندر: صدّر الموتر من بلندر بصيغة glb أو obj وحطه هنا", " cannot be read without Blender: export the model from Blender as glb or obj and put it here"));
            throw new Failure(Two.T("نوع الملف ما ينقرى: ", "This file type cannot be read: ") + ext + Two.T("\r\nالأنواع: glb، gltf، obj، وملفات قراند 5 (yft أو dlc.rpf)", "\r\nTypes: glb, gltf, obj, and GTA V files (yft or dlc.rpf)"));
        }

        public void Box(out double[] lo, out double[] hi)
        {
            lo = new[] { 1e30, 1e30, 1e30 }; hi = new[] { -1e30, -1e30, -1e30 };
            foreach (var p in Pieces)
                for (int i = 0; i < p.P.Length; i++)
                {
                    int a = i % 3;
                    if (p.P[i] < lo[a]) lo[a] = p.P[i];
                    if (p.P[i] > hi[a]) hi[a] = p.P[i];
                }
        }

        // x' = m[0] x + m[1] y + m[2] z + m[3] ... (three rows of four); normals take the rows' turn only.
        public void Transform(double[] m)
        {
            foreach (var p in Pieces)
            {
                Apply(p.P, m, true);
                if (p.N != null) { Apply(p.N, m, false); Normalise(p.N); }
            }
            if (Bones != null) foreach (double[] b in Bones.Values) Apply(b, m, true);
        }

        public static void Apply(double[] v, double[] m, bool move)
        {
            for (int i = 0; i < v.Length; i += 3)
            {
                double x = v[i], y = v[i + 1], z = v[i + 2];
                v[i] = m[0] * x + m[1] * y + m[2] * z + (move ? m[3] : 0);
                v[i + 1] = m[4] * x + m[5] * y + m[6] * z + (move ? m[7] : 0);
                v[i + 2] = m[8] * x + m[9] * y + m[10] * z + (move ? m[11] : 0);
            }
        }

        public static void Normalise(double[] n)
        {
            for (int i = 0; i < n.Length; i += 3)
            {
                double l = Math.Sqrt(n[i] * n[i] + n[i + 1] * n[i + 1] + n[i + 2] * n[i + 2]);
                if (l > 1e-20) { n[i] /= l; n[i + 1] /= l; n[i + 2] /= l; }
                else { n[i] = 0; n[i + 1] = 0; n[i + 2] = 1; }
            }
        }
    }

    // ---- Wavefront OBJ ---------------------------------------------------------------------------------------
    static class ObjFile
    {
        class Build
        {
            public string Name, Material;
            public readonly Dictionary<long, int> Index = new Dictionary<long, int>();
            public readonly List<double> P = new List<double>(), N = new List<double>();
            public readonly List<int> T = new List<int>();
            public bool NoNormal;
        }

        public static CarModel Read(string path)
        {
            var v = new List<double>(); var vn = new List<double>();
            var builds = new List<Build>();
            var by = new Dictionary<string, Build>();
            Build cur = null;
            string obj = Path.GetFileNameWithoutExtension(path), mat = "";
            var inv = CultureInfo.InvariantCulture;
            var sep = new[] { ' ', '\t' };
            var face = new List<int>();
            foreach (var raw in File.ReadLines(path, Encoding.UTF8))
            {
                if (raw.Length < 2) continue;
                char c0 = raw[0];
                if (c0 == '#') continue;
                var t = raw.Split(sep, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length == 0) continue;
                string k = t[0];
                if (k == "v" && t.Length >= 4)
                {
                    v.Add(double.Parse(t[1], inv)); v.Add(double.Parse(t[2], inv)); v.Add(double.Parse(t[3], inv));
                }
                else if (k == "vn" && t.Length >= 4)
                {
                    vn.Add(double.Parse(t[1], inv)); vn.Add(double.Parse(t[2], inv)); vn.Add(double.Parse(t[3], inv));
                }
                else if (k == "o" || k == "g") { obj = string.Join(" ", t, 1, t.Length - 1); cur = null; }
                else if (k == "usemtl") { mat = t.Length > 1 ? string.Join(" ", t, 1, t.Length - 1) : ""; cur = null; }
                else if (k == "f" && t.Length >= 4)
                {
                    if (cur == null)
                    {
                        string key = obj + "\n" + mat;
                        if (!by.TryGetValue(key, out cur)) { cur = new Build { Name = obj, Material = mat }; by[key] = cur; builds.Add(cur); }
                    }
                    face.Clear();
                    for (int i = 1; i < t.Length; i++)
                    {
                        var p = t[i].Split('/');
                        int vi = int.Parse(p[0], inv);
                        int ni = p.Length > 2 && p[2].Length > 0 ? int.Parse(p[2], inv) : 0;
                        if (vi < 0) vi = v.Count / 3 + vi + 1;
                        if (ni < 0) ni = vn.Count / 3 + ni + 1;
                        if (vi < 1 || vi > v.Count / 3) continue;
                        if (ni > vn.Count / 3) ni = 0;
                        long ck = ((long)vi << 32) | (uint)ni;
                        int at;
                        if (!cur.Index.TryGetValue(ck, out at))
                        {
                            at = cur.P.Count / 3;
                            cur.Index[ck] = at;
                            cur.P.Add(v[vi * 3 - 3]); cur.P.Add(v[vi * 3 - 2]); cur.P.Add(v[vi * 3 - 1]);
                            if (ni > 0) { cur.N.Add(vn[ni * 3 - 3]); cur.N.Add(vn[ni * 3 - 2]); cur.N.Add(vn[ni * 3 - 1]); }
                            else { cur.N.Add(0); cur.N.Add(0); cur.N.Add(0); cur.NoNormal = true; }
                        }
                        face.Add(at);
                    }
                    for (int i = 1; i + 1 < face.Count; i++)
                    {
                        if (face[0] == face[i] || face[i] == face[i + 1] || face[0] == face[i + 1]) continue;
                        cur.T.Add(face[0]); cur.T.Add(face[i]); cur.T.Add(face[i + 1]);
                    }
                }
            }
            var m = new CarModel { Kind = "obj" };
            foreach (var b in builds)
            {
                if (b.T.Count == 0) continue;
                var piece = new Piece { Name = b.Name, Material = b.Material, P = b.P.ToArray(), N = b.NoNormal ? null : b.N.ToArray(), T = b.T.ToArray() };
                if (piece.N != null) CarModel.Normalise(piece.N);
                m.Pieces.Add(piece);
            }
            if (m.Pieces.Count == 0) throw new Failure(Two.T("ما في الملف أي مجسم", "There is no mesh in the file"));
            // OBJ files are written Y up (Blender's own choice): x, y, z -> x, -z, y
            m.Transform(new double[] { 1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0 });
            return m;
        }
    }

    // ---- glTF 2.0 (.glb, .gltf) ----------------------------------------------------------------------------------
    static class Gltf
    {
        public static CarModel Read(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            string text; byte[] bin = null;
            if (file.Length >= 12 && file[0] == 'g' && file[1] == 'l' && file[2] == 'T' && file[3] == 'F')
            {
                int at = 12; text = null;
                while (at + 8 <= file.Length)
                {
                    int len = BitConverter.ToInt32(file, at); uint type = BitConverter.ToUInt32(file, at + 4);
                    if (len < 0 || at + 8 + len > file.Length) break;
                    if (type == 0x4E4F534A) text = Encoding.UTF8.GetString(file, at + 8, len);
                    else if (type == 0x004E4942 && bin == null) { bin = new byte[len]; Buffer.BlockCopy(file, at + 8, bin, 0, len); }
                    at += 8 + ((len + 3) & ~3);
                }
                if (text == null) throw new Failure(Two.T("ملف glb ناقص", "The glb file is incomplete"));
            }
            else text = Encoding.UTF8.GetString(file);
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 };
            Dictionary<string, object> g;
            try { g = js.Deserialize<Dictionary<string, object>>(text); }
            catch (Exception e) { throw new Failure(Two.T("ملف glTF ما انقرى: ", "The glTF file could not be read: ") + e.Message); }
            foreach (var ext in List(g, "extensionsRequired"))
            {
                string s = ext as string ?? "";
                if (s.Contains("draco") || s.Contains("meshopt"))
                    throw new Failure(Two.T("الملف مضغوط (", "The file is compressed (") + s + Two.T("): صدّره من بلندر بدون ضغط (Compression مطفي) وجرب مرة ثانية", "): export it from Blender without Compression and try again"));
            }
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            var buffers = new List<byte[]>();
            foreach (var b in List(g, "buffers"))
            {
                var d = (Dictionary<string, object>)b;
                object uri;
                if (!d.TryGetValue("uri", out uri) || uri == null) { buffers.Add(bin ?? new byte[0]); continue; }
                string u = (string)uri;
                if (u.StartsWith("data:")) buffers.Add(Convert.FromBase64String(u.Substring(u.IndexOf(',') + 1)));
                else
                {
                    string f = Path.Combine(dir, Uri.UnescapeDataString(u));
                    if (!File.Exists(f)) throw new Failure(Two.T("ملف glTF يحتاج الملف اللي جنبه: ", "The glTF file needs the file beside it: ") + u);
                    buffers.Add(File.ReadAllBytes(f));
                }
            }
            var views = List(g, "bufferViews"); var accs = List(g, "accessors");
            var meshes = List(g, "meshes"); var nodes = List(g, "nodes"); var mats = List(g, "materials");
            var m = new CarModel { Kind = "gltf" };
            // the materials' own looks: a picture of the file's (read when asked for) or one plain colour
            var looks = new string[mats.Count]; var turn = new double[mats.Count][];
            {
                var texs = List(g, "textures"); var imgs = List(g, "images");
                m.Textures = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                m.Pictures = new Dictionary<string, Func<Pic>>(StringComparer.OrdinalIgnoreCase);
                for (int k = 0; k < mats.Count; k++)
                {
                    var mat = (Dictionary<string, object>)mats[k];
                    var pbr = mat.ContainsKey("pbrMetallicRoughness") ? mat["pbrMetallicRoughness"] as Dictionary<string, object> : null;
                    double[] c = { 1, 1, 1 };
                    if (pbr != null)
                    {
                        var f = List(pbr, "baseColorFactor");
                        for (int a = 0; a < 3 && a < f.Count; a++) c[a] = Math.Pow(Math.Max(0, Math.Min(1, Convert.ToDouble(f[a]))), 1 / 2.2);
                    }
                    int image = -1;
                    var bt = pbr != null && pbr.ContainsKey("baseColorTexture") ? pbr["baseColorTexture"] as Dictionary<string, object> : null;
                    if (bt != null && bt.ContainsKey("index"))
                    {
                        int ti = Convert.ToInt32(bt["index"]);
                        if (ti >= 0 && ti < texs.Count)
                        {
                            var tx = (Dictionary<string, object>)texs[ti];
                            if (tx.ContainsKey("source")) image = Convert.ToInt32(tx["source"]);
                        }
                        var ex = bt.ContainsKey("extensions") ? bt["extensions"] as Dictionary<string, object> : null;
                        var tt = ex != null && ex.ContainsKey("KHR_texture_transform") ? ex["KHR_texture_transform"] as Dictionary<string, object> : null;
                        if (tt != null)
                        {
                            var of = List(tt, "offset"); var sc = List(tt, "scale");
                            turn[k] = new[] { sc.Count > 1 ? Convert.ToDouble(sc[0]) : 1, sc.Count > 1 ? Convert.ToDouble(sc[1]) : 1, of.Count > 1 ? Convert.ToDouble(of[0]) : 0, of.Count > 1 ? Convert.ToDouble(of[1]) : 0 };
                        }
                    }
                    if (image >= 0 && image < imgs.Count)
                    {
                        looks[k] = "picture" + image;
                        if (!m.Pictures.ContainsKey(looks[k]))
                        {
                            var im = (Dictionary<string, object>)imgs[image];
                            m.Pictures[looks[k]] = () => Picture(im, views, buffers, dir);
                        }
                    }
                    else
                    {
                        CarModel.ByWord(mat.ContainsKey("name") ? mat["name"] as string : null, c);
                        looks[k] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "colour {0:0.000} {1:0.000} {2:0.000}", c[0], c[1], c[2]);
                        m.Textures[looks[k]] = new[] { c[0], c[1], c[2], 0 };
                    }
                }
            }
            // every scene's roots (else every node without a parent)
            var roots = new List<int>();
            var scenes = List(g, "scenes");
            if (scenes.Count > 0)
            {
                int si = g.ContainsKey("scene") ? Convert.ToInt32(g["scene"]) : 0;
                if (si < 0 || si >= scenes.Count) si = 0;
                foreach (var n in List((Dictionary<string, object>)scenes[si], "nodes")) roots.Add(Convert.ToInt32(n));
            }
            else
            {
                var child = new HashSet<int>();
                foreach (var n in nodes) foreach (var c in List((Dictionary<string, object>)n, "children")) child.Add(Convert.ToInt32(c));
                for (int i = 0; i < nodes.Count; i++) if (!child.Contains(i)) roots.Add(i);
            }
            var id = new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 };
            var stack = new Stack<KeyValuePair<int, double[]>>();
            foreach (int r in roots) stack.Push(new KeyValuePair<int, double[]>(r, id));
            int guard = 0;
            while (stack.Count > 0 && guard++ < 1000000)
            {
                var it = stack.Pop();
                if (it.Key < 0 || it.Key >= nodes.Count) continue;
                var n = (Dictionary<string, object>)nodes[it.Key];
                double[] world = Mul(it.Value, Local(n));
                foreach (var c in List(n, "children")) stack.Push(new KeyValuePair<int, double[]>(Convert.ToInt32(c), world));
                if (!n.ContainsKey("mesh")) continue;
                int mi = Convert.ToInt32(n["mesh"]);
                if (mi < 0 || mi >= meshes.Count) continue;
                var mesh = (Dictionary<string, object>)meshes[mi];
                string name = Str(n, "name");
                if (name == "") name = Str(mesh, "name");
                foreach (var po in List(mesh, "primitives"))
                {
                    var prim = (Dictionary<string, object>)po;
                    int mode = prim.ContainsKey("mode") ? Convert.ToInt32(prim["mode"]) : 4;
                    if (mode < 4) continue;
                    var at = prim.ContainsKey("attributes") ? prim["attributes"] as Dictionary<string, object> : null;
                    if (at == null || !at.ContainsKey("POSITION")) continue;
                    double[] pos = Floats(accs, views, buffers, Convert.ToInt32(at["POSITION"]), 3);
                    double[] nrm = at.ContainsKey("NORMAL") ? Floats(accs, views, buffers, Convert.ToInt32(at["NORMAL"]), 3) : null;
                    if (nrm != null && nrm.Length != pos.Length) nrm = null;
                    int[] idx;
                    if (prim.ContainsKey("indices")) idx = Ints(accs, views, buffers, Convert.ToInt32(prim["indices"]));
                    else { idx = new int[pos.Length / 3]; for (int i = 0; i < idx.Length; i++) idx[i] = i; }
                    var tris = new List<int>();
                    int nv = pos.Length / 3;
                    if (mode == 4) for (int i = 0; i + 2 < idx.Length; i += 3) Tri(tris, idx[i], idx[i + 1], idx[i + 2], nv);
                    else if (mode == 5) for (int i = 0; i + 2 < idx.Length; i++) { if ((i & 1) == 0) Tri(tris, idx[i], idx[i + 1], idx[i + 2], nv); else Tri(tris, idx[i + 1], idx[i], idx[i + 2], nv); }
                    else if (mode == 6) for (int i = 1; i + 1 < idx.Length; i++) Tri(tris, idx[0], idx[i], idx[i + 1], nv);
                    if (tris.Count == 0) continue;
                    string mat = "", look = ""; bool solid = false;
                    double[] uv = at.ContainsKey("TEXCOORD_0") ? Floats(accs, views, buffers, Convert.ToInt32(at["TEXCOORD_0"]), 2) : null;
                    if (uv != null && uv.Length != nv * 2) uv = null;
                    if (prim.ContainsKey("material"))
                    {
                        int k = Convert.ToInt32(prim["material"]);
                        if (k >= 0 && k < mats.Count)
                        {
                            mat = Str((Dictionary<string, object>)mats[k], "name");
                            look = looks[k]; solid = Str((Dictionary<string, object>)mats[k], "alphaMode") != "BLEND" && !(((Dictionary<string, object>)mats[k]).ContainsKey("extensions") && ((Dictionary<string, object>)((Dictionary<string, object>)mats[k])["extensions"]).ContainsKey("KHR_materials_transmission"));
                            if (uv != null && turn[k] != null)
                                for (int i = 0; i < nv; i++) { uv[i * 2] = uv[i * 2] * turn[k][0] + turn[k][2]; uv[i * 2 + 1] = uv[i * 2 + 1] * turn[k][1] + turn[k][3]; }
                        }
                    }
                    // (a piece of one plain colour needs places on a picture all the same: any will do)
                    if (uv == null && look != "") uv = new double[nv * 2];
                    CarModel.Apply(pos, world, true);
                    if (nrm != null) { CarModel.Apply(nrm, world, false); CarModel.Normalise(nrm); }
                    bool mirror = Det(world) < 0;
                    var T = tris.ToArray();
                    if (mirror) for (int i = 0; i < T.Length; i += 3) { int s = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = s; }
                    m.Pieces.Add(new Piece { Name = name, Material = mat, Texture = look, UV = uv, P = pos, N = nrm, T = T, Solid = solid });
                }
            }
            if (m.Pieces.Count == 0) throw new Failure(Two.T("ما في الملف أي مجسم", "There is no mesh in the file"));
            // glTF is Y up, -Z forward: x, y, z -> x, -z, y
            m.Transform(new double[] { 1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0 });
            return m;
        }

        // One of the file's pictures (png or jpeg, inside the file or beside it), or null when it cannot be read.
        static Pic Picture(Dictionary<string, object> image, List<object> views, List<byte[]> buffers, string dir)
        {
            try
            {
                byte[] data = null;
                if (image.ContainsKey("bufferView"))
                {
                    var v = (Dictionary<string, object>)views[Convert.ToInt32(image["bufferView"])];
                    byte[] buf = buffers[Convert.ToInt32(v["buffer"])];
                    int off = v.ContainsKey("byteOffset") ? Convert.ToInt32(v["byteOffset"]) : 0, len = Convert.ToInt32(v["byteLength"]);
                    data = new byte[len]; Buffer.BlockCopy(buf, off, data, 0, len);
                }
                else
                {
                    string u = Str(image, "uri");
                    if (u.StartsWith("data:")) data = Convert.FromBase64String(u.Substring(u.IndexOf(',') + 1));
                    else if (u != "" && File.Exists(Path.Combine(dir, Uri.UnescapeDataString(u)))) data = File.ReadAllBytes(Path.Combine(dir, Uri.UnescapeDataString(u)));
                }
                if (data == null) return null;
                using (var ms = new MemoryStream(data))
                using (var src = new System.Drawing.Bitmap(ms))
                using (var bmp = src.Clone(new System.Drawing.Rectangle(0, 0, src.Width, src.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    var p = new Pic(bmp.Width, bmp.Height);
                    var bd = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    var row = new byte[bmp.Width * 4];
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), row, 0, row.Length);
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            int o = (y * bmp.Width + x) * 4;
                            p.D[o] = row[x * 4 + 2]; p.D[o + 1] = row[x * 4 + 1]; p.D[o + 2] = row[x * 4]; p.D[o + 3] = row[x * 4 + 3];
                        }
                    }
                    bmp.UnlockBits(bd);
                    return p;
                }
            }
            catch (Exception) { return null; }
        }

        static void Tri(List<int> t, int a, int b, int c, int nv)
        {
            if (a == b || b == c || a == c || a < 0 || b < 0 || c < 0 || a >= nv || b >= nv || c >= nv) return;
            t.Add(a); t.Add(b); t.Add(c);
        }

        static List<object> List(Dictionary<string, object> d, string key)
        {
            object o;
            var res = new List<object>();
            if (d != null && d.TryGetValue(key, out o) && o is System.Collections.IEnumerable && !(o is string))
                foreach (var x in (System.Collections.IEnumerable)o) res.Add(x);
            return res;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object o;
            return d != null && d.TryGetValue(key, out o) && o is string ? (string)o : "";
        }

        static double Det(double[] m)
        {
            return m[0] * (m[5] * m[10] - m[6] * m[9]) - m[1] * (m[4] * m[10] - m[6] * m[8]) + m[2] * (m[4] * m[9] - m[5] * m[8]);
        }

        // 3x4 row matrices: a * b (b first)
        static double[] Mul(double[] a, double[] b)
        {
            var r = new double[12];
            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 4; j++)
                    r[i * 4 + j] = a[i * 4] * b[j] + a[i * 4 + 1] * b[4 + j] + a[i * 4 + 2] * b[8 + j] + (j == 3 ? a[i * 4 + 3] : 0);
            }
            return r;
        }

        static double[] Local(Dictionary<string, object> n)
        {
            var mat = List(n, "matrix");
            if (mat.Count == 16)
            {
                var c = mat.Select(Convert.ToDouble).ToArray();          // column major
                return new[] { c[0], c[4], c[8], c[12], c[1], c[5], c[9], c[13], c[2], c[6], c[10], c[14] };
            }
            double[] t = { 0, 0, 0 }, q = { 0, 0, 0, 1 }, s = { 1, 1, 1 };
            var l = List(n, "translation"); if (l.Count == 3) t = l.Select(Convert.ToDouble).ToArray();
            l = List(n, "rotation"); if (l.Count == 4) q = l.Select(Convert.ToDouble).ToArray();
            l = List(n, "scale"); if (l.Count == 3) s = l.Select(Convert.ToDouble).ToArray();
            double x = q[0], y = q[1], z = q[2], w = q[3];
            return new[] {
                (1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y - z * w) * s[1], 2 * (x * z + y * w) * s[2], t[0],
                2 * (x * y + z * w) * s[0], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z - x * w) * s[2], t[1],
                2 * (x * z - y * w) * s[0], 2 * (y * z + x * w) * s[1], (1 - 2 * (x * x + y * y)) * s[2], t[2] };
        }

        class Acc
        {
            public byte[] Data; public int At, Stride, Count, Type, Width; public bool Norm;
        }

        static Acc Open(List<object> accs, List<object> views, List<byte[]> buffers, int index)
        {
            if (index < 0 || index >= accs.Count) throw new Failure(Two.T("ملف glTF ناقص (accessor)", "The glTF file is incomplete (accessor)"));
            var a = (Dictionary<string, object>)accs[index];
            if (a.ContainsKey("sparse")) throw new Failure(Two.T("ملف glTF فيه بيانات sparse: صدّره من بلندر من جديد", "The glTF file has sparse data: export it from Blender again"));
            var r = new Acc();
            r.Type = Convert.ToInt32(a["componentType"]);
            r.Count = Convert.ToInt32(a["count"]);
            string type = Str(a, "type");
            r.Width = type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : type == "MAT4" ? 16 : 1;
            r.Norm = a.ContainsKey("normalized") && a["normalized"] is bool && (bool)a["normalized"];
            if (!a.ContainsKey("bufferView")) { r.Data = new byte[r.Count * r.Width * 4]; r.Stride = r.Width * Size(r.Type); return r; }
            int vi = Convert.ToInt32(a["bufferView"]);
            if (vi < 0 || vi >= views.Count) throw new Failure(Two.T("ملف glTF ناقص (bufferView)", "The glTF file is incomplete (bufferView)"));
            var v = (Dictionary<string, object>)views[vi];
            int bi = Convert.ToInt32(v["buffer"]);
            if (bi < 0 || bi >= buffers.Count) throw new Failure(Two.T("ملف glTF ناقص (buffer)", "The glTF file is incomplete (buffer)"));
            r.Data = buffers[bi];
            r.At = (v.ContainsKey("byteOffset") ? Convert.ToInt32(v["byteOffset"]) : 0) + (a.ContainsKey("byteOffset") ? Convert.ToInt32(a["byteOffset"]) : 0);
            r.Stride = v.ContainsKey("byteStride") ? Convert.ToInt32(v["byteStride"]) : 0;
            if (r.Stride == 0) r.Stride = r.Width * Size(r.Type);
            if (r.Count > 0 && (long)r.At + (long)(r.Count - 1) * r.Stride + r.Width * Size(r.Type) > r.Data.Length) throw new Failure(Two.T("ملف glTF ناقص (البيانات أقصر من المكتوب)", "The glTF file is incomplete (data shorter than stated)"));
            return r;
        }

        static int Size(int type) { return type == 5120 || type == 5121 ? 1 : type == 5122 || type == 5123 ? 2 : 4; }

        static double One(Acc a, int o)
        {
            switch (a.Type)
            {
                case 5126: return BitConverter.ToSingle(a.Data, o);
                case 5120: { double v = (sbyte)a.Data[o]; return a.Norm ? Math.Max(v / 127.0, -1) : v; }
                case 5121: return a.Norm ? a.Data[o] / 255.0 : a.Data[o];
                case 5122: { double v = BitConverter.ToInt16(a.Data, o); return a.Norm ? Math.Max(v / 32767.0, -1) : v; }
                case 5123: return a.Norm ? BitConverter.ToUInt16(a.Data, o) / 65535.0 : BitConverter.ToUInt16(a.Data, o);
                default: return BitConverter.ToUInt32(a.Data, o);
            }
        }

        static double[] Floats(List<object> accs, List<object> views, List<byte[]> buffers, int index, int width)
        {
            var a = Open(accs, views, buffers, index);
            var r = new double[a.Count * width];
            int sz = Size(a.Type);
            for (int i = 0; i < a.Count; i++)
                for (int k = 0; k < width && k < a.Width; k++) r[i * width + k] = One(a, a.At + i * a.Stride + k * sz);
            return r;
        }

        static int[] Ints(List<object> accs, List<object> views, List<byte[]> buffers, int index)
        {
            var a = Open(accs, views, buffers, index);
            var r = new int[a.Count];
            for (int i = 0; i < a.Count; i++)
            {
                int o = a.At + i * a.Stride;
                r[i] = a.Type == 5121 ? a.Data[o] : a.Type == 5123 ? BitConverter.ToUInt16(a.Data, o) : (int)BitConverter.ToUInt32(a.Data, o);
            }
            return r;
        }
    }
}

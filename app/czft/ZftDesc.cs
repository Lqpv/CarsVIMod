// ZftDesc.cs: the description of a car that ZftWriter turns into a model file (.zft): only what cannot be computed.
// Every default is the value that all 15 fully read stock cars hold, or 0 where the caller has to fill the field.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;

namespace Czft
{
    /// <summary>One car file. Bones: the root first, a parent always before its children.</summary>
    public class CarDesc
    {
        public string Name;                                                 // the file's name without .zft
        public List<ZwBone> Bones = new List<ZwBone>();
        public List<ZwJoint> Joints = new List<ZwJoint>();
        public List<ZwMaterial> Materials = new List<ZwMaterial>();
        public List<List<ZwModel>> Lods = new List<List<ZwModel>>();        // at most 4 levels, near to far; null = level not there
        public List<ZwShape> Collision = new List<ZwShape>();
        public List<ZwWindow> Windows = new List<ZwWindow>();
        public List<ZwLamp> Lamps = new List<ZwLamp>();                     // null = no lamp block (the far file, <name>.zft)
        public ZwTuning Tuning = new ZwTuning();
        public Dictionary<string, ZwGroup> Groups = new Dictionary<string, ZwGroup>();     // by bone name; a bone not named here gets new ZwGroup()
    }

    public class ZwBone
    {
        public string Name;
        public int Parent = -1;                                             // number in CarDesc.Bones; -1 for the root only
        public float[] Rotation = { 0, 0, 0, 1 };                           // x y z w
        public float[] Translation = { 0, 0, 0 };
        public float[] Scale = { 1, 1, 1 };
        public uint Flags;                                                  // bits 0x1000 (has children) and 0x8 (has a limit) are set by the writer
    }

    public class ZwJoint { public uint BoneHash; public float[] Min, Max; }     // BoneHash = ZftWriter.Joaat(bone name)

    public class ZwMaterial { public uint Shader; public byte B18, Bucket; public List<ZwParam> Params = new List<ZwParam>(); }

    /// <summary>A shader parameter: a texture place (texture places come first) or a constant of 1 to 4 floats.</summary>
    public class ZwParam
    {
        public uint Name;
        public bool IsTexture, HasTexture;                                  // a texture place may be empty
        public uint Hash32; public ulong Hash64;
        public byte[] Value;                                                // a constant's bytes: 4, 8, 12 or 16

        public static ZwParam Texture(uint name, uint hash32, ulong hash64) { return new ZwParam { Name = name, IsTexture = true, HasTexture = true, Hash32 = hash32, Hash64 = hash64 }; }
        public static ZwParam NoTexture(uint name) { return new ZwParam { Name = name, IsTexture = true }; }
        public static ZwParam Constant(uint name, params float[] v)
        {
            byte[] b = new byte[v.Length * 4]; Buffer.BlockCopy(v, 0, b, 0, b.Length);
            return new ZwParam { Name = name, Value = b };
        }
    }

    public class ZwModel { public List<ZwGeometry> Geometries = new List<ZwGeometry>(); }

    public class ZwGeometry
    {
        public byte[] Id = new byte[7];
        public float[] PositionOffset, PositionScale;                       // metres = packed number x scale + offset
        public int PositionMode = 2;                                        // which axes the three packed numbers are: 0 = z y x, 1 = z x y, 2 = x y z
        public int Material;                                                // number in CarDesc.Materials
        public List<ZwStream> Streams = new List<ZwStream>();
        public int[] Triangles;                                             // three vertex numbers a triangle
        public int Bone;                                                    // the geometry's bone when it has no bone stream (slot 20)
        public bool Tail;                                                   // bone stream with several bones a vertex: write the meshlets' bones
    }

    /// <summary>One vertex stream: Data holds the elements as the file stores them (Size bytes a vertex, little endian).</summary>
    public class ZwStream
    {
        public int Slot, Size, Format;                                      // Format = the DXGI number
        public byte[] Data;

        public ZwStream() { }
        public ZwStream(int slot, int size, int format, byte[] data) { Slot = slot; Size = size; Format = format; Data = data; }
        /// <summary>any array of numbers (ulong[], uint[], ushort[], short[], float[], byte[]), all vertices one after the other</summary>
        public static ZwStream From(int slot, int size, int format, Array values)
        {
            byte[] b = new byte[Buffer.ByteLength(values)]; Buffer.BlockCopy(values, 0, b, 0, b.Length);
            return new ZwStream(slot, size, format, b);
        }
        /// <summary>slot 0: the packed word of a place (a, b: 24 bits, c: 16 bits)</summary>
        public static ulong PackPosition(uint a, uint b, uint c) { return (ulong)a << 8 | (b & 0xFF) | (ulong)(b >> 8) << 32 | (ulong)c << 48; }
    }

    /// <summary>One collision shape on a bone, in the bone's own frame. Kinds the writer makes: 3 box, 4 mesh, 8 disc.</summary>
    public class ZwShape
    {
        public string Bone;
        public int Type;
        public byte Flags = 1;                                              // mesh: 67 with octant lists, 65 without
        public uint RefCount = 2, MaterialLo, MaterialHi;
        public uint? NameHash;                                              // null = Joaat(Bone)
        public double Margin;                                               // box, mesh
        public double[] Half;                                               // box: x y z
        public double Radius, HalfWidth;                                    // disc
        public double[][] Points; public int[][] Triangles;                 // mesh
        public ulong[] Materials; public byte[] PolygonMaterials;           // mesh: surfaces, and the surface number of every triangle
        public byte MeshWordDa = 1;                                         // mesh +0xDA, 1 in every stock mesh
        public float[][] Place;                                             // null = the bone's place, else row x, row y, row z, position (car space)
        public float[] RecordRotation = { 0, 0, 0, 1 }, RecordOffset = { 0, 0, 0 };
    }

    /// <summary>One breakable window.</summary>
    public class ZwWindow
    {
        public float[] Matrix;                                              // 15 numbers
        public float Matrix33 = 1;
        public int Child;                                                   // number in CarDesc.Collision
        public int Geometry;                                                // number of the glass geometry in the first model
        public int Columns = 1;
        public float Float58, Float5C, Float64;
        public ushort Word60, Flags = 2;
        public ZwRun[][] Grid;                                              // rows of one or two runs; null = a window without a grid (Columns = 1)
    }

    public class ZwRun { public int Start; public byte[] Cells; }

    public class ZwLamp { public int Bone; public float Value; }            // bone number, lit area in m2

    /// <summary>The fields of a collision group that do not follow from the bones.</summary>
    public class ZwGroup
    {
        public ushort U16_22 = 0xFFFF, U16_24 = 0xFFFF, U16_26 = 0xFFFF, U16_60 = 0xFFFF;
        public double Strength = 100, ForceTransmissionScaleUp = 0.25, ForceTransmissionScaleDown = 0.25, JointStiffness = 0, MinDamageForce = 100, DamageHealth = 1000;
        public double Half34 = 0, Half36 = 0, Half38 = 1, Half3A = 0.5, Half3C = 0, Half3E = 0, Half40 = -1, Half42 = -1, Half44 = 0, Half46 = -1, Half48 = -1;
        public byte[] Scales4A = { 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C, 0, 0x3C };   // eleven half floats 1.0
        public double Half62 = 0, Half64 = 0, Half66 = 100, Half6A = 1, Half6C = 1, Half6E = 1;
    }

    public class ZwTuning
    {
        // file
        public int HeaderMarkA = 6, HeaderMarkB = 2;
        // root
        public ushort RootU16_30 = 1, RootU16_32 = 1, RootU16_D8 = 0xFFFF;
        public uint RootCentreW = 0xD418625C;
        public float RootFloatB8 = 8.063508033752441f, RootFloatCC = 1, RootFloatD0 = 0.699999988079071f;
        public float[] RootFloatC0 = { -1, -1, -1 };
        // archetype
        public uint ArchType = 2;
        public ulong ArchTypeFlags = 0x3F, ArchIncludeFlags = 0xFFFFFFFFFFFFFFFF;
        public ushort ArchPropertyFlags = 0, ArchRefCount = 1, ArchU16_3C = 0xFFFF;
        public float GravityFactor = 1, MaxSpeed = 150, MaxAngularSpeed = 6.2831854820251465f, BuoyancyFactor = 1;
        public float[] DampingLinearC = { 0.02f, 0.02f, 0.02f, 0 }, DampingLinearV = { 0.02f, 0.02f, 0.02f, 0 }, DampingLinearV2 = { 0.01f, 0.01f, 0.01f, 0 };
        public float[] DampingAngularC = { 0.02f, 0.02f, 0.02f, 0 }, DampingAngularV = { 0.02f, 0.02f, 0.02f, 0 }, DampingAngularV2 = { 0.01f, 0.01f, 0.01f, 0 };
        // drawable
        public string DrawableName;                                         // null = <name>.#ft
        public string SkeletonName = "skel";
        public float[] LodDistances = { 15, 9998, 9998, 9998 };
        public uint[] LodMasks;                                             // null = from the materials' buckets, as in stock files
        public ulong[] WordsB8 = { 3, 0, 1 };
        public ushort Word100 = 1, Word102 = 48267;
        // skeleton
        public int MapSize = 0;                                             // 0 = the smallest table (32, 64 ..) that is at most three quarters full
        public uint LampWordA = 0x9D77F0D8, LampWordB = 0x5CA5A79B, Signature2 = 0x8B18A7FC;
        // composite bound
        public byte CompositeFlags = 1;
        public ushort CompositePartIndex = 0;
        public uint CompositeNameHash = 0, CompositeRefCount = 2, CompositeMaterialLo = 0, CompositeMaterialHi = 0, Composite9C = 7;
        public int NameMapGroups = 0;                                       // 0 = 4 up to 51 shapes, else 8, doubled until the names fit
        // list of extra bounds (the writer makes it empty)
        public uint ExtraU32C = 0x10;
    }
}

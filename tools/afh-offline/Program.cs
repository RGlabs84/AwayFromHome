// AFHOffline: the Keeper Stone store's blob reader and width rule, checked against the BUILT AwayFromHome.dll.
// The blobs are written by hand in vanilla's 1.0.32 layout (Inventory.Save, Inventory.cs:835-843; ItemData.Save,
// ItemDrop.cs:465-), because ItemData.Save itself needs a live prefab for the hash.
using System;
using System.Collections.Generic;
using System.Reflection;
using AwayFromHome;

static class Program
{
    static int pass, fail;
    static void Check(bool ok, string id, string what, string detail)
    {
        if (ok) pass++; else fail++;
        System.Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {id}  {what}  ({detail})");
    }

    // One item record, the fields ItemData.Save writes. Flags: 4 quality, 8 stack, 0x20 crafter, 0x40 prefab hash, 0x80 custom data.
    static void Item(ZPackage p, int x, int y, int stack, bool crafter = false, bool custom = false, int quality = 1)
    {
        int flags = 0x40 | (stack != 1 ? 8 : 0) | (quality != 1 ? 4 : 0) | (crafter ? 0x20 : 0) | (custom ? 0x80 : 0);
        p.Write(10000);              // durability * 100
        p.Write((byte)x); p.Write((byte)y); p.Write((byte)0); p.Write((byte)flags);
        if ((flags & 4) != 0) p.Write((ushort)quality);
        if ((flags & 8) != 0) p.Write((ushort)stack);
        if (crafter) { p.Write(123456789L); p.Write("Crafter"); }
        p.Write("Wood".GetHashCode());
        if (custom) { p.WriteNumItems(1); p.Write("k"); p.Write("v"); }
        p.Write((byte)0);            // ChunksNCheats byte (item version 109+)
    }

    static byte[] Blob(int version, params Action<ZPackage>[] items)
    {
        var p = new ZPackage();
        p.Write(version);
        p.Write((ushort)items.Length);
        foreach (var i in items) i(p);
        return p.GetArray();
    }

    static string S(KeeperStore.StoreExtent e) => $"count {e.Count}, maxX {e.MaxX}, maxY {e.MaxY}, positionsKnown {e.PositionsKnown}";

    static int Main()
    {
        Assembly afh = typeof(KeeperStore).Assembly;
        System.Console.WriteLine($"AwayFromHome.dll: {afh.Location}");
        object Const(Type t, string n) => t.GetField(n, BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue();

        Check((string)Const(typeof(KeeperStore), "ChildName") == "AFH_Store", "O1", "contract: the store child is named AFH_Store", $"{Const(typeof(KeeperStore), "ChildName")}");
        Check((string)Const(typeof(KeeperStore), "ServingOfKey") == "afh_serving_of", "O2", "contract: the serving mark is afh_serving_of", $"{Const(typeof(KeeperStore), "ServingOfKey")}");
        Check((int)Const(typeof(KeeperStore), "DefaultWidth") == 4 && (int)Const(typeof(KeeperStore), "DefaultHeight") == 2
              && (int)Const(typeof(KeeperStore), "MinSize") == 1 && (int)Const(typeof(KeeperStore), "MaxSize") == 8,
              "O3", "defaults 4 x 2, limits 1 to 8", $"{Const(typeof(KeeperStore), "DefaultWidth")} x {Const(typeof(KeeperStore), "DefaultHeight")}, {Const(typeof(KeeperStore), "MinSize")}-{Const(typeof(KeeperStore), "MaxSize")}");
        Check((string)Const(typeof(Plugin), "PluginVersion") == "1.0.19", "O4", "PluginVersion is 1.0.19", $"{Const(typeof(Plugin), "PluginVersion")}");

        var empty = KeeperStore.ReadExtent(null);
        Check(empty.Count == 0 && empty.PositionsKnown && empty.MaxX == -1, "O5", "no blob = an empty store", S(empty));
        var zero = KeeperStore.ReadExtent(Blob(110));
        Check(zero.Count == 0 && zero.PositionsKnown, "O6", "a saved empty store (version 110, 0 items) reads as empty", S(zero));

        byte[] three = Blob(110, p => Item(p, 0, 0, 10), p => Item(p, 5, 0, 1, crafter: true), p => Item(p, 2, 1, 3, custom: true, quality: 2));
        var e3 = KeeperStore.ReadExtent(three);
        Check(e3.Count == 3 && e3.PositionsKnown && e3.MaxX == 5 && e3.MaxY == 1, "O7", "3 stacks (stack, crafter, custom data, quality) read as count 3, furthest column 6, row 2", S(e3));
        var e108 = KeeperStore.ReadExtent(Blob(108, p => { p.Write(10000); p.Write((byte)3); p.Write((byte)0); p.Write((byte)0); p.Write((byte)0x40); p.Write(1); }));
        Check(e108.Count == 1 && e108.MaxX == 3 && e108.PositionsKnown, "O8", "item version 108 (no cheats byte) reads too", S(e108));

        byte[] cut = new byte[three.Length - 6]; Array.Copy(three, cut, cut.Length);
        var ec = KeeperStore.ReadExtent(cut);
        Check(ec.Count == 3 && !ec.PositionsKnown, "O9", "a cut-off blob still reports its declared 3 stacks (the admin guard refuses it) and unknown positions", S(ec));
        var old = new ZPackage(); old.Write(106); old.Write(4);
        var eo = KeeperStore.ReadExtent(old.GetArray());
        Check(eo.Count == 4 && !eo.PositionsKnown, "O10", "a pre-108 blob reports its count and unknown positions", S(eo));
        var junk = KeeperStore.ReadExtent(new byte[] { 1, 2 });
        Check(junk.Count == 0 && junk.PositionsKnown, "O11", "an unreadable 2-byte blob is empty, not an exception", S(junk));

        var cases = new List<(int cfg, KeeperStore.StoreExtent e, int want, string what)>
        {
            (4, empty, 4, "empty, StoreWidth 4"),
            (4, e3, 6, "column 6 used, StoreWidth 4 -> grows to 6"),
            (6, e3, 6, "column 6 used, StoreWidth 6"),
            (8, e3, 8, "column 6 used, StoreWidth 8 -> 8"),
            (2, KeeperStore.ReadExtent(Blob(110, p => Item(p, 1, 0, 1))), 2, "column 2 used, StoreWidth 2"),
            (2, ec, 4, "positions unknown, StoreWidth 2 -> 1.0.18's 4"),
            (6, ec, 6, "positions unknown, StoreWidth 6"),
            (0, empty, 1, "StoreWidth below 1 -> 1"),
        };
        int n = 12;
        foreach (var c in cases)
        {
            int got = KeeperStore.EffectiveWidth(c.cfg, c.e);
            Check(got == c.want, "O" + n++, "width rule: " + c.what, $"got {got}, want {c.want}");
        }

        System.Console.WriteLine($"==== VERDICT: {(fail == 0 ? "PASS" : "FAIL")}  ({fail} failed of {pass + fail} checks)");
        return fail == 0 ? 0 : 1;
    }
}

using Jibbers.Sdk;

namespace HankModPack;

/// <summary>
/// Where the pack keeps its own files: everything is in <c>JibbersMods/Hank Mod Pack</c>, nothing loose in <c>JibbersMods</c>.
/// A file an earlier version left in <c>JibbersMods</c> is moved there the first time it is asked for. The one-time markers
/// (the old <c>*.done</c> files) are folded into a single <c>state.txt</c> and the loose marker files are deleted.
/// </summary>
internal static class PackFiles
{
    internal static string Dir => System.IO.Path.Combine(Bootstrap.ModsDir, "Hank Mod Pack");
    static readonly object gate = new();
    /// <summary>How the pack writes its .json files. The resolver is needed: without it, a list of plain values (the favourite commands) could not be written at all.</summary>
    internal static readonly System.Text.Json.JsonSerializerOptions Json = new() { WriteIndented = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() };
    static HashSet<string>? done;

    /// <summary>The path of a pack file; a copy left in the old place is moved (or deleted when the new place has one already).</summary>
    internal static string Of(string name)
    {
        var dst = System.IO.Path.Combine(Dir, name);
        try
        {
            Directory.CreateDirectory(Dir);
            var old = System.IO.Path.Combine(Bootstrap.ModsDir, name);
            if (File.Exists(old))
            {
                if (File.Exists(dst)) File.Delete(old); else File.Move(old, dst);
            }
        }
        catch { /* the file stays where it is: it is read from the new place or created there */ }
        return dst;
    }

    /// <summary>At load: moves every pack file an earlier version left loose in JibbersMods, and folds the old *.done markers into state.txt.</summary>
    internal static void Tidy()
    {
        try
        {
            foreach (var n in new[] { "POV rig.json", "Camera Presets.json", "quick_menu_keyboard.json", "quick_menu_favorites.json", "quick_menu_sets.json" }) Of(n);
            foreach (var f in Directory.GetFiles(Bootstrap.ModsDir, "*.done"))
            {
                var n = System.IO.Path.GetFileName(f);
                if (n.StartsWith("quick_menu_") || n.StartsWith("quick_actions_")) Done(n);
            }
        }
        catch { }
    }

    /// <summary>Once per version of this cleanup: removes what earlier versions left behind and nothing uses any more, for everyone. Only what is certainly obsolete:
    /// loose copies already moved into the pack folder, old folders whose content now lives in the pack folder, temp / backup files and empty sub-folders.</summary>
    internal static void Cleanup(Action<string> log)
    {
        const string marker = "pack_cleanup_1";
        try
        {
            if (Done(marker)) return;
            var removed = 0;
            void Del(string path, bool dir = false)
            {
                try { if (dir) Directory.Delete(path, true); else File.Delete(path); removed++; log("cleanup: removed " + path); } catch { }
            }
            static bool HasFiles(string d) { try { return Directory.Exists(d) && Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any(); } catch { return false; } }
            var mods = Bootstrap.ModsDir;
            // loose files an earlier version left in JibbersMods, now kept in the pack folder
            foreach (var n in new[] { "POV rig.json", "Camera Presets.json", "quick_menu_keyboard.json", "quick_menu_favorites.json", "quick_menu_sets.json" })
            { var old = System.IO.Path.Combine(mods, n); if (File.Exists(old) && File.Exists(System.IO.Path.Combine(Dir, n))) Del(old); }
            foreach (var f in Directory.GetFiles(mods, "*.done")) { var n = System.IO.Path.GetFileName(f); if (n.StartsWith("quick_menu_") || n.StartsWith("quick_actions_")) Del(f); }
            // old folders: only when the pack folder holds the new one with files in it
            foreach (var (oldName, newName) in new[] { ("timeline_fx", "Replay Editor Keyframes"), ("Ire", "Replay Editor Keyframes"), ("Overlay Files", "Overlay Files"), ("Fun Overlay", "Fun Overlay"), ("rick_backflip", "Overlay Files") })
            {
                var old = System.IO.Path.Combine(mods, oldName); var now = System.IO.Path.Combine(Dir, newName);
                if (Directory.Exists(old) && HasFiles(now)) Del(old, true);
            }
            if (Directory.Exists(Dir))
            {
                // temp and backup files, and the old root README.md (the READMEs are README.txt now)
                foreach (var f in Directory.EnumerateFiles(Dir, "*", SearchOption.AllDirectories).ToList())
                {
                    var ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                    if (ext is ".tmp" or ".bak" or ".old" or ".new" or ".part") Del(f);
                }
                var rd = System.IO.Path.Combine(Dir, "README.md"); if (File.Exists(rd)) Del(rd);
                // empty sub-folders (two levels or deeper), deepest first; the folders of the pack itself stay
                foreach (var d in Directory.EnumerateDirectories(Dir, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToList())
                {
                    var depth = d.Substring(Dir.Length).Split(System.IO.Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Length;
                    try { if (depth >= 2 && !Directory.EnumerateFileSystemEntries(d).Any()) { Directory.Delete(d); removed++; log("cleanup: removed empty folder " + d); } } catch { }
                }
            }
            MarkDone(marker);
            log($"cleanup: {removed} obsolete file(s) / folder(s) removed");
        }
        catch (Exception e) { try { log("cleanup: " + e.Message); } catch { } }
    }

    static string StateFile => System.IO.Path.Combine(Dir, "state.txt");

    static HashSet<string> Load()
    {
        if (done is not null) return done;
        done = new HashSet<string>();
        try { if (File.Exists(StateFile)) foreach (var l in File.ReadAllLines(StateFile)) if (l.Trim() is { Length: > 0 } t) done.Add(t); } catch { }
        return done;
    }

    static void Save()
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllLines(StateFile, done!.OrderBy(x => x)); } catch { }
    }

    /// <summary>Whether a one-time step (named like its old marker file, "quick_menu_layout7.done") has been done already.</summary>
    internal static bool Done(string marker)
    {
        lock (gate)
        {
            var set = Load();
            try
            {
                var legacy = System.IO.Path.Combine(Bootstrap.ModsDir, marker);
                if (File.Exists(legacy)) { set.Add(marker); File.Delete(legacy); Save(); }
            }
            catch { }
            return set.Contains(marker);
        }
    }

    internal static void MarkDone(string marker)
    {
        lock (gate) { if (Load().Add(marker)) Save(); }
    }
}

/// <summary>The files carried inside the DLL. The ones that shrink well (models, fonts, the importer page) are stored gzipped, see HankModPack.csproj; they are read here as if they were not.</summary>
internal static class Res
{
    static readonly System.Reflection.Assembly asm = typeof(Res).Assembly;
    /// <summary>The content of a file of the DLL, or null when there is none with this name.</summary>
    internal static MemoryStream? Open(string name)
    {
        using var gz = asm.GetManifestResourceStream(name + ".gz");
        using var raw = gz is null ? asm.GetManifestResourceStream(name) : null;
        if (gz is null && raw is null) return null;
        var ms = new MemoryStream();
        if (gz is null) raw!.CopyTo(ms);
        else using (var un = new System.IO.Compression.GZipStream(gz, System.IO.Compression.CompressionMode.Decompress)) un.CopyTo(ms);
        ms.Position = 0;
        return ms;
    }
    internal static byte[]? Bytes(string name) { using var ms = Open(name); return ms?.ToArray(); }
    /// <summary>The real size of a file of the DLL without reading it (-1: not there).</summary>
    internal static long Length(string name)
    {
        using (var gz = asm.GetManifestResourceStream(name + ".gz"))
            if (gz is not null) { gz.Position = gz.Length - 4; Span<byte> b = stackalloc byte[4]; gz.ReadExactly(b); return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b); }   // the last 4 bytes of a gzip file
        using var raw = asm.GetManifestResourceStream(name);
        return raw?.Length ?? -1;
    }
}

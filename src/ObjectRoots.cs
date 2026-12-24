using Jibbers.Sdk;

namespace HankModPack;

/// <summary>Keep cached IL2CPP handles alive until their scene or cache is released.</summary>
internal sealed class ObjectRoots : IDisposable
{
    readonly Dictionary<nint, GameRef> roots = new();
    public void Keep(nint pointer)
    {
        if (pointer != 0 && !roots.ContainsKey(pointer)) roots.Add(pointer, new GameRef(pointer));
    }
    public void Dispose()
    {
        foreach (var root in roots.Values) root.Dispose();
        roots.Clear();
    }
}

/// <summary>
/// Pointers to game objects kept between frames. The game's garbage collector frees the script-side object of a transform, light, mesh, material... that only
/// this mod points at: the pointer then leads to memory used by something else, and the next use can close the game without a word in the log. A pinned object stays valid
/// (once Unity destroys it, Unity.IsNull answers true, as it should). Main thread only.
/// </summary>
internal static class Pin
{
    sealed class Set
    {
        public readonly Dictionary<nint, GameRef> Map = new(); public int PruneAt = 512;
        public nint Hold(nint p)
        {
            if (p == 0 || Map.ContainsKey(p)) return p;
            try { Map.Add(p, new GameRef(p)); } catch { return p; }
            if (Map.Count < PruneAt) return p;
            foreach (var (k, g) in Map.ToList()) if (k != p && Unity.IsNull(g.Target)) { g.Dispose(); Map.Remove(k); }   // destroyed since: nothing to keep
            PruneAt = Math.Max(512, Map.Count * 2);
            return p;
        }
        public void Release() { foreach (var g in Map.Values) { try { g.Dispose(); } catch { } } Map.Clear(); PruneAt = 512; }
    }
    static readonly Set scene = new(), kept = new();
    /// <summary>Valid until the scene changes (the custom objects: everything is forgotten there, see CustomObjectsStore.DisposeAll).</summary>
    public static nint Scene(nint p) => scene.Hold(p);
    /// <summary>Valid until Unity destroys the object (caches that live across scenes).</summary>
    public static nint Keep(nint p) => kept.Hold(p);
    public static void ReleaseScene() => scene.Release();
}

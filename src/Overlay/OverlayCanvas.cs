using Jibbers.Sdk;

namespace RickBackflip;

/// <summary>Le Canvas Unity commun au GIF et à la vidéo : plein écran, au-dessus du jeu, avec une RawImage ancrée dans un coin.</summary>
internal static class OverlayCanvas
{
    // ---- F1 in the replay editor hides the game's overlay: the pack's own windows follow it (the messages stay)
    static readonly List<(nint Go, nint Canvas, string Name)> live = new();
    static bool hidden, f1Prev, applied; static int checkIn;
    /// <summary>True while the pack's overlays are hidden by F1 (replay editor only).</summary>
    public static bool Hidden => hidden;
    /// <summary>Every frame: F1 flips the hiding in the replay editor; it ends with the replay.</summary>
    public static unsafe void Tick()
    {
        try
        {
            var f1 = Input.IsDown(Key.F1); var edge = f1 && !f1Prev; f1Prev = f1;
            var inRep = global::TimelineFx.TimelineFxMod.InReplayNow;
            if (!inRep) hidden = false; else if (edge) hidden = !hidden;
            if (hidden == applied && checkIn-- > 0) return;   // nothing to change: a look at the list now and then, to forget the closed windows
            checkIn = 60; applied = hidden;
            for (var i = live.Count - 1; i >= 0; i--)
            {
                var (go, cv, name) = live[i];
                if (go == 0 || Unity.IsNull(go) || Unity.IsNull(cv)) { live.RemoveAt(i); continue; }
                var on = (byte)(hidden && !name.Contains("Toast") ? 0 : 1);
                Unity.Call(cv, "set_enabled", (nint)(&on));
            }
        }
        catch { }
    }

    /// <summary>Un Canvas plein écran au-dessus du jeu (ScreenSpaceOverlay, 1920x1080 de référence), sans contenu.</summary>
    /// <param name="worldCamera">when given, the canvas is drawn by that camera (ScreenSpaceCamera) instead of over the screen: it is then part of what that camera films (an exported video), and the game's own interface stays over it.</param>
    public static OwnedGameObject BuildRoot(string name, int sortingOrder = 930, nint worldCamera = 0)
    {
        var root = OwnedGameObject.Create(name);
        try
        {
            var canvas = root.AddComponent("UnityEngine.Canvas");
            live.Add((global::HankModPack.Pin.Keep(root.Target), global::HankModPack.Pin.Keep(canvas), name));
            if (hidden && !name.Contains("Toast")) { unsafe { var off = (byte)0; Unity.Call(canvas, "set_enabled", (nint)(&off)); } }
            UnityProperties.Set(canvas, "set_renderMode", 0); // ScreenSpaceOverlay
            if (worldCamera != 0 && !Unity.IsNull(worldCamera))
            {
                try
                {
                    var near = Jibbers.Sdk.Interop.Il2Cpp.Unbox<float>(Unity.Call(worldCamera, "get_nearClipPlane"));
                    UnityProperties.Set(canvas, "set_renderMode", 1); UnityProperties.Set(canvas, "set_worldCamera", worldCamera); UnityProperties.Set(canvas, "set_planeDistance", near + 0.05f);
                }
                catch { UnityProperties.Set(canvas, "set_renderMode", 0); }
            }
            UnityProperties.Set(canvas, "set_sortingOrder", sortingOrder); // au-dessus des overlays du SDK (920)
            var scaler = root.AddComponent("UnityEngine.UI.CanvasScaler");
            UnityProperties.Set(scaler, "set_uiScaleMode", 1); // ScaleWithScreenSize
            UnityProperties.Set(scaler, "set_referenceResolution", new Vector2(1920, 1080));
            UnityProperties.Set(scaler, "set_matchWidthOrHeight", 0.5f);
            try { Unity.Class("UnityEngine.Object").Method("DontDestroyOnLoad", 1).Invoke(0, root.Target); }
            catch { /* reste seulement pour cette map */ }
            return root;
        }
        catch
        {
            root.Dispose();
            throw;
        }
    }

    /// <summary>À appeler sur le thread principal. Renvoie le Canvas (à détruire) et la RawImage où poser la texture.</summary>
    public static (OwnedGameObject Root, GameRef Image) Build(string name, GifOverlay.Placement placement, float width, float height)
    {
        var root = BuildRoot(name);
        try
        {
            using var child = OwnedGameObject.Create("Media");
            var raw = child.AddComponent("UnityEngine.UI.RawImage");
            UnityProperties.Set(raw, "set_raycastTarget", false);
            var rect = Unity.Call(raw, "get_rectTransform");
            var anchor = new Vector2(placement.AnchorX, placement.AnchorY);
            UnityProperties.Set(rect, "set_anchorMin", anchor);
            UnityProperties.Set(rect, "set_anchorMax", anchor);
            UnityProperties.Set(rect, "set_pivot", placement.PivotX < 0 ? anchor : new Vector2(placement.PivotX, placement.PivotY));
            UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(placement.OffsetX, placement.OffsetY));
            UnityProperties.Set(rect, "set_sizeDelta", new Vector2(width, height));
            var image = new GameRef(raw);
            child.AttachTo(root.Transform);
            return (root, image);
        }
        catch
        {
            root.Dispose();
            throw;
        }
    }
}

using Jibbers.Sdk;
using Jibbers.Sdk.Game;
using EnvManager = Jibbers.Sdk.Game.Env.Manager;

namespace HankModPack;

/// <summary>
/// The mod has no step by step guide any more: only a small reminder at the bottom left while playing (D-pad down opens the quick menu).
/// In a replay the same kind of reminder for the effects timeline (L1 + R1) is shown at the bottom right by the replay editor.
/// </summary>
internal static class Guide
{
    static long lastFollow; static QuickMenuOverlay? hint; static bool hintOn;
    static string HiddenFile => System.IO.Path.Combine(PackFiles.Dir, "Settings", "quick_menu_button_hidden.txt");
    static bool? hidden;
    /// <summary>The "Quick menu" reminder button can be hidden with a key or button (Quick Actions); it stays hidden until it is switched back on.</summary>
    internal static bool Hidden { get { hidden ??= File.Exists(HiddenFile); return hidden.Value; } }
    internal static bool ToggleHidden()
    {
        var h = !Hidden; hidden = h;
        try { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(HiddenFile)!); if (h) File.WriteAllText(HiddenFile, "hidden"); else File.Delete(HiddenFile); } catch { }
        return h;
    }

    // The follow camera's update only runs while a rider is in a game: that is how "in a game" is known.
    static bool InGame() => !CameraOwnership.InReplay && lastFollow != 0 && Environment.TickCount64 - lastFollow < 700;

    static void Tick()
    {
        var pad = false;
        for (var slot = 0; slot < 4; slot++) if (Gamepad.Read(slot).Connected) { pad = true; break; }
        // shown while playing; hidden while the quick menu or its pages are open, or an object is in hand
        var show = pad && !Hidden && InGame() && LookAroundMod.GuideState().Length == 0 && !CustomObjectsStore.Active;
        if (!show) { if (hintOn) { try { hint?.Hide(); } catch { } hintOn = false; } return; }
        hint ??= new QuickMenuOverlay();
        hint.RightSide = false; hint.Compact = true;
        // right next to the HUD's spawnpoint window (16 px from the edge, 196 px wide at the HUD's scale), on the same bottom line
        var hk = (HankHudMod.Instance?.ScalePercent ?? 100f) / 100f;
        hint.CenterLeft = true; hint.CompactPos = new Vector2(16, 0);   // left edge of the screen, vertically centred (the HUD windows are at the bottom)
        var row = new QuickMenuOverlay.Row(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.DpadDown, "quick menu") });
        hint.Show("HANK MOD PACK", new List<QuickMenuOverlay.Row> { row }, LookAroundMod.GuideStyle(), 85, 100, HudThemes.WithWindow(HankHudMod.Instance?.CurrentLook), 250);
        hintOn = true;
    }

    internal static void Hook(object owner)
    {
        CameraCallbacks.Follow.Register(new(owner, () => true, _ => { if (!CameraOwnership.InReplay) { lastFollow = Environment.TickCount64; } }, null, LogOnce, 50));
        EnvManager.UpdateMethod.Before((_, _) => Run());
        Jibbers.Sdk.Game.Event.ChangeScene.Subscribe(_ => { lastFollow = 0; try { hint?.Hide(); } catch { } hintOn = false; });
    }
    static void Run() { try { Tick(); } catch (Exception e) { LogOnce(e); } try { Stats.Tick(InGame() && LookAroundMod.GuideState().Length == 0 && !CustomObjectsStore.Active); } catch (Exception e) { LogOnce(e); } }
    static bool logged;
    static void LogOnce(Exception e) { if (logged) return; logged = true; try { Console.WriteLine("guide: " + e); } catch { } }
}

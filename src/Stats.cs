using Jibbers.Sdk;

namespace HankModPack;

/// <summary>
/// Optional, asked once with a short message: counts roughly how many people use the pack.
/// Nothing is sent without R1 (accept); L1 refuses and the question is never asked again. Only anonymous counters are sent
/// (no name, no id, no file, no IP is kept): "users", "v&lt;version&gt;".
/// </summary>
internal static class Stats
{
    // Public counter service (GET only, no account). The totals are shown on the GitHub page through shields.io badges.
    internal const string Namespace = "hank-mod-pack";
    const string Base = "https://abacus.jasoncameron.dev";

    static string File => Path.Combine(PackFiles.Dir, "stats.txt");   // "consent=yes|no", "rated=yes"
    static bool loaded, consent, asked, rated, prompting;
        static bool sentUser;

    static void Load()
    {
        if (loaded) return; loaded = true;
        try
        {
            if (!System.IO.File.Exists(File)) return;
            var t = System.IO.File.ReadAllText(File);
            asked = t.Contains("consent=");
            consent = t.Contains("consent=yes"); rated = t.Contains("rated=yes"); sentUser = t.Contains("counted=" + ModUpdater.Version);
        }
        catch { }
    }

    static void Save()
    {
        try { Directory.CreateDirectory(PackFiles.Dir); System.IO.File.WriteAllText(File, $"consent={(consent ? "yes" : "no")}\nrated={(rated ? "yes" : "no")}\n" + (sentUser ? $"counted={ModUpdater.Version}\n" : "")); } catch { }
    }

    static void Hit(string key)
    {
        Task.Run(async () =>
        {
            try { using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) }; await http.GetAsync($"{Base}/hit/{Namespace}/{key}"); }
            catch { /* offline: nothing is lost, it is just not counted */ }
        });
    }


    /// <summary>At the launch of the game, in the menu: asks once (until answered) and waits for R1 / L1 on its own, without needing a map.</summary>
    internal static void Start()
    {
        Task.Run(async () =>
        {
            try
            {
                Load();
                if (asked) return;
                await Task.Delay(1500);   // together with the update message
                var end = Environment.TickCount64 + 600_000;
                while (!asked && Environment.TickCount64 < end)
                {
                    if (!Connected()) { await Task.Delay(2000); continue; }
                    if (!prompting)
                    {
                        prompting = true;
                        Toast.ConsentShow("Hank Mod Pack: can I count you?", "It only tells me, approximately, how many people use my pack (I get very few returns).\nNothing personal is sent, just +1 on a counter (the total is shown on the GitHub page).");
                        await Task.Delay(1000);
                    }
                    var edge = Buttons() & ~prevBtn; prevBtn = Buttons();
                    if ((edge & PadButton.RightShoulder) != 0) { consent = true; asked = true; prompting = false; Save(); Toast.ConsentNote("Thank you!"); }
                    else if ((edge & PadButton.LeftShoulder) != 0) { consent = false; asked = true; prompting = false; Save(); Toast.ConsentNote("Ok, nothing will be sent."); }
                    else if ((edge & PadButton.B) != 0) { prompting = false; Toast.ConsentHide(); Toast.Dismiss(); return; }   // Circle closes the question and the update message   // closed with Circle: asked again at the next launch
                    await Task.Delay(40);
                }
                prompting = false;
            }
            catch { prompting = false; }
        });
    }

    /// <summary>Called every frame: once accepted, the user count is sent (once per version).</summary>
    internal static void Tick(bool calm)
    {
        Load();
        if (consent && !sentUser) { sentUser = true; Save(); Hit("users"); Hit("v" + ModUpdater.Version.Replace('.', '_')); }
    }
    /// <summary>An update was installed from the game menu (from the update folder of the repository): +1 on "downloads", only if the user accepted counting.</summary>
    internal static void CountDownload() { Load(); if (consent) { Hit("downloads"); Hit("d" + ModUpdater.Version.Replace('.', '_')); } }
    static PadButton prevBtn;

    static bool Connected() { for (var s = 0; s < 4; s++) if (Gamepad.Read(s).Connected) return true; return false; }
    static PadButton Buttons() { for (var s = 0; s < 4; s++) { var p = Gamepad.Read(s); if (p.Connected) return p.Buttons; } return 0; }
    static float Trigger(bool right) { for (var s = 0; s < 4; s++) { var p = Gamepad.Read(s); if (p.Connected) return right ? p.RightTrigger : p.LeftTrigger; } return 0; }
}

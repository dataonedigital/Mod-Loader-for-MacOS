using MelvorModLoader.Profiles;
using static TestSupport;

// Seamless handover: the restart ticket carries the window, and settings default to the safe path.
static class HandoverTests
{
    public static void Run()
    {
        string temporary = Path.Combine(Path.GetTempPath(), "melvor-handover-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            var ticket = new RestartTicket
            {
                ProfileId = "dev", Context = new string('A', 64), Fingerprint = new string('B', 64), SaveId = Guid.NewGuid(),
                Handover = true, WindowX = 12, WindowY = 34, WindowWidth = 1280, WindowHeight = 720,
            };
            AtomicJson.Write(Path.Combine(temporary, "restart.json"), ticket);
            RestartTicket? read = RestartTicket.Consume(temporary, DateTimeOffset.UtcNow, out _);
            Check(read is { Handover: true, WindowX: 12, WindowY: 34, WindowWidth: 1280, WindowHeight: 720 },
                "Handover ticket keeps the window position and size");
            Check(read!.Nonce == ticket.Nonce, "Handover ticket keeps the nonce the old copy waits for");

            var classic = new RestartTicket { ProfileId = "dev", Context = new string('A', 64), Fingerprint = new string('B', 64) };
            AtomicJson.Write(Path.Combine(temporary, "restart.json"), classic);
            Check(RestartTicket.Consume(temporary, DateTimeOffset.UtcNow, out _) is { Handover: false, WindowWidth: null },
                "A classic restart ticket is not a handover");

            string settings = Path.Combine(temporary, "settings");
            Check(!LoaderSettings.Load(settings, out string? none).SeamlessSwitching && none == null,
                "Seamless switching is off by default");
            new LoaderSettings { SeamlessSwitching = true }.Save(settings);
            Check(LoaderSettings.Load(settings, out _).SeamlessSwitching, "Seamless switching setting persists");
            File.WriteAllText(Path.Combine(settings, "settings.json"), "not json");
            Check(!LoaderSettings.Load(settings, out string? problem).SeamlessSwitching && problem != null,
                "Broken settings fall back to the safe default and report why");
        }
        finally { Directory.Delete(temporary, true); }
    }
}

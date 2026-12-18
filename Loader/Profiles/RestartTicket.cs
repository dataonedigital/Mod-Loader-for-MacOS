using System;
using System.IO;

namespace MelvorModLoader.Profiles;

internal sealed class RestartTicket
{
    public int SchemaVersion { get; set; } = 1;
    public string Nonce { get; set; } = Guid.NewGuid().ToString("N");
    public string ProfileId { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string Context { get; set; } = "";
    public Guid? SaveId { get; set; }
    // Seamless handover: the old copy stays open until this ticket's copy reports ready.
    public bool Handover { get; set; }
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public int? WindowWidth { get; set; }
    public int? WindowHeight { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public static RestartTicket? Consume(string directory, DateTimeOffset now, out string? notice)
    {
        notice = null;
        string path = Path.Combine(directory, "restart.json");
        if (!File.Exists(path)) return null;
        try
        {
            RestartTicket ticket = AtomicJson.Read<RestartTicket>(path);
            // Consume before any initialization can fail: another startup never retries it.
            File.Move(path, Path.Combine(directory, "restart.last.json"), overwrite: true);
            if (ticket.SchemaVersion != 1 || string.IsNullOrWhiteSpace(ticket.ProfileId) ||
                ticket.Fingerprint.Length != 64 || ticket.Context.Length != 64 ||
                !Guid.TryParseExact(ticket.Nonce, "N", out _) ||
                now - ticket.CreatedUtc > TimeSpan.FromMinutes(10) || ticket.CreatedUtc > now.AddMinutes(1))
                throw new InvalidDataException("The restart request expired or is invalid.");
            return ticket;
        }
        catch (Exception ex)
        {
            // If reading failed, quarantine the request too. Do not loop on malformed JSON.
            try
            {
                if (File.Exists(path)) File.Move(path, Path.Combine(directory, "restart.rejected.json"), overwrite: true);
            }
            catch (IOException) { /* Start without mods even if quarantine cannot be written. */ }
            catch (UnauthorizedAccessException) { /* The UI must still start and guard saves. */ }
            notice = ex.Message + " Started with No Mods; choose a profile explicitly.";
            return null;
        }
    }
}

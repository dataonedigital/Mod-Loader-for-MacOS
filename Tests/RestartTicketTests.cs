using MelvorModLoader.Profiles;

public class RestartTicketTests
{
    static RestartTicket Ticket() => new()
    {
        ProfileId = "dev", Context = new string('A', 64), Fingerprint = new string('B', 64), SaveId = Guid.NewGuid(),
    };
    static void Write(TempDirectory dir, RestartTicket ticket) => AtomicJson.Write(Path.Combine(dir.Path, "restart.json"), ticket);

    [Fact]
    public void The_exact_requested_save_is_kept()
    {
        using var dir = new TempDirectory();
        RestartTicket ticket = Ticket();
        Write(dir, ticket);
        Assert.Equal(ticket.SaveId, RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out _)?.SaveId);
    }

    [Fact]
    public void A_ticket_is_consumed_once_so_a_crash_cannot_loop()
    {
        using var dir = new TempDirectory();
        Write(dir, Ticket());
        Assert.NotNull(RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out _));
        Assert.Null(RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out _));
    }

    [Fact]
    public void An_expired_ticket_is_rejected_with_a_notice()
    {
        using var dir = new TempDirectory();
        RestartTicket ticket = Ticket();
        ticket.CreatedUtc = DateTimeOffset.UtcNow.AddHours(-1);
        Write(dir, ticket);
        Assert.Null(RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out string? notice));
        Assert.NotNull(notice);
    }

    [Fact]
    public void A_broken_ticket_is_quarantined_once()
    {
        using var dir = new TempDirectory();
        string path = Path.Combine(dir.Path, "restart.json");
        File.WriteAllText(path, "broken");
        Assert.Null(RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out string? notice));
        Assert.NotNull(notice);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_handover_ticket_keeps_the_window_and_the_nonce()
    {
        using var dir = new TempDirectory();
        RestartTicket ticket = Ticket();
        ticket.Handover = true; ticket.WindowX = 12; ticket.WindowY = 34; ticket.WindowWidth = 1280; ticket.WindowHeight = 720;
        Write(dir, ticket);
        RestartTicket? read = RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out _);
        Assert.NotNull(read);
        Assert.True(read!.Handover);
        Assert.Equal((12, 34, 1280, 720), (read.WindowX, read.WindowY, read.WindowWidth, read.WindowHeight));
        Assert.Equal(ticket.Nonce, read.Nonce);
    }

    [Fact]
    public void A_classic_ticket_is_not_a_handover()
    {
        using var dir = new TempDirectory();
        Write(dir, Ticket());
        RestartTicket? read = RestartTicket.Consume(dir.Path, DateTimeOffset.UtcNow, out _);
        Assert.False(read!.Handover);
        Assert.Null(read.WindowWidth);
    }
}

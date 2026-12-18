using MelvorModLoader.Profiles;

public class EventGateTests
{
    sealed class Selection
    {
        public event EventHandler<EventArgs>? Selected;
        public void Select() => Selected?.Invoke(this, EventArgs.Empty);
    }
    sealed class GameTarget
    {
        public int Loads;
        public void Load(object? sender, EventArgs args) => Loads++;
    }

    [Fact]
    public void Denied_selection_never_reaches_the_game_handler()
    {
        var source = new Selection();
        var target = new GameTarget();
        source.Selected += target.Load;
        _ = new EventGate<EventArgs>(source, "Selected", target, nameof(GameTarget.Load), _ => false);
        source.Select();
        Assert.Equal(0, target.Loads);
    }

    [Fact]
    public void Allowed_selection_reaches_the_game_handler_exactly_once()
    {
        var source = new Selection();
        var target = new GameTarget();
        source.Selected += target.Load;
        _ = new EventGate<EventArgs>(source, "Selected", target, nameof(GameTarget.Load), _ => true);
        source.Select();
        Assert.Equal(1, target.Loads);
    }

    [Fact]
    public void An_unexpected_subscription_is_detected()
    {
        var source = new Selection();
        var target = new GameTarget();
        source.Selected += target.Load;
        var gate = new EventGate<EventArgs>(source, "Selected", target, nameof(GameTarget.Load), _ => true);
        Assert.True(gate.IsIntact);
        source.Selected += target.Load;
        Assert.False(gate.IsIntact);
    }

    [Fact]
    public void A_changed_game_binding_is_rejected()
    {
        Assert.Throws<NotSupportedException>(() =>
            new EventGate<EventArgs>(new Selection(), "Selected", new GameTarget(), "Load", _ => true));
    }
}

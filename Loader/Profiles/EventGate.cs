using System;
using System.Linq;
using System.Reflection;

namespace MelvorModLoader.Profiles;

// Wrap the whole event, not an additional listener: a denied selection must never
// reach the game's original handler. Kept independent of Godot for regression tests.
internal sealed class EventGate<T> where T : EventArgs
{
    readonly object _owner;
    readonly FieldInfo _field;
    readonly EventHandler<T> _original;
    readonly EventHandler<T> _wrapper;

    public EventGate(object owner, string eventName, object expectedTarget, string expectedMethod,
        Func<T, bool> allow)
    {
        _owner = owner;
        _field = owner.GetType().GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new NotSupportedException($"Missing selection event field: {eventName}");
        _original = _field.GetValue(owner) as EventHandler<T>
            ?? throw new NotSupportedException($"Unbound selection event: {eventName}");
        Delegate[] handlers = _original.GetInvocationList();
        if (handlers.Length != 1 || handlers[0].Target != expectedTarget || handlers[0].Method.Name != expectedMethod)
            throw new NotSupportedException($"Unexpected selection handler for {eventName}; refusing to bypass it.");
        _wrapper = (sender, args) =>
        {
            if (IsIntact && allow(args)) _original(sender, args);
        };
        _field.SetValue(owner, _wrapper);
    }

    public bool IsIntact => Equals(_field.GetValue(_owner), _wrapper);
}

using System.ComponentModel;
using Tralys.Ui.Mvvm;

namespace Tralys.Ui.Docking;

/// <summary>Raises a dock event through the user-code seam, so a handler that throws reaches <c>OnFault</c>.</summary>
internal static class Events
{
    public static void Raise(EventHandler? handler, object sender)
    {
        if (handler is { } h)
            UserCode.Run((h, sender), static e => e.h(e.sender, EventArgs.Empty));
    }

    public static void Raise<TArgs>(EventHandler<TArgs>? handler, object sender, TArgs args)
    {
        if (handler is { } h)
            UserCode.Run((h, sender, args), static e => e.h(e.sender, e.args));
    }

    public static void Raise(
        PropertyChangedEventHandler? handler,
        object sender,
        PropertyChangedEventArgs args
    )
    {
        if (handler is { } h)
            UserCode.Run((h, sender, args), static e => e.h(e.sender, e.args));
    }
}

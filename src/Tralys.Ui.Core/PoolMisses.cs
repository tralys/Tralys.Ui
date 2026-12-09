using System.Diagnostics;

namespace Tralys.Ui;

// A rent a shared pool had to allocate for; a second walk of the same screens takes all it needs back.
internal static class PoolMisses
{
    [ThreadStatic]
    static List<PoolMiss>? t_trace;

    public static Tracing Trace(List<PoolMiss> misses)
    {
        var outer = t_trace;
        t_trace = misses;
        return new Tracing(outer);
    }

    public static void Add(Type type, int arrayLength = 0)
    {
        if (t_trace is { } trace)
            trace.Add(new PoolMiss(type, arrayLength, new StackTrace(1, true)));
    }

    public readonly struct Tracing(List<PoolMiss>? outer) : IDisposable
    {
        public void Dispose() => t_trace = outer;
    }
}

internal readonly record struct PoolMiss(Type Type, int ArrayLength, StackTrace Stack)
{
    public override string ToString() =>
        ArrayLength == 0
            ? $"{Type} missed at\n{Stack}"
            : $"{Type}[{ArrayLength}] missed at\n{Stack}";
}

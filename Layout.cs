namespace QMonitor;
internal readonly record struct SpanX(int Left, int Right);
internal static partial class Layout
{
    // Inputs and outputs in physical screen pixels; [Left, Right) intervals.
    internal static partial SpanX? Place(SpanX bar, IReadOnlyList<SpanX> occupied, double dpiScale);
}

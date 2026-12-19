namespace QMonitor;
internal static partial class Layout
{
    internal static partial SpanX? Place(SpanX bar, IReadOnlyList<SpanX> occupied, double dpiScale) =>
        Place(bar,occupied,dpiScale,276);

    internal static SpanX? Place(SpanX bar, IReadOnlyList<SpanX> occupied, double dpiScale, double preferredWidth, double minimumWidth = 204)
    {
        var blocks = occupied.Where(b => b.Right > bar.Left && b.Left < bar.Right && b.Right > b.Left)
                             .OrderBy(b => b.Left).ToArray();
        if (blocks.Length == 0) return null;
        int gap = (int)Math.Ceiling(6 * dpiScale), full = (int)Math.Round(preferredWidth * dpiScale);
        int bestWidth = (int)Math.Ceiling(minimumWidth * dpiScale) - 1, left = bar.Left + gap;
        SpanX? best = null;
        foreach (var block in blocks.Append(new SpanX(bar.Right, bar.Right)))
        {
            int width = block.Left - gap - left;
            if (width >= full) return new(left, left + full);
            if (width > bestWidth)
            {
                bestWidth = width;
                best = new(left, left + width);
            }
            left = Math.Max(left, block.Right + gap);
        }
        return best;
    }
}

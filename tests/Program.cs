using QMonitor;

static void Check(string behavior, SpanX? expected, SpanX? actual)
{
    if (actual != expected)
        throw new InvalidOperationException($"{behavior}: expected {expected?.ToString() ?? "null"}, got {actual?.ToString() ?? "null"}");
    Console.WriteLine($"PASS {behavior}");
}

Check("Prefer the first full-width slot with scaled clearance",
    new SpanX(358, 703),
    Layout.Place(new(0, 1400), [new(750, 810), new(310, 350), new(300, 330)], 1.25));

Check("Shrink into the leftmost widest slot at the minimum width",
    new SpanX(279, 585),
    Layout.Place(new(0, 964), [new(240, 270), new(594, 640)], 1.5));

Check("Decline placement when no slot meets the minimum width",
    null,
    Layout.Place(new(0, 500), [new(215, 300)], 1));

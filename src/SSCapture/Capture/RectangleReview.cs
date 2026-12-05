namespace SSCapture.Capture;

internal sealed class RectangleReview(Rectangle bounds, Point pointer)
{
    private const int HandleRadius = 5;
    private Rectangle start;
    private Point origin;
    private int horizontal, vertical;

    internal Rectangle Bounds { get; private set; } = bounds;
    internal Point Pointer { get; private set; } = pointer;
    internal bool Editing { get; private set; }

    internal bool Begin(Point point)
    {
        var hit = Bounds;
        hit.Inflate(HandleRadius, HandleRadius);
        if (!hit.Contains(point)) return false;
        horizontal = Edge(point.X, Bounds.Left, Bounds.Right);
        vertical = Edge(point.Y, Bounds.Top, Bounds.Bottom);
        start = Bounds;
        origin = point;
        Editing = true;
        return true;
    }

    internal void Move(Point point, Rectangle limit)
    {
        Pointer = point;
        if (!Editing) return;
        var offset = new Size(point.X - origin.X, point.Y - origin.Y);
        Bounds = horizontal == 0 && vertical == 0 ? Translate(start, offset, limit) : Resize(start, offset, limit);
    }

    internal void End() => Editing = false;

    internal void Nudge(Size offset, Rectangle limit) => Bounds = Translate(Bounds, offset, limit);

    private static int Edge(int point, int low, int high)
    {
        int left = Math.Abs(point - low), right = Math.Abs(point - high);
        return Math.Min(left, right) > HandleRadius ? 0 : left < right ? -1 : 1;
    }

    private static Rectangle Translate(Rectangle basis, Size offset, Rectangle limit) =>
        new(Math.Clamp(basis.X + offset.Width, limit.Left, limit.Right - basis.Width),
            Math.Clamp(basis.Y + offset.Height, limit.Top, limit.Bottom - basis.Height), basis.Width, basis.Height);

    private Rectangle Resize(Rectangle basis, Size offset, Rectangle limit)
    {
        const int minimum = CaptureGeometry.MinimumSize;
        return Rectangle.FromLTRB(
            horizontal < 0 ? Math.Clamp(basis.Left + offset.Width, limit.Left, basis.Right - minimum) : basis.Left,
            vertical < 0 ? Math.Clamp(basis.Top + offset.Height, limit.Top, basis.Bottom - minimum) : basis.Top,
            horizontal > 0 ? Math.Clamp(basis.Right + offset.Width, basis.Left + minimum, limit.Right) : basis.Right,
            vertical > 0 ? Math.Clamp(basis.Bottom + offset.Height, basis.Top + minimum, limit.Bottom) : basis.Bottom);
    }
}

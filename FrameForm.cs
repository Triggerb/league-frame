using System.Drawing.Drawing2D;

namespace LeagueFrame;

internal sealed class FrameForm : Form
{
    internal Effect Effect;
    internal float Level;
    internal float Health = 1;
    internal int Brightness = 35;
    private Rectangle hole;
    private Bitmap? effectBuffer;
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    internal FrameForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; }
    }
    internal void Place(Rectangle screen, Rectangle game)
    {
        var nextHole = new Rectangle(game.X - screen.X, game.Y - screen.Y, game.Width, game.Height);
        if (Bounds == screen && hole == nextHole) return;
        Bounds = screen;
        hole = nextHole;
        using var region = new Region(new Rectangle(Point.Empty, screen.Size));
        region.Exclude(hole);
        var old = Region;
        Region = region.Clone();
        old?.Dispose();
    }
    internal void Reveal()
    {
        if (!Visible) Show();
        Native.SetWindowPos(Handle, Native.Topmost, 0, 0, 0, 0, Native.NoActivate | 0x0001 | 0x0002);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = 3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Black);
        if (Effect == Effect.Black) return;
        // Gradients are soft by design. Render them at a small fixed resolution rather
        // than rasterizing six large radial gradients over a 4K desktop every frame.
        int canvasWidth = 480;
        int canvasHeight = Math.Max(1, (int)(480f * Height / Math.Max(1, Width)));
        if (effectBuffer == null || effectBuffer.Height != canvasHeight)
        {
            effectBuffer?.Dispose();
            effectBuffer = new Bitmap(canvasWidth, canvasHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        }
        using (var graphics = Graphics.FromImage(effectBuffer))
        {
        graphics.Clear(Color.Black);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float time = (float)clock.Elapsed.TotalSeconds;
        float pulse = Effect == Effect.Audio ? 0.2f + Level * 0.8f : 0.55f;
        Color first = Effect == Effect.Health ? (Health < 0.3f ? Color.Crimson : Color.Teal) : Color.FromArgb(45, 85, 235);
        Color second = Effect == Effect.Health ? (Health < 0.3f ? Color.DarkRed : Color.SeaGreen) : Color.FromArgb(155, 45, 210);
        int alpha = (int)(200 * Brightness / 100f * pulse);
        for (int i = 0; i < 6; i++)
        {
            float radius = Math.Max(canvasWidth, canvasHeight) * 0.28f;
            float x = canvasWidth * (0.5f + 0.5f * MathF.Sin(time * 0.09f + i * 1.7f));
            float y = canvasHeight * (0.5f + 0.5f * MathF.Cos(time * 0.12f + i * 2.1f));
            using var path = new GraphicsPath();
            path.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
            using var brush = new PathGradientBrush(path) { CenterColor = Color.FromArgb(alpha, i % 2 == 0 ? first : second), SurroundColors = [Color.Transparent] };
            graphics.FillPath(brush, path);
        }
        }
        // GDI's opaque stretch avoids GDI+ per-pixel interpolation across eight
        // million pixels. The soft low-resolution gradients remain smooth in motion.
        var pixels = effectBuffer.LockBits(new Rectangle(0, 0, canvasWidth, canvasHeight), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            var info = new Native.BitmapInfo { Size = 40, Width = canvasWidth, Height = -canvasHeight, Planes = 1, BitCount = 32 };
            nint dc = e.Graphics.GetHdc();
            try { Native.StretchDIBits(dc, 0, 0, Width, Height, 0, 0, canvasWidth, canvasHeight, pixels.Scan0, ref info, 0, 0x00CC0020); }
            finally { e.Graphics.ReleaseHdc(dc); }
        }
        finally { effectBuffer.UnlockBits(pixels); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) effectBuffer?.Dispose();
        base.Dispose(disposing);
    }
}

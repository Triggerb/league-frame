namespace LeagueFrame;

internal sealed class SetupForm : Form
{
    private readonly Settings settings;
    private readonly Func<bool> matchActive;
    private readonly Action<Screen, Point> save;
    private readonly ComboBox monitors = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly NumericUpDown horizontal = new() { Width = 110, Increment = 10 };
    private readonly NumericUpDown vertical = new() { Width = 110, Increment = 10 };
    private readonly Label summary = new() { AutoSize = true, Margin = new Padding(0, 12, 0, 12) };
    private readonly Label state = new() { AutoSize = true, MaximumSize = new Size(760, 0) };
    private readonly Button apply = new() { Text = "Save position", AutoSize = true };
    private readonly Button center = new() { Text = "Center", AutoSize = true };
    internal readonly PlacementCanvas Canvas = new() { Dock = DockStyle.Fill, MinimumSize = new Size(500, 260) };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 300 };
    private Screen[] screens = [];
    private bool syncing;
    private string topology = "";
    internal Point Offset => new((int)horizontal.Value, (int)vertical.Value);
    internal bool EditingEnabled => apply.Enabled;
    private Screen SelectedScreen => screens[Math.Max(0, monitors.SelectedIndex)];

    internal SetupForm(Settings settings, Func<bool> matchActive, Action<Screen, Point> save)
    {
        this.settings = settings;
        this.matchActive = matchActive;
        this.save = save;
        Text = "League Frame — position setup";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 640);
        ClientSize = new Size(860, 730);
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(23, 27, 35);
        ForeColor = Color.Gainsboro;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 7 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 3; i < 7; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Place your game", AutoSize = true, Font = new Font("Segoe UI", 20, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8) });
        layout.Controls.Add(new Label { Text = "Drag the blue game area inside the monitor. The surrounding area will be your frame.", AutoSize = true, MaximumSize = new Size(760, 0), Margin = new Padding(0, 0, 0, 12) });
        layout.Controls.Add(Canvas);
        layout.Controls.Add(summary);
        var monitorRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
        monitorRow.Controls.Add(new Label { Text = "Monitor", AutoSize = true, Padding = new Padding(0, 6, 12, 0) });
        monitorRow.Controls.Add(monitors);
        layout.Controls.Add(monitorRow);
        var coordinates = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
        coordinates.Controls.Add(new Label { Text = "From left (px)", AutoSize = true, Padding = new Padding(0, 6, 4, 0) });
        coordinates.Controls.Add(horizontal);
        coordinates.Controls.Add(new Label { Text = "From top (px)", AutoSize = true, Padding = new Padding(14, 6, 4, 0) });
        coordinates.Controls.Add(vertical);
        coordinates.Controls.Add(center);
        layout.Controls.Add(coordinates);
        var footer = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown };
        footer.Controls.Add(state);
        footer.Controls.Add(apply);
        layout.Controls.Add(footer);
        Controls.Add(layout);
        monitors.SelectedIndexChanged += (_, _) => SelectMonitor();
        horizontal.ValueChanged += (_, _) => UpdatePosition();
        vertical.ValueChanged += (_, _) => UpdatePosition();
        Canvas.PositionChanged += point => SetOffset(point);
        center.Click += (_, _) => SetOffset(new Point(((int)horizontal.Maximum) / 2, ((int)vertical.Maximum) / 2));
        apply.Click += (_, _) =>
        {
            if (matchActive()) { RefreshLock(); return; }
            try { save(SelectedScreen, Offset); Close(); }
            catch (Exception ex) { MessageBox.Show(this, "Could not save your position.\n" + ex.Message, "League Frame", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        RefreshMonitors();
        timer.Tick += (_, _) => { RefreshMonitors(); RefreshLock(); };
        timer.Start();
        RefreshLock();
    }

    private void RefreshMonitors()
    {
        var current = Screen.AllScreens;
        string signature = string.Join(";", current.Select(s => $"{s.DeviceName}:{s.Bounds}"));
        if (signature == topology) return;
        topology = signature;
        screens = current;
        monitors.Items.Clear();
        for (int i = 0; i < screens.Length; i++) monitors.Items.Add($"Monitor {i + 1} · {screens[i].Bounds.Width} × {screens[i].Bounds.Height}{(screens[i].Primary ? " · primary" : "")}");
        int selected = Array.FindIndex(screens, screen => screen.DeviceName == settings.MonitorDevice);
        monitors.SelectedIndex = selected >= 0 ? selected : Array.FindIndex(screens, screen => screen.Primary);
        if (monitors.SelectedIndex < 0) monitors.SelectedIndex = 0;
    }
    private void SelectMonitor()
    {
        if (monitors.SelectedIndex < 0) return;
        var screen = SelectedScreen.Bounds;
        syncing = true;
        horizontal.Maximum = Math.Max(0, screen.Width - settings.Width);
        vertical.Maximum = Math.Max(0, screen.Height - settings.Height);
        Canvas.MonitorSize = screen.Size;
        Canvas.GameSize = new Size(Math.Min(screen.Width, settings.Width), Math.Min(screen.Height, settings.Height));
        syncing = false;
        SetOffset(settings.MonitorDevice == SelectedScreen.DeviceName ? new Point(settings.OffsetX, settings.OffsetY) : new Point((int)horizontal.Maximum / 2, (int)vertical.Maximum / 2));
    }
    private void SetOffset(Point point)
    {
        syncing = true;
        horizontal.Value = Math.Clamp(point.X, 0, (int)horizontal.Maximum);
        vertical.Value = Math.Clamp(point.Y, 0, (int)vertical.Maximum);
        syncing = false;
        UpdatePosition();
    }
    private void UpdatePosition()
    {
        if (syncing) return;
        Canvas.Position = Offset;
        Canvas.Invalidate();
        summary.Text = $"Game: {Canvas.GameSize.Width} × {Canvas.GameSize.Height} px     Position: {Offset.X} px from left, {Offset.Y} px from top";
    }
    private void RefreshLock()
    {
        bool locked = matchActive();
        Canvas.Enabled = monitors.Enabled = horizontal.Enabled = vertical.Enabled = center.Enabled = apply.Enabled = !locked;
        state.Text = locked ? "A game is running. Position is locked until it closes." : "Your saved position applies to the next game and stays locked throughout the match.";
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class PlacementCanvas : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Size MonitorSize { get; set; } = new(3840, 2160);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Size GameSize { get; set; } = new(1920, 1080);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Point Position { get; set; }
    internal event Action<Point>? PositionChanged;
    private Point? anchor;
    private RectangleF MonitorRectangle
    {
        get
        {
            float scale = Math.Min(Math.Max(1, Width - 24) / (float)MonitorSize.Width, Math.Max(1, Height - 24) / (float)MonitorSize.Height);
            var size = new SizeF(MonitorSize.Width * scale, MonitorSize.Height * scale);
            return new RectangleF((Width - size.Width) / 2, (Height - size.Height) / 2, size.Width, size.Height);
        }
    }
    internal RectangleF GameRectangle
    {
        get { var monitor = MonitorRectangle; float scale = monitor.Width / MonitorSize.Width; return new RectangleF(monitor.X + Position.X * scale, monitor.Y + Position.Y * scale, GameSize.Width * scale, GameSize.Height * scale); }
    }
    internal PlacementCanvas() { DoubleBuffered = true; Cursor = Cursors.SizeAll; AccessibleName = "Drag to position your game"; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var monitor = MonitorRectangle;
        var game = GameRectangle;
        e.Graphics.FillRectangle(Brushes.Black, monitor);
        using var pen = new Pen(Color.FromArgb(80, 91, 110), 2);
        e.Graphics.DrawRectangle(pen, monitor.X, monitor.Y, monitor.Width, monitor.Height);
        using var fill = new SolidBrush(Enabled ? Color.FromArgb(29, 66, 101) : Color.FromArgb(48, 52, 58));
        e.Graphics.FillRectangle(fill, game);
        using var outline = new Pen(Color.FromArgb(85, 181, 232), 2);
        e.Graphics.DrawRectangle(outline, game.X, game.Y, game.Width, game.Height);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        e.Graphics.DrawString($"LEAGUE\n{GameSize.Width} × {GameSize.Height}\n\n{(Enabled ? "Drag to position" : "Locked during game")}", Font, Brushes.White, game, format);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !GameRectangle.Contains(e.Location)) return;
        float scale = MonitorRectangle.Width / MonitorSize.Width;
        anchor = new Point((int)((e.X - GameRectangle.X) / scale), (int)((e.Y - GameRectangle.Y) / scale));
        Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!anchor.HasValue) return;
        var monitor = MonitorRectangle;
        float scale = monitor.Width / MonitorSize.Width;
        PositionChanged?.Invoke(new Point((int)Math.Round((e.X - monitor.X) / scale) - anchor.Value.X, (int)Math.Round((e.Y - monitor.Y) / scale) - anchor.Value.Y));
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); anchor = null; Capture = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) anchor = null; }
}

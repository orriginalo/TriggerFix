namespace TriggerFix;

internal sealed class TriggerPanel : GroupBox
{
    private readonly LevelBar input = new("Вход");
    private readonly LevelBar output = new("Выход");
    private readonly NumericUpDown min = new() { Maximum = 99, Width = 60 };
    private readonly NumericUpDown max = new() { Minimum = 1, Maximum = 100, Value = 100, Width = 60 };
    private bool updating;

    public Button Calibrate { get; } = new() { Text = "Калибровать", AutoSize = true };
    public Button Reset { get; } = new() { Text = "Сбросить", AutoSize = true };
    public Label Prompt { get; } = new() { AutoSize = true, Margin = new(3, 5, 0, 0) };
    public TriggerRange Range => new((int)min.Value, (int)max.Value);
    public event EventHandler? RangeChanged;

    public TriggerPanel(string heading)
    {
        Text = heading;
        Dock = DockStyle.Fill;
        Padding = new(12);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(input, 0, 0);
        layout.Controls.Add(output, 0, 1);
        layout.Controls.Add(Row(Inline("Начало (%)"), min, Inline("Упор (%)"), max), 0, 2);
        layout.Controls.Add(Row(Calibrate, Reset), 0, 3);
        layout.Controls.Add(Prompt, 0, 4);
        Controls.Add(layout);

        min.ValueChanged += (_, _) => UpdateLimits();
        max.ValueChanged += (_, _) => UpdateLimits();
        Reset.Click += (_, _) =>
        {
            SetRange(new());
            RangeChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public void SetRange(TriggerRange range)
    {
        updating = true;
        min.Maximum = 99;
        max.Minimum = 1;
        min.Value = range.Min;
        max.Value = range.Max;
        SyncLimits();
        updating = false;
    }

    public void ShowValues(byte raw)
    {
        input.SetValue(raw);
        output.SetValue(Range.Apply(raw));
    }

    public void SetRangeEnabled(bool enabled)
    {
        min.Enabled = enabled;
        max.Enabled = enabled;
        Reset.Enabled = enabled;
    }

    private void UpdateLimits()
    {
        if (updating)
            return;
        SyncLimits();
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SyncLimits()
    {
        min.Maximum = max.Value - 1;
        max.Minimum = min.Value + 1;
    }

    public static Label Inline(string text) => new() { Text = text, AutoSize = true, Margin = new(3, 8, 3, 0) };

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private sealed class LevelBar : Control
    {
        private readonly string caption;
        private byte value;

        public LevelBar(string caption)
        {
            this.caption = caption;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            AccessibleName = caption;
            AccessibleRole = AccessibleRole.ProgressBar;
        }

        public void SetValue(byte next)
        {
            if (value == next)
                return;
            value = next;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int labelWidth = TextRenderer.MeasureText("Выход", Font).Width + 6;
            int numberWidth = TextRenderer.MeasureText("100%", Font).Width + 8;
            var track = new Rectangle(labelWidth, Height / 2 - 4, Math.Max(0, Width - labelWidth - numberWidth), 8);
            e.Graphics.FillRectangle(SystemBrushes.ControlDark, track);
            e.Graphics.FillRectangle(SystemBrushes.Highlight, track.X, track.Y, track.Width * value / 255, track.Height);
            TextRenderer.DrawText(e.Graphics, caption, Font, new Rectangle(0, 0, labelWidth, Height),
                ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, $"{value * 100.0 / 255:0}%", Font,
                new Rectangle(Width - numberWidth, 0, numberWidth, Height), ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
    }
}

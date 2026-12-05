namespace Ya360TotalKiller;

internal static class AppVersion
{
    public const string Name = "0.6 visual-patch";
    public const string WindowTitle = "ya360total-killer 0.6 visual-patch";
}

internal static class Theme
{
    public static readonly Color Canvas = Color.FromArgb(236, 242, 240);
    public static readonly Color Card = Color.White;
    public static readonly Color Ink = Color.FromArgb(22, 36, 34);
    public static readonly Color Muted = Color.FromArgb(90, 112, 106);
    public static readonly Color Line = Color.FromArgb(214, 226, 222);
    public static readonly Color Accent = Color.FromArgb(15, 111, 92);
    public static readonly Color Soft = Color.FromArgb(226, 242, 236);
    public static readonly Color LogBack = Color.FromArgb(22, 32, 31);
    public static readonly Color LogFore = Color.FromArgb(214, 232, 224);

    public static readonly Font Ui = new("Segoe UI", 10f);
    public static readonly Font Title = new("Segoe UI Semibold", 18f, FontStyle.Bold);
    public static readonly Font Section = new("Segoe UI Semibold", 11f, FontStyle.Bold);
    public static readonly Font BadgeFont = new("Segoe UI Semibold", 9f, FontStyle.Bold);

    public static void StylePrimary(Button button) => StyleButton(button, filled: true);

    public static void StyleSecondary(Button button) => StyleButton(button, filled: false);

    public static Panel MakeCard(Control body, Label title)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Card,
            Padding = new Padding(14, 8, 14, 14),
        };
        title.Dock = DockStyle.Top;
        title.Height = 32;
        title.TextAlign = ContentAlignment.MiddleLeft;
        title.Font = Section;
        title.ForeColor = Ink;
        title.BackColor = Card;
        body.Dock = DockStyle.Fill;
        card.Controls.Add(body);
        card.Controls.Add(title);
        card.Paint += (_, e) =>
        {
            var rect = new Rectangle(0, 0, card.Width - 1, card.Height - 1);
            using var pen = new Pen(Line);
            e.Graphics.DrawRectangle(pen, rect);
        };
        return card;
    }

    public static Panel Pad(Control child, Padding padding)
    {
        var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Canvas, Padding = padding };
        child.Dock = DockStyle.Fill;
        wrap.Controls.Add(child);
        return wrap;
    }

    private static void StyleButton(Button button, bool filled)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = filled ? 0 : 1;
        button.FlatAppearance.BorderColor = Line;
        button.FlatAppearance.MouseOverBackColor = filled ? Color.FromArgb(12, 92, 76) : Soft;
        button.FlatAppearance.MouseDownBackColor = filled ? Color.FromArgb(9, 74, 62) : Color.FromArgb(210, 230, 222);
        button.BackColor = filled ? Accent : Card;
        button.ForeColor = filled ? Color.White : Ink;
        button.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
        button.AutoSize = true;
        button.Height = 36;
        button.Padding = new Padding(16, 6, 16, 6);
        button.Margin = new Padding(0, 0, 10, 0);
        button.Cursor = Cursors.Hand;
        button.UseVisualStyleBackColor = false;
    }
}

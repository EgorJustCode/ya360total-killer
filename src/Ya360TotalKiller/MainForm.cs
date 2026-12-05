using System.Security.Principal;
using System.Text;

namespace Ya360TotalKiller;

internal sealed class MainForm : Form
{
    private readonly Label _hint = new();
    private readonly Label _foundTitle = new();
    private readonly Label _startupTitle = new();
    private readonly Label _installTitle = new();
    private readonly Label _logTitle = new();
    private readonly CheckedListBox _found = new() { CheckOnClick = true, Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None };
    private readonly CheckedListBox _startup = new() { CheckOnClick = true, Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None };
    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = new Font("Cascadia Mono", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
        BackColor = Theme.LogBack,
        ForeColor = Theme.LogFore,
    };
    private readonly Button _run = new();
    private readonly Button _rescan = new();
    private readonly Button _defender = new();
    private readonly Button _language = new();
    private readonly FlowLayoutPanel _installPanel = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        BackColor = Theme.Card,
        Padding = new Padding(0, 0, 0, 8),
    };
    private readonly List<(Control Control, string Ru, string En)> _labels = [];
    private readonly List<(CheckBox Box, InstallOption Option)> _options = [];
    private bool _busy;

    public MainForm()
    {
        Text = AppVersion.WindowTitle;
        Width = 1140;
        Height = 780;
        MinimumSize = new Size(980, 680);
        StartPosition = FormStartPosition.CenterScreen;
        Font = Theme.Ui;
        BackColor = Theme.Canvas;
        ForeColor = Theme.Ink;
        DoubleBuffered = true;

        var header = BuildHeader();
        var accent = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Theme.Accent };
        var buttons = BuildButtons();
        var logWrap = BuildLog();
        var body = BuildBody();

        Controls.Add(body);
        Controls.Add(logWrap);
        Controls.Add(buttons);
        Controls.Add(accent);
        Controls.Add(header);

        BuildInstallOptions();
        _labels.Add((_foundTitle, "Найдено", "Found"));
        _labels.Add((_startupTitle, "Прочая автозагрузка", "Other startup"));
        _labels.Add((_installTitle, "Поставить заодно", "Install as well"));
        _labels.Add((_logTitle, "Журнал", "Log"));
        Log.LineWritten += OnLog;
        ApplyLanguage();
        Shown += async (_, _) => await RescanAsync();
    }

    private Panel BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 108,
            BackColor = Theme.Card,
            Padding = new Padding(22, 16, 22, 12),
        };
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Card,
        };
        var title = new Label
        {
            Text = "ya360total-killer",
            Font = Theme.Title,
            ForeColor = Theme.Ink,
            AutoSize = true,
            Margin = new Padding(0, 0, 12, 0),
            BackColor = Theme.Card,
        };
        var badge = new Label
        {
            Text = "  " + AppVersion.Name + "  ",
            Font = Theme.BadgeFont,
            ForeColor = Theme.Accent,
            BackColor = Theme.Soft,
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 0),
            TextAlign = ContentAlignment.MiddleCenter,
        };
        row.Controls.Add(title);
        row.Controls.Add(badge);
        _hint.Dock = DockStyle.Fill;
        _hint.ForeColor = Theme.Muted;
        _hint.BackColor = Theme.Card;
        _hint.TextAlign = ContentAlignment.TopLeft;
        header.Controls.Add(_hint);
        header.Controls.Add(row);
        return header;
    }

    private FlowLayoutPanel BuildButtons()
    {
        Theme.StylePrimary(_run);
        Theme.StyleSecondary(_rescan);
        Theme.StyleSecondary(_defender);
        Theme.StyleSecondary(_language);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            Padding = new Padding(18, 12, 18, 12),
            BackColor = Theme.Canvas,
            WrapContents = false,
        };
        buttons.Controls.AddRange([_run, _rescan, _defender, _language]);
        _run.Click += async (_, _) => await RunAsync();
        _rescan.Click += async (_, _) => await RescanAsync();
        _defender.Click += async (_, _) => await DefenderAsync();
        _language.Click += (_, _) =>
        {
            UiText.English = !UiText.English;
            ApplyLanguage();
        };
        return buttons;
    }

    private Panel BuildLog()
    {
        try
        {
            _log.Font = new Font("Cascadia Mono", 9.5f);
        }
        catch
        {
            _log.Font = new Font("Consolas", 9.5f);
        }

        var dark = new Panel { Dock = DockStyle.Fill, BackColor = Theme.LogBack, Padding = new Padding(10, 8, 4, 8) };
        dark.Controls.Add(_log);
        _logTitle.Dock = DockStyle.Top;
        _logTitle.Height = 26;
        _logTitle.Font = Theme.Section;
        _logTitle.ForeColor = Theme.Ink;
        _logTitle.BackColor = Theme.Canvas;
        var wrap = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 188,
            BackColor = Theme.Canvas,
            Padding = new Padding(12, 0, 12, 4),
        };
        wrap.Controls.Add(dark);
        wrap.Controls.Add(_logTitle);
        return wrap;
    }

    private TableLayoutPanel BuildBody()
    {
        StyleList(_found);
        StyleList(_startup);
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Canvas,
            Padding = new Padding(6, 8, 6, 4),
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, BackColor = Theme.Canvas };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        left.Controls.Add(Theme.Pad(Theme.MakeCard(_found, _foundTitle), new Padding(6)), 0, 0);
        left.Controls.Add(Theme.Pad(Theme.MakeCard(_startup, _startupTitle), new Padding(6)), 0, 1);

        var install = Theme.Pad(Theme.MakeCard(_installPanel, _installTitle), new Padding(6));
        body.Controls.Add(left, 0, 0);
        body.Controls.Add(install, 1, 0);
        return body;
    }

    private static void StyleList(CheckedListBox list)
    {
        list.BackColor = Theme.Card;
        list.ForeColor = Theme.Ink;
        list.Font = Theme.Ui;
        list.BorderStyle = BorderStyle.None;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            MessageBox.Show(
                this,
                UiText.S("Нужны права администратора.", "Administrator rights are required."),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void BuildInstallOptions()
    {
        string? category = null;
        foreach (var option in Catalog.InstallOptions)
        {
            if (category != option.CategoryRu)
            {
                category = option.CategoryRu;
                var label = new Label
                {
                    AutoSize = true,
                    Font = Theme.BadgeFont,
                    ForeColor = Theme.Accent,
                    BackColor = Theme.Card,
                    Margin = new Padding(0, 14, 0, 4),
                };
                _installPanel.Controls.Add(label);
                _labels.Add((label, option.CategoryRu, option.CategoryEn));
            }

            var box = new CheckBox
            {
                AutoSize = true,
                Checked = option.DefaultChecked,
                Margin = new Padding(4, 3, 0, 3),
                ForeColor = Theme.Ink,
                BackColor = Theme.Card,
                Font = Theme.Ui,
            };
            _installPanel.Controls.Add(box);
            _options.Add((box, option));
        }
    }

    private void ApplyLanguage()
    {
        Text = AppVersion.WindowTitle;
        _hint.Text = UiText.S(
            "Снимается только отмеченное, вместе с хвостами. Legacy Launcher не предлагается.\nГалочки установки — только нормальные программы.",
            "Only checked items are removed, leftovers included. Legacy Launcher is never offered.\nInstall boxes are normal programs only.");
        _run.Text = UiText.S("Выполнить", "Run");
        _rescan.Text = UiText.S("Обновить список", "Rescan");
        _defender.Text = UiText.S("Включить Защитник", "Enable Defender");
        _language.Text = UiText.English ? "Русский" : "English";
        foreach (var (control, ru, en) in _labels)
            control.Text = UiText.S(ru, en);
        foreach (var (box, option) in _options)
            box.Text = option.Zapret
                ? UiText.S("zapret (службой)", "zapret (as a service)")
                : option.Name;
    }

    private async Task RescanAsync()
    {
        if (_busy)
            return;
        SetBusy(true);
        try
        {
            Log.Write(UiText.S("Поиск.", "Scanning."));
            var scan = await Task.Run(Scanner.Scan);
            _found.Items.Clear();
            foreach (var item in scan.Targets)
                _found.Items.Add(item, item.CheckedByDefault);
            _startup.Items.Clear();
            foreach (var item in scan.OtherStartup)
                _startup.Items.Add(item, false);
            Log.Write(UiText.S(
                $"Найдено программ и ярлыков: {scan.Targets.Count}. Прочая автозагрузка: {scan.OtherStartup.Count}.",
                $"Programs and shortcuts: {scan.Targets.Count}. Other startup: {scan.OtherStartup.Count}."));
        }
        catch (Exception ex)
        {
            Log.Write(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunAsync()
    {
        if (_busy)
            return;
        var removals = Checked(_found).Concat(Checked(_startup)).ToList();
        var installs = _options.Where(item => item.Box.Checked).Select(item => item.Option).ToList();
        if (!Confirm(removals, installs))
            return;

        SetBusy(true);
        try
        {
            await Remover.RemoveAsync(removals, CancellationToken.None);
            await Setup.InstallAsync(installs, CancellationToken.None);
            await Sdio.OpenAsync(CancellationToken.None);
            await CureIt.RunAsync(AskReboot, CancellationToken.None);
            Log.Write(UiText.S("Готово.", "Done."));
        }
        catch (Exception ex)
        {
            Log.Write(ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task DefenderAsync()
    {
        if (_busy)
            return;
        SetBusy(true);
        try
        {
            await Setup.EnableDefenderAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Log.Write(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private bool Confirm(IReadOnlyList<FoundItem> removals, IReadOnlyList<InstallOption> installs)
    {
        var text = new StringBuilder();
        text.AppendLine(UiText.S("Будет снято:", "Will remove:"));
        if (removals.Count == 0)
            text.AppendLine(UiText.S("  (ничего)", "  (nothing)"));
        foreach (var item in removals)
        {
            var tail = item.ShortcutOnly || item.Kind != FoundKind.Program
                ? UiText.S("только этот пункт", "this item only")
                : UiText.S("и его хвосты: службы, задачи, автозагрузка, папки", "and its leftovers: services, tasks, startup, folders");
            text.AppendLine("  " + item.Caption);
            text.AppendLine("    " + tail);
        }

        text.AppendLine();
        text.AppendLine(UiText.S("Будет поставлено:", "Will install:"));
        if (installs.Count == 0)
            text.AppendLine(UiText.S("  (ничего)", "  (nothing)"));
        foreach (var option in installs)
            text.AppendLine("  " + option.Name + (option.Zapret ? UiText.S(" — службой", " — as a service") : ""));

        text.AppendLine();
        text.AppendLine(UiText.S(
            "Потом откроется портативный Snappy Driver Installer Origin, затем страница Dr.Web CureIt. Когда файл появится, на рабочем столе будет ярлык «Запустить проверку» и вопрос про безопасный режим.",
            "Then portable Snappy Driver Installer Origin opens, then the Dr.Web CureIt page. When the file appears, a “Run scan” desktop shortcut is created and safe mode is offered."));
        return ConfirmDialog.Show(this, text.ToString());
    }

    private static bool AskReboot() =>
        MessageBox.Show(
            UiText.S(
                "Перезагрузить сейчас в безопасный режим для полной проверки?",
                "Reboot now into safe mode for a full scan?"),
            AppVersion.WindowTitle,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private static List<FoundItem> Checked(CheckedListBox list)
    {
        var items = new List<FoundItem>();
        foreach (var item in list.CheckedItems)
        {
            if (item is FoundItem found)
                items.Add(found);
        }

        return items;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _run.Enabled = !busy;
        _rescan.Enabled = !busy;
        _defender.Enabled = !busy;
        UseWaitCursor = busy;
    }

    private void OnLog(string line)
    {
        if (IsDisposed)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => OnLog(line));
            return;
        }

        _log.AppendText(line + Environment.NewLine);
    }
}

internal static class ConfirmDialog
{
    public static bool Show(IWin32Window owner, string text)
    {
        using var form = new Form
        {
            Text = AppVersion.WindowTitle,
            Width = 760,
            Height = 560,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            Font = Theme.Ui,
            BackColor = Theme.Canvas,
            ForeColor = Theme.Ink,
        };
        var header = new Label
        {
            Dock = DockStyle.Top,
            Height = 48,
            Text = UiText.S("  Проверьте, что будет сделано", "  Check what will happen"),
            Font = Theme.Section,
            ForeColor = Theme.Ink,
            BackColor = Theme.Card,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        var accent = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Theme.Accent };
        var box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Text = text,
            BackColor = Theme.Card,
            ForeColor = Theme.Ink,
            Font = Theme.Ui,
        };
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16), BackColor = Theme.Canvas };
        page.Controls.Add(box);
        var yes = new Button { Text = UiText.S("Да", "Yes"), DialogResult = DialogResult.Yes };
        var no = new Button { Text = UiText.S("Нет", "No"), DialogResult = DialogResult.No };
        Theme.StylePrimary(yes);
        Theme.StyleSecondary(no);
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 10),
            BackColor = Theme.Canvas,
        };
        panel.Controls.Add(no);
        panel.Controls.Add(yes);
        form.Controls.Add(page);
        form.Controls.Add(panel);
        form.Controls.Add(accent);
        form.Controls.Add(header);
        form.CancelButton = no;
        return form.ShowDialog(owner) == DialogResult.Yes;
    }
}

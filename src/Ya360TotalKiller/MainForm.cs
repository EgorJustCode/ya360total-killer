using System.Security.Principal;
using System.Text;

namespace Ya360TotalKiller;

internal sealed class MainForm : Form
{
    private readonly Label _banner = new();
    private readonly Label _hint = new();
    private readonly GroupBox _foundGroup = new();
    private readonly GroupBox _startupGroup = new();
    private readonly GroupBox _installGroup = new();
    private readonly CheckedListBox _found = new() { CheckOnClick = true, Dock = DockStyle.Fill };
    private readonly CheckedListBox _startup = new() { CheckOnClick = true, Dock = DockStyle.Fill };
    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9f),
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
        Padding = new Padding(8),
    };
    private readonly List<(Control Control, string Ru, string En)> _labels = [];
    private readonly List<(CheckBox Box, InstallOption Option)> _options = [];
    private bool _busy;

    public MainForm()
    {
        Text = "ya360total-killer 0.5 pre-release";
        Width = 1100;
        Height = 760;
        MinimumSize = new Size(900, 640);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10f);

        _banner.Dock = DockStyle.Top;
        _banner.Height = 36;
        _banner.TextAlign = ContentAlignment.MiddleLeft;
        _banner.BackColor = Color.FromArgb(255, 236, 179);
        _banner.Padding = new Padding(8, 0, 0, 0);
        _hint.Dock = DockStyle.Top;
        _hint.Height = 44;
        _hint.Padding = new Padding(8, 4, 8, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(8, 8, 8, 0),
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

        var logGroup = new GroupBox { Dock = DockStyle.Bottom, Height = 160 };
        logGroup.Controls.Add(_log);
        _labels.Add((logGroup, "Журнал", "Log"));

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(8),
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        _foundGroup.Dock = DockStyle.Fill;
        _startupGroup.Dock = DockStyle.Fill;
        _foundGroup.Controls.Add(_found);
        _startupGroup.Controls.Add(_startup);
        left.Controls.Add(_foundGroup, 0, 0);
        left.Controls.Add(_startupGroup, 0, 1);
        _installGroup.Dock = DockStyle.Fill;
        _installGroup.Controls.Add(_installPanel);
        body.Controls.Add(left, 0, 0);
        body.Controls.Add(_installGroup, 1, 0);

        Controls.Add(body);
        Controls.Add(logGroup);
        Controls.Add(buttons);
        Controls.Add(_hint);
        Controls.Add(_banner);

        BuildInstallOptions();
        _labels.Add((_foundGroup, "Найдено", "Found"));
        _labels.Add((_startupGroup, "Прочая автозагрузка", "Other startup"));
        _labels.Add((_installGroup, "Поставить заодно", "Install as well"));
        Log.LineWritten += OnLog;
        ApplyLanguage();
        Shown += async (_, _) => await RescanAsync();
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
                    Font = new Font(Font, FontStyle.Bold),
                    Margin = new Padding(0, 8, 0, 2),
                };
                _installPanel.Controls.Add(label);
                _labels.Add((label, option.CategoryRu, option.CategoryEn));
            }

            var box = new CheckBox
            {
                AutoSize = true,
                Checked = option.DefaultChecked,
                Margin = new Padding(12, 2, 0, 2),
            };
            _installPanel.Controls.Add(box);
            _options.Add((box, option));
        }
    }

    private void ApplyLanguage()
    {
        _banner.Text = "  ya360total-killer 0.5 pre-release";
        _hint.Text = UiText.S(
            "Снимается только отмеченное, вместе с хвостами. Legacy Launcher не предлагается. Галочки установки — только нормальные программы.",
            "Only checked items are removed, leftovers included. Legacy Launcher is never offered. Install boxes are normal programs only.");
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
            "ya360total-killer 0.5 pre-release",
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
            Text = "ya360total-killer 0.5 pre-release",
            Width = 720,
            Height = 520,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            Font = new Font("Segoe UI", 10f),
        };
        var box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Text = text,
        };
        var yes = new Button
        {
            Text = UiText.S("Да", "Yes"),
            DialogResult = DialogResult.Yes,
            AutoSize = true,
        };
        var no = new Button
        {
            Text = UiText.S("Нет", "No"),
            DialogResult = DialogResult.No,
            AutoSize = true,
        };
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8),
        };
        panel.Controls.Add(no);
        panel.Controls.Add(yes);
        form.Controls.Add(box);
        form.Controls.Add(panel);
        form.CancelButton = no;
        return form.ShowDialog(owner) == DialogResult.Yes;
    }
}

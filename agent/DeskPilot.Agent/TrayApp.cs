#if WINDOWS
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskPilot.Agent;

/// <summary>What the PC window's buttons do, handed over by Program.</summary>
public sealed record TrayActions(
    Func<byte[]> NewPairingQr,
    Action ForgetPhones,
    Func<string> CheckFps,
    Func<string?, string?, string?> LinkDiscord,
    Func<int> PairedPhones,
    Func<bool> UsbReady,
    Func<Task<string?>> DownloadUsbTools);

/// <summary>
/// DeskPilot on Windows: an icon by the clock, and a window with pairing, Discord and what DeskPilot says. Closing the
/// window keeps DeskPilot running; Quit in the icon's menu stops it.
/// </summary>
public static class TrayApp
{
    public static void Run(TrayActions actions, LogLines log, bool minimized)
    {
        // Windows Forms needs a single threaded apartment thread of its own.
        var ui = new Thread(() =>
        {
            Application.EnableVisualStyles();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            using var window = new TrayWindow(actions, log, minimized);
            Application.Run(window);
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
    }

    public static void AlreadyRunning() =>
        MessageBox.Show("DeskPilot is already running. Look for its icon by the clock.", "DeskPilot",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
}

sealed class TrayWindow : Form
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    readonly TrayActions actions;
    readonly LogLines log;
    readonly NotifyIcon tray;
    readonly Label status = new() { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) };
    readonly PictureBox qr = new() { Size = new Size(260, 260), SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
    readonly Label qrNote = new()
    {
        AutoSize = true,
        Visible = false,
        Text = "Scan this with the DeskPilot app on your phone or tablet. It works once, for 5 minutes.",
    };
    readonly TextBox lines = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Font = new Font(FontFamily.GenericMonospace, 9),
    };
    readonly Button fpsButton = new() { Text = "Check FPS", AutoSize = true };
    bool startHidden;
    bool quitting;
    bool toldItKeepsRunning;

    public TrayWindow(TrayActions actions, LogLines log, bool minimized)
    {
        this.actions = actions;
        this.log = log;
        startHidden = minimized;
        Text = "DeskPilot";
        Icon = AppIcon();
        ClientSize = new Size(620, 640);
        StartPosition = FormStartPosition.CenterScreen;

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([
            Button("Pair a phone", Pair),
            Button("Link Discord", LinkDiscord),
            Button("Set up USB", SetUpUsb),
            fpsButton,
            Button("Forget phones", Forget),
        ]);
        fpsButton.Click += (_, _) => CheckFps();
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(status);
        layout.Controls.Add(buttons);
        layout.Controls.Add(qr);
        layout.Controls.Add(qrNote);
        layout.Controls.Add(lines);
        Controls.Add(layout);

        var startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartsWithWindows() };
        startup.CheckedChanged += (_, _) => SetStartsWithWindows(startup.Checked);
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open DeskPilot", null, (_, _) => ShowWindow());
        menu.Items.Add("Pair a phone", null, (_, _) => Pair());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit DeskPilot", null, (_, _) => Quit());
        tray = new NotifyIcon { Icon = Icon, Text = "DeskPilot", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowWindow();

        var refresh = new System.Windows.Forms.Timer { Interval = 2000 };
        refresh.Tick += (_, _) => ShowStatus();
        refresh.Start();
        ShowStatus();

        // Lines can arrive from any thread; the window shows them on its own.
        _ = Handle;
        lines.Lines = [.. log.Recent];
        log.Added += OnLine;
        if (actions.PairedPhones() == 0)
        {
            startHidden = false;
            Pair();
        }
    }

    static Button Button(string text, Action onClick)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => onClick();
        return button;
    }

    static Icon AppIcon() =>
        (Environment.ProcessPath is { } exe ? Icon.ExtractAssociatedIcon(exe) : null) ?? SystemIcons.Application;

    void ShowStatus()
    {
        var phones = actions.PairedPhones();
        status.Text = $"DeskPilot is running on {Environment.MachineName}. "
            + (phones == 1 ? "1 phone is paired." : $"{phones} phones are paired.");
    }

    void OnLine(string line)
    {
        if (IsHandleCreated)
        {
            BeginInvoke(() =>
            {
                lines.AppendText((lines.TextLength > 0 ? Environment.NewLine : "") + line);
                if (lines.Lines.Length > LogLines.MaxLines * 2)
                {
                    lines.Lines = [.. log.Recent];
                }
            });
        }
    }

    void Pair()
    {
        using var png = new MemoryStream(actions.NewPairingQr());
        using var picture = Image.FromStream(png);
        qr.Image?.Dispose();
        qr.Image = new Bitmap(picture);
        qr.Visible = qrNote.Visible = true;
        ShowWindow();
    }

    void LinkDiscord()
    {
        using var dialog = new DiscordDialog(actions.LinkDiscord);
        dialog.ShowDialog(this);
    }

    const string UsbSteps =
        "On the tablet: Settings, About tablet, Software information, tap Build number 7 times. Then in Settings, "
        + "Developer options, turn on USB debugging. Plug it into this PC and tap Allow when it asks.";

    async void SetUpUsb()
    {
        if (actions.UsbReady())
        {
            MessageBox.Show(this, "USB is ready.\n\n" + UsbSteps, "Set up USB", MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, "USB needs Android's USB tool (adb, about 15 MB). Download it from Google now?",
            "Set up USB", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        UseWaitCursor = true;
        var problem = await actions.DownloadUsbTools();
        UseWaitCursor = false;
        MessageBox.Show(this, problem ?? "USB is ready.\n\n" + UsbSteps, "Set up USB", MessageBoxButtons.OK,
            problem is null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    void CheckFps()
    {
        fpsButton.Enabled = false;
        Console.WriteLine("Switch to your game now. Checking in 5 seconds...");
        _ = Task.Run(() =>
        {
            Console.WriteLine(actions.CheckFps());
            BeginInvoke(() => fpsButton.Enabled = true);
        });
    }

    void Forget()
    {
        if (MessageBox.Show(this, "Unpair every phone and tablet? Each one has to scan a new QR code after this.",
            "Forget phones", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            actions.ForgetPhones();
            ShowStatus();
        }
    }

    void ShowWindow()
    {
        startHidden = false;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    void Quit()
    {
        quitting = true;
        tray.Visible = false;
        Application.Exit();
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(!startHidden && value);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quitting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!toldItKeepsRunning)
            {
                toldItKeepsRunning = true;
                tray.ShowBalloonTip(3000, "DeskPilot", "DeskPilot keeps running here. Right click the icon to quit.",
                    ToolTipIcon.Info);
            }
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            log.Added -= OnLine;
            tray.Dispose();
            qr.Image?.Dispose();
        }
        base.Dispose(disposing);
    }

    static bool StartsWithWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("DeskPilot") is string;
    }

    static void SetStartsWithWindows(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on && Environment.ProcessPath is { } exe)
        {
            key.SetValue("DeskPilot", $"\"{exe}\" --minimized");
        }
        else
        {
            key.DeleteValue("DeskPilot", throwOnMissingValue: false);
        }
    }
}

/// <summary>Asks for your Discord app's client ID and secret, with the steps to make the app.</summary>
sealed class DiscordDialog : Form
{
    const string Portal = "https://discord.com/developers/applications";

    public DiscordDialog(Func<string?, string?, string?> link)
    {
        Text = "Link Discord";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var steps = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(460, 0),
            Text = "Discord only lets an app control your voice when it's your own app. Make one, free:\n"
                + "1. Open the developer portal and click New Application.\n"
                + $"2. On its OAuth2 page, add the redirect {DiscordLink.RedirectUri} and save.\n"
                + "3. Copy the Client ID, then click Reset Secret and copy the Client Secret.",
        };
        var portal = new LinkLabel { AutoSize = true, Text = "Open the Discord developer portal" };
        portal.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(Portal) { UseShellExecute = true })?.Dispose();
        var id = new TextBox { Width = 460, PlaceholderText = "Client ID" };
        // Hidden, so anyone behind you can't read it.
        var secret = new TextBox { Width = 460, PlaceholderText = "Client Secret", UseSystemPasswordChar = true };
        var save = new Button { Text = "Save and link", AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (link(id.Text, secret.Text) is { } problem)
            {
                MessageBox.Show(this, problem, "Link Discord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Close();
        };
        AcceptButton = save;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([save, cancel]);
        var layout = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        layout.Controls.AddRange([steps, portal, id, secret, buttons]);
        Controls.Add(layout);
    }
}
#endif

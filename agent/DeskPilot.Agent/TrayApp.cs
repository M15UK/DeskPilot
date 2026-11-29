#if WINDOWS
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskPilot.Agent;

/// <summary>What the PC window shows on its status cards: a short text each, and whether it works.</summary>
public sealed record TrayStatus(int Phones, (string Text, bool Ok) Usb, (string Text, bool Ok) Cpu,
    (string Text, bool Ok) Discord);

/// <summary>What the PC window's buttons do, handed over by Program.</summary>
public sealed record TrayActions(
    Func<byte[]> NewPairingQr,
    Action ForgetPhones,
    Func<string> CheckFps,
    Func<string?, string?, string?> LinkDiscord,
    Func<TrayStatus> Status,
    Func<bool> UsbReady,
    Func<Task<string?>> DownloadUsbTools,
    Func<Update?> AvailableUpdate,
    Func<Task<string?>> InstallUpdate);

/// <summary>
/// DeskPilot on Windows: an icon by the clock, and a dark window like the phone app's, with pairing, the status of
/// USB, the CPU temperature and Discord, and what DeskPilot says. Closing the window keeps DeskPilot running; Quit in
/// the icon's menu stops it.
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

/// <summary>The phone app's Midnight colours.</summary>
static class Theme
{
    public static readonly Color Background = Color.FromArgb(13, 16, 23);
    public static readonly Color Card = Color.FromArgb(22, 27, 36);
    public static readonly Color Raised = Color.FromArgb(32, 39, 52);
    public static readonly Color Border = Color.FromArgb(38, 45, 58);
    public static readonly Color Text = Color.FromArgb(232, 236, 244);
    public static readonly Color Muted = Color.FromArgb(138, 147, 166);
    public static readonly Color Accent = Color.FromArgb(76, 141, 255);
    public static readonly Color Green = Color.FromArgb(74, 222, 128);
    public static readonly Color Amber = Color.FromArgb(255, 181, 71);
    public static readonly Color Red = Color.FromArgb(255, 90, 95);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    /// <summary>A size for 100% display scaling, grown with Windows' scaling like the text.</summary>
    public static int Px(this Control control, int pixels) => control.LogicalToDeviceUnits(pixels);

    public static Padding Pad(this Control control, int all) => new(control.Px(all));

    public static Padding Pad(this Control control, int left, int top, int right, int bottom) =>
        new(control.Px(left), control.Px(top), control.Px(right), control.Px(bottom));

    /// <summary>The colour a control sits on: a card's fill, or the first parent that isn't see-through.</summary>
    public static Color Behind(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is global::DeskPilot.Agent.Card)
            {
                return Card;
            }
            if (parent.BackColor.A == 255)
            {
                return parent.BackColor;
            }
        }
        return Background;
    }

    public static GraphicsPath Rounded(Rectangle box, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(box.X, box.Y, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>A rounded card. Its colour is painted as the background, so see-through labels on it show it.</summary>
class Card : Panel
{
    public Card()
    {
        DoubleBuffered = true;
        // Paints all of it again when it changes size, or the old rounded edge stays behind.
        ResizeRedraw = true;
        Padding = this.Pad(16);
        BackColor = Theme.Background;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Behind(this));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), this.Px(14));
        using var fill = new SolidBrush(Theme.Card);
        using var edge = new Pen(Theme.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(edge, path);
    }
}

/// <summary>A rounded button like the phone app's: filled with the accent colour, or raised on the card.</summary>
sealed class PillButton : Button
{
    readonly bool primary;
    bool hovered;

    public PillButton(string text, bool primary = false, Color? textColour = null)
    {
        this.primary = primary;
        Text = text;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = Theme.Font(10, FontStyle.Bold);
        ForeColor = textColour ?? (primary ? Color.White : Theme.Text);
        Height = this.Px(40);
        Fit();
        Cursor = Cursors.Hand;
        Margin = this.Pad(0, 0, 10, 10);
        MouseEnter += (_, _) => { hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { hovered = false; Invalidate(); };
    }

    /// <summary>Makes the button as wide as its text.</summary>
    public void Fit() => Width = TextRenderer.MeasureText(Text, Font).Width + this.Px(40);

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Behind(this));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var colour = primary ? Theme.Accent : Theme.Raised;
        if (hovered)
        {
            colour = ControlPaint.Light(colour, 0.15f);
        }
        if (!Enabled)
        {
            colour = Theme.Border;
        }
        using var path = Theme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2 - 1);
        using var fill = new SolidBrush(colour);
        e.Graphics.FillPath(fill, path);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>One status card: a title, a coloured dot and a short text, which wraps onto a second line.</summary>
sealed class StatusCard : Card
{
    readonly Label title;
    readonly Label value;
    Color dot = Theme.Muted;

    public StatusCard(string name)
    {
        Padding = this.Pad(16, 12, 16, 8);
        Height = this.Px(96);
        Dock = DockStyle.Fill;
        value = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            Font = Theme.Font(11, FontStyle.Bold),
            Padding = this.Pad(0, 4, 0, 0),
            AutoEllipsis = true,
        };
        title = new Label
        {
            Text = name.ToUpperInvariant(),
            AutoSize = true,
            Dock = DockStyle.Top,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            Font = Theme.Font(8.5f, FontStyle.Bold),
            Padding = this.Pad(16, 0, 0, 0),
        };
        Controls.Add(value);
        Controls.Add(title);
    }

    public void Show(string text, Color colour)
    {
        value.Text = text;
        dot = colour;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        var size = this.Px(9);
        using var brush = new SolidBrush(dot);
        e.Graphics.FillEllipse(brush, title.Left, title.Top + (title.Height - size) / 2, size, size);
    }
}

sealed class TrayWindow : Form
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string UsbSteps =
        "On the tablet: Settings, About tablet, Software information, tap Build number 7 times. Then in Settings, "
        + "Developer options, turn on USB debugging. Plug it into this PC and tap Allow when it asks. DeskPilot "
        + "opens on the tablet and connects over the cable.";

    readonly TrayActions actions;
    readonly LogLines log;
    readonly NotifyIcon tray;
    readonly Label subtitle = Words($"Version {Updater.Current.ToString(3)} on {Environment.MachineName}", 10,
        Theme.Muted);
    readonly PictureBox qr = new()
    {
        SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.White,
        Visible = false,
    };
    readonly Label qrNote = Words("Click the button, then scan the QR code with the DeskPilot app. Or plug a tablet "
        + "into this PC with a USB cable.", 10, Theme.Muted);
    readonly StatusCard phones = new("Phones");
    readonly StatusCard usb = new("USB");
    readonly StatusCard cpu = new("CPU temperature");
    readonly StatusCard discord = new("Discord");
    readonly PillButton fpsButton = new("Check FPS");
    readonly PillButton updateButton = new("Update DeskPilot", primary: true);
    Update? shownUpdate;
    readonly TextBox lines = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Card,
        ForeColor = Theme.Muted,
        Font = new Font("Consolas", 9),
    };
    bool startHidden;
    bool quitting;
    bool toldItKeepsRunning;
    bool refreshing;

    public TrayWindow(TrayActions actions, LogLines log, bool minimized)
    {
        this.actions = actions;
        this.log = log;
        startHidden = minimized;
        Text = "DeskPilot";
        Icon = AppIcon();
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Font(10);
        StartPosition = FormStartPosition.CenterScreen;
        // shortcut: sized for the main screen's scaling when it opens; moving it to a screen with other scaling
        // keeps these sizes. Scale on DpiChanged if people use mixed screens.
        var screen = Screen.PrimaryScreen?.WorkingArea.Size ?? new Size(1280, 720);
        Size = new Size(Math.Min(this.Px(920), screen.Width), Math.Min(this.Px(780), screen.Height));
        MinimumSize = new Size(Math.Min(this.Px(720), screen.Width), Math.Min(this.Px(560), screen.Height));
        qr.Size = new Size(this.Px(200), this.Px(200));
        qr.Margin = this.Pad(20, 0, 0, 0);
        qrNote.MaximumSize = new Size(this.Px(520), 0);
        // The log's scroll bar in Windows' dark look, like File Explorer's.
        lines.HandleCreated += (_, _) => SetWindowTheme(lines.Handle, "DarkMode_Explorer", null);

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = this.Pad(24, 20, 24, 24),
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < 4; row++)
        {
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(Header(), 0, 0);
        page.Controls.Add(StatusCards(), 0, 1);
        page.Controls.Add(PairingCard(), 0, 2);
        page.Controls.Add(Tools(), 0, 3);
        page.Controls.Add(Activity(), 0, 4);
        Controls.Add(page);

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

        var refresh = new System.Windows.Forms.Timer { Interval = 3000 };
        refresh.Tick += (_, _) => RefreshStatus();
        refresh.Start();

        // Lines can arrive from any thread; the window shows them on its own.
        _ = Handle;
        lines.Lines = [.. log.Recent];
        log.Added += OnLine;
        RefreshStatus();
    }

    static Label Words(string text, float size, Color colour, FontStyle style = FontStyle.Regular,
        DockStyle dock = DockStyle.None) =>
        new()
        {
            Text = text,
            AutoSize = true,
            Dock = dock,
            Margin = Padding.Empty,
            ForeColor = colour,
            BackColor = Color.Transparent,
            Font = Theme.Font(size, style),
        };

    /// <summary>A see-through table one row high that grows to fit what's in it.</summary>
    static TableLayoutPanel Row(int columns) => new()
    {
        Dock = DockStyle.Fill,
        AutoSize = true,
        ColumnCount = columns,
        RowCount = 1,
        Margin = Padding.Empty,
        BackColor = Color.Transparent,
    };

    Control Header()
    {
        var header = Row(columns: 3);
        header.Margin = this.Pad(0, 0, 0, 16);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var side = this.Px(48);
        var logo = new PictureBox
        {
            Image = new Icon(Icon!, side, side).ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(side, side),
            Anchor = AnchorStyles.Left,
            Margin = this.Pad(0, 0, 14, 0),
        };
        var titles = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty,
            BackColor = Color.Transparent,
        };
        subtitle.Margin = this.Pad(2, 0, 0, 0);
        titles.Controls.AddRange([Words("DeskPilot", 20, Theme.Text, FontStyle.Bold), subtitle]);
        // Shown when GitHub has a newer DeskPilot: one click downloads, checks and installs it.
        updateButton.Anchor = AnchorStyles.Right;
        updateButton.Margin = Padding.Empty;
        updateButton.Visible = false;
        updateButton.Click += async (_, _) =>
        {
            updateButton.Enabled = false;
            if (await actions.InstallUpdate() is { } problem)
            {
                MessageBox.Show(this, problem, "Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                updateButton.Enabled = true;
            }
        };
        header.Controls.Add(logo, 0, 0);
        header.Controls.Add(titles, 1, 0);
        header.Controls.Add(updateButton, 2, 0);
        return header;
    }

    Control StatusCards()
    {
        var cards = Row(columns: 4);
        cards.Margin = this.Pad(0, 0, 0, 16);
        StatusCard[] all = [phones, usb, cpu, discord];
        for (var column = 0; column < all.Length; column++)
        {
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            all[column].Margin = this.Pad(column == 0 ? 0 : 6, 0, column == all.Length - 1 ? 0 : 6, 0);
            cards.Controls.Add(all[column], column, 0);
        }
        return cards;
    }

    Control PairingCard()
    {
        var card = new Card
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = this.Pad(0, 0, 0, 16),
        };
        card.Padding = card.Pad(20);
        var heading = Words("Pair a phone or tablet", 13, Theme.Text, FontStyle.Bold);
        heading.Margin = this.Pad(0, 0, 0, 6);
        var pair = new PillButton("Show pairing QR code", primary: true) { Margin = this.Pad(0, 14, 0, 0) };
        pair.Click += (_, _) => Pair();
        var words = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty,
            BackColor = Color.Transparent,
        };
        words.Controls.AddRange([heading, qrNote, pair]);
        var row = Row(columns: 2);
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(words, 0, 0);
        row.Controls.Add(qr, 1, 0);
        card.Controls.Add(row);
        return card;
    }

    Control Tools()
    {
        var discordButton = new PillButton("Link Discord");
        discordButton.Click += (_, _) => LinkDiscord();
        var usbButton = new PillButton("Set up USB");
        usbButton.Click += (_, _) => SetUpUsb();
        fpsButton.Click += (_, _) => CheckFps();
        var forget = new PillButton("Forget phones", textColour: Theme.Red);
        forget.Click += (_, _) => Forget();
        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = this.Pad(0, 0, 0, 6),
            BackColor = Color.Transparent,
        };
        tools.Controls.AddRange([discordButton, usbButton, fpsButton, forget]);
        return tools;
    }

    Control Activity()
    {
        var card = new Card { Dock = DockStyle.Fill, Margin = Padding.Empty };
        var title = Words("ACTIVITY", 8.5f, Theme.Muted, FontStyle.Bold, DockStyle.Top);
        title.Padding = this.Pad(0, 0, 0, 8);
        card.Controls.Add(lines);
        card.Controls.Add(title);
        return card;
    }

    static Icon AppIcon() =>
        (Environment.ProcessPath is { } exe ? Icon.ExtractAssociatedIcon(exe) : null) ?? SystemIcons.Application;

    // The checks can take a moment (the CPU temperature asks DeskPilot Sensors), so they run off the window's thread.
    async void RefreshStatus()
    {
        if (refreshing)
        {
            return;
        }
        refreshing = true;
        try
        {
            var status = await Task.Run(actions.Status);
            phones.Show(status.Phones == 1 ? "1 paired" : $"{status.Phones} paired",
                status.Phones > 0 ? Theme.Green : Theme.Amber);
            usb.Show(status.Usb.Text, status.Usb.Ok ? Theme.Green : Theme.Muted);
            cpu.Show(status.Cpu.Text, status.Cpu.Ok ? Theme.Green : Theme.Amber);
            discord.Show(status.Discord.Text, status.Discord.Ok ? Theme.Green : Theme.Muted);
            if (actions.AvailableUpdate() is { } update && update != shownUpdate)
            {
                shownUpdate = update;
                updateButton.Text = $"Update to {update.Tag}";
                updateButton.Fit();
                updateButton.Visible = true;
                tray.ShowBalloonTip(4000, "DeskPilot", $"DeskPilot {update.Tag} is out. Open DeskPilot to update.",
                    ToolTipIcon.Info);
            }
        }
        finally
        {
            refreshing = false;
        }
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
        qr.Visible = true;
        qrNote.Text = "Scan this with the DeskPilot app. It works once, for 5 minutes.";
        ShowWindow();
    }

    void LinkDiscord()
    {
        using var dialog = new DiscordDialog(actions.LinkDiscord);
        dialog.ShowDialog(this);
    }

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
        RefreshStatus();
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
        if (MessageBox.Show(this, "Unpair every phone and tablet? Each one has to pair again after this.",
            "Forget phones", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            actions.ForgetPhones();
            RefreshStatus();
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // A dark title bar to match (Windows 10 2004 and later).
        var dark = 1;
        _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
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

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr window, string appName, string? idList);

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
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Font(10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(20);

        var steps = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(460, 0),
            ForeColor = Theme.Muted,
            Text = "Discord only lets an app control your voice when it's your own app. Make one, free:\n"
                + "1. Open the developer portal and click New Application.\n"
                + $"2. On its OAuth2 page, add the redirect {DiscordLink.RedirectUri} and save.\n"
                + "3. Copy the Client ID, then click Reset Secret and copy the Client Secret.",
        };
        var portal = new LinkLabel { AutoSize = true, Text = "Open the Discord developer portal", LinkColor = Theme.Accent };
        portal.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(Portal) { UseShellExecute = true })?.Dispose();
        TextBox Field(string hint, bool hidden) => new()
        {
            Width = 460,
            PlaceholderText = hint,
            UseSystemPasswordChar = hidden,
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 8, 0, 0),
        };
        var id = Field("Client ID", hidden: false);
        // Hidden, so anyone behind you can't read it.
        var secret = Field("Client Secret", hidden: true);
        var save = new PillButton("Save and link", primary: true);
        var cancel = new PillButton("Cancel") { DialogResult = DialogResult.Cancel };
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

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 16, 0, 0),
        };
        buttons.Controls.AddRange([save, cancel]);
        var layout = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        layout.Controls.AddRange([steps, portal, id, secret, buttons]);
        Controls.Add(layout);
    }
}
#endif

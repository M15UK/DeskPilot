#if WINDOWS
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskPilot.Agent;

/// <summary>A dialog in DeskPilot's dark look that sizes itself to its content.</summary>
abstract class DarkDialog : Form
{
    protected DarkDialog(string title)
    {
        Text = title;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Font(10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
    }

    /// <summary>A column for the content. The space around it is its own: a window that fits itself ignores padding.</summary>
    protected FlowLayoutPanel Content() => new()
    {
        AutoSize = true,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        Padding = this.Pad(24, 20, 24, 20),
    };

    protected Label Heading(string text, int top) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Accent,
        Font = Theme.Font(8.5f, FontStyle.Bold),
        Margin = this.Pad(0, top, 0, 8),
    };

    protected Label Note(string text, Color? colour = null) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(this.Px(460), 0),
        ForeColor = colour ?? Theme.Muted,
        Margin = this.Pad(0, 8, 0, 0),
    };

    protected PillButton DoneButton()
    {
        var done = new PillButton("Done", primary: true) { DialogResult = DialogResult.OK, Margin = this.Pad(0, 24, 0, 0) };
        AcceptButton = done;
        CancelButton = done;
        return done;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(this);
    }
}

/// <summary>The PC app's settings: how DeskPilot updates itself, and whether it starts with Windows.</summary>
sealed class SettingsDialog : DarkDialog
{
    static readonly (UpdatePlan Plan, string Text)[] Plans =
    [
        (UpdatePlan.AutoEvery6Hours, "Update by itself, checking every 6 hours"),
        (UpdatePlan.AutoEvery12Hours, "Update by itself, checking every 12 hours"),
        (UpdatePlan.AutoOnceADay, "Update by itself, checking once a day"),
        (UpdatePlan.Manual, "Tell me when there's an update, and I click Update"),
        (UpdatePlan.Off, "Off: only check when I click Check now"),
    ];

    public SettingsDialog(TrayActions actions, Func<bool> startsWithWindows, Action<bool> setStartsWithWindows)
        : base("Settings")
    {
        var layout = Content();
        layout.Controls.Add(Heading("UPDATES", top: 0));
        foreach (var (plan, text) in Plans)
        {
            var choice = new RadioButton
            {
                Text = text,
                AutoSize = true,
                Checked = actions.Settings().Updates == plan,
                Margin = this.Pad(0, 3, 0, 3),
            };
            choice.CheckedChanged += (_, _) =>
            {
                if (choice.Checked)
                {
                    actions.ChangeSettings(actions.Settings() with { Updates = plan });
                }
            };
            layout.Controls.Add(choice);
        }
        layout.Controls.Add(Note("Windows asks you to allow each update, because DeskPilot is installed for everyone "
            + "on this PC. It closes for a moment and opens again by itself."));

        var result = Note($"This is DeskPilot {Updater.Current.ToString(3)}.");
        result.Anchor = AnchorStyles.Left;
        result.Margin = this.Pad(12, 0, 0, 0);
        var checkNow = new PillButton("Check now") { Margin = Padding.Empty };
        checkNow.Click += async (_, _) =>
        {
            checkNow.Enabled = false;
            result.Text = "Checking...";
            var update = await actions.CheckForUpdate();
            result.Text = update is null
                ? $"No newer version than {Updater.Current.ToString(3)} right now."
                : actions.Settings().Updates.InstallsItself()
                    ? $"DeskPilot {update.Tag} is out. It installs in a moment."
                    : $"DeskPilot {update.Tag} is out. Click Update at the top of the window.";
            checkNow.Enabled = true;
        };
        var check = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = this.Pad(0, 12, 0, 0) };
        check.Controls.AddRange([checkNow, result]);
        layout.Controls.Add(check);

        layout.Controls.Add(Heading("WINDOWS", top: 24));
        var startup = new CheckBox
        {
            Text = "Start DeskPilot when Windows starts",
            AutoSize = true,
            Checked = startsWithWindows(),
            Margin = this.Pad(0, 3, 0, 3),
        };
        startup.CheckedChanged += (_, _) => setStartsWithWindows(startup.Checked);
        layout.Controls.Add(startup);

        layout.Controls.Add(DoneButton());
        Controls.Add(layout);
    }
}

/// <summary>
/// Walks you through adding the YouTube Music extension. Browsers only let you add an extension that isn't from their
/// store by hand, and don't open their own pages, like chrome://extensions, for other programs. So the buttons open
/// the browser and copy what to paste: the extensions page's address, then the extension's folder.
/// </summary>
sealed class MusicExtensionDialog : DarkDialog
{
    const string Downloads = "https://github.com/M15UK/DeskPilot/releases/latest";

    // The browsers it works in: the program Windows registers each under, and its extensions page.
    static readonly (string Name, string Program, string Page)[] Browsers =
    [
        ("Brave", "brave.exe", "brave://extensions"),
        ("Chrome", "chrome.exe", "chrome://extensions"),
        ("Edge", "msedge.exe", "edge://extensions"),
    ];

    readonly System.Windows.Forms.Timer refresh = new() { Interval = 1000 };

    public MusicExtensionDialog(Func<bool> linked) : base("Music extension")
    {
        // The installer puts the extension next to DeskPilot.exe.
        var folder = Path.Combine(AppContext.BaseDirectory, "extension");
        var layout = Content();
        layout.Controls.Add(Heading("YOUTUBE MUSIC EXTENSION", top: 0));
        layout.Controls.Add(Note("It adds shuffle, repeat, the song queue and your playlists to the music card on your "
            + "device. Browsers only let you add it by hand, once:", Theme.Text));
        layout.Controls.Add(Note(
            "1. Click your browser below. It opens, and the address of its extensions page is copied: click the "
            + "address bar, press Ctrl+V, then Enter.\n"
            + "2. Turn on Developer mode.\n"
            + "3. Click Copy the folder below. In the browser, click Load unpacked, press Ctrl+V, then Select "
            + "Folder.\n"
            + "4. Open music.youtube.com and play a song.", Theme.Text));

        var browsers = Row();
        foreach (var (name, program, page) in Browsers)
        {
            if (Installed(program) is { } path)
            {
                var open = new PillButton($"Open {name}", primary: browsers.Controls.Count == 0);
                open.Click += (_, _) =>
                {
                    Copy(page);
                    Start(new ProcessStartInfo(path));
                };
                browsers.Controls.Add(open);
            }
        }
        layout.Controls.Add(browsers.Controls.Count > 0
            ? browsers
            : Note("It works in Brave, Chrome and Edge. Install one of them first."));

        var files = Row();
        if (Directory.Exists(folder))
        {
            var copy = new PillButton("Copy the folder");
            copy.Click += (_, _) => Copy(folder);
            var show = new PillButton("Show the folder");
            show.Click += (_, _) => Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\""));
            files.Controls.AddRange([copy, show]);
            layout.Controls.Add(files);
            layout.Controls.Add(Note($"The extension's folder: {folder}"));
        }
        else
        {
            // A copy of DeskPilot.exe on its own, without the installer.
            var download = new PillButton("Open the downloads");
            download.Click += (_, _) => Start(new ProcessStartInfo(Downloads) { UseShellExecute = true });
            files.Controls.Add(download);
            layout.Controls.Add(files);
            layout.Controls.Add(Note("This copy of DeskPilot came without the extension. Download "
                + "DeskPilot-extension.zip, unzip it, and pick that folder in step 3."));
        }

        var status = Note("");
        status.Margin = this.Pad(0, 16, 0, 0);
        void ShowStatus() => (status.Text, status.ForeColor) = linked()
            ? ("Working: the extension is connected to DeskPilot.", Theme.Green)
            : ("Not connected right now. Once it's added, open music.youtube.com.", Theme.Muted);
        ShowStatus();
        refresh.Tick += (_, _) => ShowStatus();
        refresh.Start();
        layout.Controls.Add(status);
        layout.Controls.Add(DoneButton());
        Controls.Add(layout);
    }

    /// <summary>Where a browser is installed, from the path Windows registers for it.</summary>
    static string? Installed(string program)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = root.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\App Paths\{program}");
            if (key?.GetValue(null) is string path && File.Exists(path.Trim('"')))
            {
                return path.Trim('"');
            }
        }
        return null;
    }

    FlowLayoutPanel Row() => new() { AutoSize = true, WrapContents = false, Margin = this.Pad(0, 12, 0, 0) };

    void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, $"Another program is using the clipboard. Type this instead: {text}",
                "Music extension", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    void Start(ProcessStartInfo start)
    {
        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Win32Exception e)
        {
            MessageBox.Show(this, $"That didn't open: {e.Message}", "Music extension", MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refresh.Dispose();
        }
        base.Dispose(disposing);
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

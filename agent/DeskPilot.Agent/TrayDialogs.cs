#if WINDOWS
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DeskPilot.Agent;

/// <summary>The PC app's settings: how DeskPilot updates itself, and whether it starts with Windows.</summary>
sealed class SettingsDialog : Form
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
    {
        Text = "Settings";
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Font(10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        // The space around the content is the layout's own: a window that sizes itself to fit ignores its padding.
        var layout = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = this.Pad(24, 20, 24, 20),
        };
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

        var done = new PillButton("Done", primary: true) { DialogResult = DialogResult.OK, Margin = this.Pad(0, 24, 0, 0) };
        AcceptButton = done;
        CancelButton = done;
        layout.Controls.Add(done);
        Controls.Add(layout);
    }

    Label Heading(string text, int top) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Accent,
        Font = Theme.Font(8.5f, FontStyle.Bold),
        Margin = this.Pad(0, top, 0, 8),
    };

    Label Note(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(this.Px(440), 0),
        ForeColor = Theme.Muted,
        Margin = this.Pad(0, 8, 0, 0),
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(this);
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

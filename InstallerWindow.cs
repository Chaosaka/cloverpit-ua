using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class InstallerWindow : Form
{
    private static readonly Color Surface = Color.FromArgb(23, 21, 20);
    private static readonly Color Raised = Color.FromArgb(37, 33, 29);
    private static readonly Color Border = Color.FromArgb(86, 72, 53);
    private static readonly Color Brass = Color.FromArgb(238, 179, 76);
    private static readonly Color Ivory = Color.FromArgb(243, 236, 219);
    private static readonly Color Muted = Color.FromArgb(192, 180, 162);
    private readonly Panel content;
    private readonly TextBox path;
    private readonly Label status;
    private readonly CheckBox fanArt;
    private readonly Button install;
    private readonly Button browse;
    private readonly Func<string, bool, string> apply;
    private bool busy;

    internal InstallerWindow(string suggestedPath, Func<string, bool, string> apply)
    {
        this.apply = apply;
        Text = "CloverPit · Українська локалізація";
        BackColor = Surface;
        ForeColor = Ivory;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(632, 430);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ShowIcon = false;

        var banner = new Banner { Bounds = new Rectangle(0, 0, 632, 112) };
        var title = NewLabel("CloverPit", 106, 16, 490, 58, Brass,
            new Font("Bahnschrift SemiCondensed", 29, FontStyle.Bold));
        var subtitle = NewLabel("Українська локалізація · Chaosaka", 110, 73, 478, 24, Ivory, Font);
        title.BackColor = Color.Transparent;
        subtitle.BackColor = Color.Transparent;
        banner.Controls.AddRange(new Control[] { title, subtitle });

        content = new Panel { Bounds = new Rectangle(0, 112, 632, 318) };
        var pathLabel = NewLabel("Папка гри", 28, 25, 560, 27, Ivory, new Font(Font, FontStyle.Bold));
        var field = new Panel { Bounds = new Rectangle(28, 56, 462, 43), BackColor = Raised };
        field.Paint += delegate(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(Border)) e.Graphics.DrawRectangle(pen, 0, 0, field.Width - 1, field.Height - 1);
        };
        path = new TextBox {
            Text = suggestedPath, BackColor = Raised, ForeColor = Ivory, BorderStyle = BorderStyle.None,
            Bounds = new Rectangle(12, 11, 434, 26), AccessibleName = "Папка гри"
        };
        field.Controls.Add(path);
        browse = MakeButton("Огляд…", new Rectangle(502, 56, 102, 43), false);
        browse.Click += PickFolder;
        fanArt = new CheckBox {
            Text = "Додаткове оформлення кімнати", Bounds = new Rectangle(28, 111, 570, 30),
            ForeColor = Ivory, Font = new Font(Font, FontStyle.Bold)
        };
        var fanArtDetails = NewLabel("Chaos, «Відчай», «Вечірній борг» і табличка «Хрещатик».",
            47, 142, 557, 24, Muted, Font);
        status = NewLabel("Вкажіть папку з CloverPit.exe. Перед встановленням закрийте гру.",
            28, 179, 570, 60, Muted, Font);
        install = MakeButton("Встановити українську", new Rectangle(351, 246, 253, 44), true);
        install.Click += Install;
        path.TextChanged += delegate { install.Enabled = !busy && path.Text.Trim().Length > 0; };
        install.Enabled = path.Text.Trim().Length > 0;
        content.Controls.AddRange(new Control[] { pathLabel, field, browse, fanArt, fanArtDetails, status, install });
        Controls.AddRange(new Control[] { banner, content });
        AcceptButton = install;
        ActiveControl = path;
    }

    private void PickFolder(object sender, EventArgs args)
    {
        using (var dialog = new FolderBrowserDialog {
            Description = "Виберіть папку з CloverPit.exe", SelectedPath = path.Text, ShowNewFolderButton = false
        })
        {
            if (dialog.ShowDialog(this) == DialogResult.OK)
                path.Text = dialog.SelectedPath;
        }
    }

    private async void Install(object sender, EventArgs args)
    {
        string folder = path.Text;
        bool includeFanArt = fanArt.Checked;
        SetBusy(true);
        try
        {
            await Task.Run(() => apply(folder, includeFanArt));
            ShowComplete(includeFanArt);
        }
        catch (Exception error)
        {
            status.Text = error.Message;
            status.ForeColor = Color.FromArgb(255, 160, 121);
        }
        finally
        {
            SetBusy(false);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy)
            e.Cancel = true;
        base.OnFormClosing(e);
    }

    private void SetBusy(bool value)
    {
        busy = value;
        UseWaitCursor = value;
        browse.Enabled = !value;
        fanArt.Enabled = !value;
        path.ReadOnly = value;
        install.Enabled = !value && path.Text.Trim().Length > 0;
        if (value)
        {
            status.ForeColor = Muted;
            status.Text = "Перевіряємо файли та встановлюємо переклад…";
        }
    }

    internal void ShowComplete(bool includeFanArt = false)
    {
        foreach (Control control in content.Controls)
            control.Visible = false;
        var done = NewLabel("Готово", 28, 23, 540, 56, Brass,
            new Font("Bahnschrift SemiCondensed", 27, FontStyle.Bold));
        string instructions = "Запустіть CloverPit у Steam і виберіть «Українська» в налаштуваннях мови.";
        if (includeFanArt)
            instructions += "\n\nДодаткове оформлення з’явиться після вибору української.";
        var next = NewLabel(instructions, 30, 91, 550, 125, Ivory, Font);
        var close = MakeButton("Закрити", new Rectangle(427, 246, 177, 44), true);
        close.Click += delegate { Close(); };
        content.Controls.AddRange(new Control[] { done, next, close });
        AcceptButton = close;
        CancelButton = close;
        ActiveControl = close;
    }

    private static Label NewLabel(string text, int x, int y, int width, int height, Color color, Font font)
    {
        return new Label { Text = text, ForeColor = color, Font = font, Bounds = new Rectangle(x, y, width, height) };
    }

    private Button MakeButton(string text, Rectangle bounds, bool primary)
    {
        var button = new Button {
            Text = text, Bounds = bounds, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            BackColor = primary ? Brass : Raised, ForeColor = primary ? Surface : Ivory,
            Font = new Font(Font, primary ? FontStyle.Bold : FontStyle.Regular)
        };
        button.FlatAppearance.BorderColor = primary ? Brass : Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(251, 201, 110) : Color.FromArgb(53, 45, 36);
        return button;
    }

    private sealed class Banner : Panel
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var gradient = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(46, 38, 28), Color.FromArgb(27, 22, 20), 0f))
                e.Graphics.FillRectangle(gradient, ClientRectangle);
            using (var texture = new Pen(Color.FromArgb(24, 230, 168, 89)))
                for (int x = 472; x < Width + Height; x += 11)
                    e.Graphics.DrawLine(texture, x, 0, x - Height, Height);
            using (var brass = new SolidBrush(Brass))
            {
                e.Graphics.FillRectangle(brass, 0, Height - 2, Width, 2);
                e.Graphics.FillPolygon(brass, new[] { new Point(61, 22), new Point(91, 53),
                    new Point(61, 84), new Point(31, 53) });
            }
            using (var ink = new SolidBrush(Surface))
            {
                e.Graphics.FillRectangle(ink, 53, 41, 16, 24);
                e.Graphics.FillRectangle(ink, 49, 45, 24, 16);
                e.Graphics.FillRectangle(ink, 60, 61, 3, 10);
            }
        }
    }
}

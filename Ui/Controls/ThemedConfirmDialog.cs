using System.Drawing;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

/// <summary>Small themed confirmation dialog matching the active light/dark palette.</summary>
internal sealed class ThemedConfirmDialog : Form
{
    private ThemedConfirmDialog(
        Control owner,
        string title,
        string message,
        string confirmText,
        string cancelText)
    {
        var p = Theme.Current;

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = title;
        BackColor = p.WindowBg;
        ForeColor = p.TextPrimary;
        Font = Theme.Regular(9.5f);

        int S(int px) => Theme.S(owner, px);

        int dlgW = S(400);
        int pad = S(20);
        int contentW = dlgW - pad * 2;

        var lblTitle = new Label
        {
            Text = title,
            Font = Theme.Bold(11f),
            ForeColor = p.TextPrimary,
            BackColor = p.WindowBg,
            Bounds = new Rectangle(pad, pad, contentW, S(24))
        };

        var msgFont = Theme.Font(9.25f);
        var measured = TextRenderer.MeasureText(
            message,
            msgFont,
            new Size(contentW, int.MaxValue),
            TextFormatFlags.WordBreak);

        int msgH = Math.Max(S(36), measured.Height + S(4));
        var lblMessage = new Label
        {
            Text = message,
            Font = msgFont,
            ForeColor = p.TextSecondary,
            BackColor = p.WindowBg,
            Bounds = new Rectangle(pad, lblTitle.Bottom + S(8), contentW, msgH)
        };

        int btnH = S(36);
        int btnGap = S(10);
        int btnW = (contentW - btnGap) / 2;
        int btnY = lblMessage.Bottom + S(18);

        var btnCancel = new SecondaryButton
        {
            Text = cancelText,
            Tone = SecondaryTone.Neutral,
            Bounds = new Rectangle(pad, btnY, btnW, btnH)
        };
        btnCancel.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        var btnConfirm = new PrimaryButton
        {
            Text = confirmText,
            ShowSunIcon = false,
            Bounds = new Rectangle(pad + btnW + btnGap, btnY, btnW, btnH)
        };
        btnConfirm.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };

        Controls.AddRange([lblTitle, lblMessage, btnCancel, btnConfirm]);
        ClientSize = new Size(dlgW, btnConfirm.Bottom + pad);

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                DialogResult = DialogResult.OK;
                Close();
                e.Handled = true;
            }
        };

        HandleCreated += (_, _) => Theme.ApplyWindowChrome(Handle, p.IsDark);
    }

    public static bool Show(
        Control owner,
        string title,
        string message,
        string confirmText,
        string cancelText)
    {
        using var dlg = new ThemedConfirmDialog(owner, title, message, confirmText, cancelText);
        return dlg.ShowDialog(owner.FindForm()) == DialogResult.OK;
    }
}

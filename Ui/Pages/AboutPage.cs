using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;
using AutoCamBrightness.Ui.Controls;

namespace AutoCamBrightness.Ui.Pages;

internal sealed class AboutPage : UserControl
{
    private readonly NoFocusScrollPanel _scrollHost;
    private readonly Panel _content;
    private readonly RoundedCard _heroCard;
    private readonly AboutLogoBox _logo;
    private readonly Label _lblName;
    private readonly Label _lblMeta;

    private readonly RoundedCard _infoCard;
    private readonly IosSettingRow _rowModel;
    private readonly IosSettingRow _rowNoBg;
    private readonly IosSettingRow _rowHotkey;
    private readonly IosSettingRow _rowFolder;

    private readonly RoundedCard _legalCard;
    private readonly IosSettingRow _rowVersion;
    private readonly IosSettingRow _rowLicense;

    public AboutPage()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer,
            true);

        _scrollHost = new NoFocusScrollPanel
        {
            Dock = DockStyle.Fill
        };
        _content = new Panel();
        _scrollHost.Resize += (_, _) => LayoutContent();

        _heroCard = new RoundedCard();
        _logo = new AboutLogoBox();
        _lblName = new Label { Text = "AutoCamBrightness" };
        _lblMeta = new Label();
        _heroCard.Controls.AddRange([_logo, _lblName, _lblMeta]);

        _infoCard = new RoundedCard { DrawRowSeparators = true };
        _rowModel = new IosSettingRow();
        _rowNoBg = new IosSettingRow();
        _rowHotkey = new IosSettingRow { ValueText = "Ctrl + Alt + B", AccentValue = true };
        _rowFolder = new IosSettingRow { ValueText = @"%LOCALAPPDATA%\AutoCamBrightness" };
        _infoCard.Controls.AddRange([_rowModel, _rowNoBg, _rowHotkey, _rowFolder]);

        _legalCard = new RoundedCard { DrawRowSeparators = true };
        _rowVersion = new IosSettingRow { ValueText = GetDisplayVersion() };
        _rowLicense = new IosSettingRow();
        _legalCard.Controls.AddRange([_rowVersion, _rowLicense]);

        _content.Controls.AddRange([_heroCard, _infoCard, _legalCard]);
        _scrollHost.Controls.Add(_content);
        Controls.Add(_scrollHost);

        ApplyTheme();
        ApplyLocalization();
    }

    public void Relayout() => LayoutContent();

    public void ResetScroll() => _scrollHost.ResetScroll(_content);

    public static string GetDisplayVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver is null) return "1.0";
        return ver.Build > 0 ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : $"{ver.Major}.{ver.Minor}";
    }

    public void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.WindowBg;
        _scrollHost.BackColor = p.WindowBg;
        _content.BackColor = p.WindowBg;
        Theme.ApplyScrollTheme(_scrollHost, p.IsDark);

        _lblName.Font = Theme.Bold(13.5f);
        _lblName.ForeColor = p.TextPrimary;
        _lblName.BackColor = p.CardBg;

        _lblMeta.Font = Theme.Font(9.5f);
        _lblMeta.ForeColor = p.TextSecondary;
        _lblMeta.BackColor = p.CardBg;

        LayoutContent();
        Invalidate(true);
    }

    public void ApplyLocalization()
    {
        _lblMeta.Text = I18n.T(
            "Webcam-based smart screen brightness · .NET 10 WinForms",
            "Webcam tabanlı akıllı parlaklık aracı · .NET 10 WinForms");

        _rowModel.Title = I18n.T("Execution model", "Çalışma modeli");
        _rowModel.ValueText = I18n.T("Scheduled tasks measure", "Ölçümü zamanlanmış görevler yapar");

        _rowNoBg.Title = I18n.T("Background process", "Arka plan süreci");
        _rowNoBg.ValueText = I18n.T("Only while open or by the clock", "Yalnız pencere açıkken veya saatin yanında");

        _rowHotkey.Title = I18n.T("Instant measurement hotkey", "Anlık ölçüm kısayolu");
        _rowFolder.Title = I18n.T("Configuration folder", "Yapılandırma klasörü");
        _rowFolder.Subtitle = AppConfig.DataDirectory;

        _rowVersion.Title = I18n.T("Version", "Sürüm");
        _rowLicense.Title = I18n.T("License", "Lisans");
        _rowLicense.ValueText = I18n.T("MIT Open Source", "MIT Açık Kaynak");

        LayoutContent();
    }

    private void LayoutContent()
    {
        int S(int px) => Theme.S(this, px);

        int availW = _scrollHost.ClientSize.Width;
        int padH = S(24);
        int padTop = S(18);
        int padBot = S(24);
        (int left, int contentW) = Theme.GetCenteredPageBounds(this, availW, padH, minWidth: 320, maxWidth: 1100);
        int y = padTop;

        int logoS = S(56);
        int nameH = Math.Max(S(28), _lblName.PreferredHeight + S(4));
        int metaH = Math.Max(S(22), _lblMeta.PreferredHeight + S(4));
        int heroH = Math.Max(S(96), S(40) + nameH + metaH);
        _heroCard.Bounds = new Rectangle(left, y, contentW, heroH);
        _logo.Bounds = new Rectangle(S(20), (heroH - logoS) / 2, logoS, logoS);

        int textTop = (heroH - (nameH + metaH + S(2))) / 2;
        int textX = _logo.Right + S(16);
        int textW = Math.Max(S(120), contentW - textX - S(20));
        _lblName.Bounds = new Rectangle(textX, textTop, textW, nameH);
        _lblMeta.Bounds = new Rectangle(textX, textTop + nameH + S(2), textW, metaH);
        y += heroH + S(16);

        IosSettingRow[] infoRows = [_rowModel, _rowNoBg, _rowHotkey, _rowFolder];
        int iy = 1;
        foreach (var r in infoRows)
        {
            r.UpdateRecommendedHeight();
            r.Bounds = new Rectangle(1, iy, contentW - 2, r.Height);
            iy += r.Height;
        }
        _infoCard.Bounds = new Rectangle(left, y, contentW, iy + 1);
        y = _infoCard.Bottom + S(16);

        _rowVersion.UpdateRecommendedHeight();
        _rowLicense.UpdateRecommendedHeight();
        _rowVersion.Bounds = new Rectangle(1, 1, contentW - 2, _rowVersion.Height);
        _rowLicense.Bounds = new Rectangle(1, 1 + _rowVersion.Height, contentW - 2, _rowLicense.Height);
        _legalCard.Bounds = new Rectangle(left, y, contentW, 2 + _rowVersion.Height + _rowLicense.Height);

        _scrollHost.UpdateContentLayout(_content, _legalCard.Bottom + padBot);
    }

    private sealed class AboutLogoBox : Control
    {
        public AboutLogoBox()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var bg = new SolidBrush(Theme.Current.CardBg);
            e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = Theme.Current;

            var rect = new RectangleF(0f, 0f, Width - 1f, Height - 1f);
            using var path = GraphicsExtensions.CreateRoundedRect(rect, Theme.Sf(this, 15f));
            using (var grad = new LinearGradientBrush(rect, p.AboutLogoStart, p.AboutLogoEnd, LinearGradientMode.ForwardDiagonal))
            {
                g.FillPath(grad, path);
            }

            float pad = Theme.Sf(this, 13f);
            var sunBox = new RectangleF(pad, pad, Width - pad * 2f - 1f, Height - pad * 2f - 1f);
            GraphicsExtensions.DrawSunGlyph(g, sunBox, p.AccentText, Theme.Sf(this, 2.2f), filledCenter: false);
        }
    }
}

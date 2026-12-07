using System.Drawing;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

/// <summary>AutoScroll panel that hosts a single inner content panel and never auto-scrolls on child focus.</summary>
internal sealed class NoFocusScrollPanel : Panel
{
    public NoFocusScrollPanel()
    {
        AutoScroll = true;
    }

    protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;

    public void UpdateContentLayout(Panel content, int totalHeight)
    {
        int w = Math.Max(1, ClientSize.Width);
        int h = Math.Max(ClientSize.Height, totalHeight);
        AutoScrollMinSize = new Size(0, totalHeight);
        content.Bounds = new Rectangle(0, AutoScrollPosition.Y, w, h);
    }

    public void ResetScroll(Panel content)
    {
        AutoScrollPosition = Point.Empty;
        content.Location = Point.Empty;
    }
}

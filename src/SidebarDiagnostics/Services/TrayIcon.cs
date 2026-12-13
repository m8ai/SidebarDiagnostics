using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SidebarDiagnostics.Services;

public sealed partial class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _visibilityItem;

    public TrayIcon(Action openSettings, Action switchEdge, Action toggleVisibility, Action exit)
    {
        _visibilityItem = new ToolStripMenuItem("Ausblenden", null, (_, _) => toggleVisibility());

        _menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()) { RoundedEdges = false },
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(0xF2, 0xF3, 0xF5),
        };
        _menu.Items.Add(new ToolStripMenuItem("Einstellungen …", null, (_, _) => openSettings()) { Font = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Bold) });
        _menu.Items.Add(new ToolStripMenuItem("Seite wechseln", null, (_, _) => switchEdge()));
        _menu.Items.Add(_visibilityItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Beenden", null, (_, _) => exit()));

        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Sidebar Diagnostics",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                toggleVisibility();
            }
        };
    }

    public void SetSidebarVisible(bool visible) => _visibilityItem.Text = visible ? "Ausblenden" : "Einblenden";

    public void ShowMenuAtCursor()
    {
        _menu.Show(Cursor.Position);
        // Without this the menu would not close when clicking elsewhere.
        SetForegroundWindow(_menu.Handle);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }

    private static Icon LoadIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
        if (resource is null)
        {
            return SystemIcons.Application;
        }

        using var stream = resource.Stream;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hWnd);

    private sealed class DarkColors : ProfessionalColorTable
    {
        private static readonly Color Background = Color.FromArgb(0x20, 0x22, 0x28);
        private static readonly Color Hover = Color.FromArgb(0x33, 0x36, 0x3F);
        private static readonly Color Border = Color.FromArgb(0x3A, 0x3D, 0x46);

        public override Color ToolStripDropDownBackground => Background;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color ImageMarginGradientBegin => Background;
        public override Color ImageMarginGradientMiddle => Background;
        public override Color ImageMarginGradientEnd => Background;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Background;
    }
}

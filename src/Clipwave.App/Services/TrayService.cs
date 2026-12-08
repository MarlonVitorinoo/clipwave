using System.Drawing;
using Forms = System.Windows.Forms;

namespace Clipwave.App.Services;

/// <summary>Tray icon with the four actions that matter while the app is in the background.</summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _bufferItem;

    public TrayService(CaptureCoordinator capture, Action open, Action exit)
    {
        _bufferItem = new Forms.ToolStripMenuItem("Buffer", null, (_, _) => capture.ToggleBuffer())
        {
            Checked = capture.IsBufferRunning
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Clipwave", null, (_, _) => open());
        menu.Items.Add("Salvar clipe", null, (_, _) => _ = capture.SaveClipAsync());
        menu.Items.Add(_bufferItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon
        {
            // Placeholder system icon: the app has no .ico asset yet.
            Icon = SystemIcons.Application,
            Text = "Clipwave",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => open();

        capture.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CaptureCoordinator.IsBufferRunning))
            {
                _bufferItem.Checked = capture.IsBufferRunning;
            }
        };
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}

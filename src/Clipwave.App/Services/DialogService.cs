using System.Diagnostics;
using System.IO;
using System.Windows;
using Clipwave.App.Views;
using Microsoft.Win32;

namespace Clipwave.App.Services;

/// <summary>Thin adapter over Win32 dialogs and the shell, so view models stay testable.</summary>
public sealed class DialogService
{
    public void Alert(string message, string title = "Clipwave") =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string message, string title = "Clipwave", bool danger = false)
    {
        var dialog = new PromptDialog(title, message, danger: danger, confirmLabel: danger ? "Sim, continuar" : "Confirmar")
        {
            Owner = Application.Current?.MainWindow
        };
        return dialog.ShowDialog() == true;
    }

    public string? Prompt(string message, string title, string? initial = null)
    {
        var dialog = new PromptDialog(title, message, initial) { Owner = Application.Current?.MainWindow };
        return dialog.ShowDialog() == true ? dialog.Input : null;
    }

    public string? PickFolder(string title = "Escolher pasta")
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? PickSaveFile(string title, string fileName, string filter, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = fileName,
            Filter = filter,
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = initialDirectory ?? ""
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickOpenFile(string title, string filter, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = initialDirectory ?? ""
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public bool CopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch
        {
            // the clipboard can be locked by another process; callers report the failure
            return false;
        }
    }

    public void RevealFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    public void RevealFile(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    public void OpenFile(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
}

using System.Diagnostics;
using System.IO;
using System.Windows;
using Clipwave.Core.Storage;

namespace Clipwave.App.Services;

/// <summary>
/// One folder-change flow shared by Ajustes, the sidebar card and onboarding:
/// pick → validate → optionally move → save → offer a restart. The app can only
/// point the clip library at the new folder after a restart.
/// </summary>
public sealed class StorageWorkflow
{
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly IStorageRelocationService _storage;

    public StorageWorkflow(DialogService dialogs, NotificationService notifications, IStorageRelocationService storage)
    {
        _dialogs = dialogs;
        _notifications = notifications;
        _storage = storage;
    }

    public string CurrentDirectory => _storage.ClipsDirectory;

    public bool HasClips =>
        Directory.Exists(_storage.ClipsDirectory) &&
        Directory.EnumerateFiles(_storage.ClipsDirectory, "*", SearchOption.AllDirectories).Any();

    public async Task<bool> PickAndApplyAsync(bool? moveExisting = null, string title = "Escolher pasta dos clipes")
    {
        var picked = _dialogs.PickFolder(title);
        return picked is not null && await ApplyAsync(picked, moveExisting);
    }

    public async Task<bool> ApplyAsync(string targetDir, bool? moveExisting = null, bool promptRestart = true)
    {
        var validation = _storage.ValidateTarget(targetDir);
        if (!validation.IsValid)
        {
            _dialogs.Alert(validation.Error ?? "Pasta inválida.", "Pasta dos clipes");
            return false;
        }

        if (StorageRelocationService.IsSamePath(validation.FullPath, _storage.ClipsDirectory))
        {
            _notifications.Notify("Essa já é a pasta dos clipes.", ToastKind.Info);
            return false;
        }

        var move = moveExisting ??
                   (HasClips && _dialogs.Confirm(
                       $"Mover os clipes existentes para {validation.FullPath}? Nada é apagado da origem antes da cópia ser verificada.",
                       "Mover clipes"));

        try
        {
            _notifications.Notify(move ? "Movendo clipes para a nova pasta…" : "Atualizando a pasta dos clipes…", ToastKind.Info);
            await _storage.RelocateAsync(validation.FullPath, move);
            _notifications.Notify(
                move ? "Clipes movidos e pasta atualizada." : "Pasta dos clipes atualizada.",
                ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível mudar a pasta: {error.Message}", ToastKind.Error);
            return false;
        }

        if (promptRestart)
        {
            PromptRestart();
        }

        return true;
    }

    /// <summary>Offers the restart every storage/hotkey change needs. Returns true when restarting.</summary>
    public bool PromptRestart()
    {
        if (_dialogs.Confirm(
                "Reinicie o Clipwave para aplicar a nova pasta e os atalhos. Reiniciar agora?",
                "Reiniciar para aplicar"))
        {
            Restart();
            return true;
        }

        _notifications.Notify("Reinicie o Clipwave antes de salvar novos clipes.", ToastKind.Warning);
        return false;
    }

    public static void Restart()
    {
        var executable = Environment.ProcessPath;
        if (executable is not null)
        {
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
        }

        Application.Current?.Shutdown();
    }
}

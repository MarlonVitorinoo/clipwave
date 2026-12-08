using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;

namespace Clipwave.App.ViewModels;

/// <summary>
/// Render side of the editor: the optional composed draft preview (480p, ±3 s around the
/// playhead) and the export panel. Both share one <see cref="RenderService"/>, so only one
/// render runs at a time and a single cancel button stops whichever is active.
/// </summary>
public partial class EditorViewModel
{
    private enum RenderKind
    {
        None,
        Draft,
        Export
    }

    private RenderKind _renderKind;
    private CancellationTokenSource? _renderCts;
    private Stopwatch? _renderWatch;
    private string? _draftPath;

    // ---- export panel ----
    [ObservableProperty] private bool _isExportOpen;
    [ObservableProperty] private RenderPreset _selectedExportPreset = RenderPreset.FullHd60;
    [ObservableProperty] private int _exportCrf = 20;
    [ObservableProperty] private string _exportFileName = "";
    [ObservableProperty] private string _exportFolder = "";
    [ObservableProperty] private bool _openFolderWhenDone = true;
    [ObservableProperty] private bool _isExporting;
    [ObservableProperty] private double _exportPercent;
    [ObservableProperty] private string _exportStatus = "";
    [ObservableProperty] private string? _exportError;
    [ObservableProperty] private string? _exportDetail;
    [ObservableProperty] private string? _lastExportPath;

    // ---- draft preview ----
    [ObservableProperty] private bool _isDraftRendering;
    [ObservableProperty] private double _draftPercent;
    [ObservableProperty] private string _draftStatus = "";
    [ObservableProperty] private Uri? _draftPreviewUri;

    [ObservableProperty] private bool _isRendering;

    public IReadOnlyList<RenderPreset> ExportPresetOptions => ExportPlan.Options;

    public string ExportResolutionLabel => SelectedExportPreset is { } preset
        ? $"{preset.Width} × {preset.Height} · {preset.Fps} fps · {preset.VideoBitrateKbps / 1000} Mbps"
        : "";

    public bool HasExportError => !string.IsNullOrEmpty(ExportError);

    public bool HasExportDetail => !string.IsNullOrEmpty(ExportDetail);

    public bool HasDraftPreview => DraftPreviewUri is not null;

    public bool HasLastExport => LastExportPath is { } path && File.Exists(path);

    partial void OnExportErrorChanged(string? value) => OnPropertyChanged(nameof(HasExportError));

    partial void OnExportDetailChanged(string? value) => OnPropertyChanged(nameof(HasExportDetail));

    partial void OnDraftPreviewUriChanged(Uri? value) => OnPropertyChanged(nameof(HasDraftPreview));

    partial void OnLastExportPathChanged(string? value) => OnPropertyChanged(nameof(HasLastExport));

    partial void OnSelectedExportPresetChanged(RenderPreset value) => OnPropertyChanged(nameof(ExportResolutionLabel));

    partial void OnIsRenderingChanged(bool value)
    {
        ExportCommand.NotifyCanExecuteChanged();
        RenderDraftCommand.NotifyCanExecuteChanged();
        CancelRenderCommand.NotifyCanExecuteChanged();
    }

    private bool CanStartRender() => !IsRendering;

    private bool CanCancelRender() => IsRendering;

    // ===================== export =====================

    [RelayCommand]
    private void OpenExport()
    {
        ExportFileName = ExportPlan.FileName(ProjectName);
        ExportFolder = _paths.Clips;
        SelectedExportPreset = ExportPlan.ForProject(_project);
        ExportCrf = ExportPlan.ClampCrf(_project.Export.Crf);
        ExportError = null;
        ExportDetail = null;
        IsExportOpen = true;
    }

    [RelayCommand]
    private void CloseExport()
    {
        if (!IsExporting)
        {
            IsExportOpen = false;
        }
    }

    [RelayCommand]
    private void ChooseExportFolder()
    {
        var folder = _dialogs.PickFolder("Pasta de destino do export");
        if (folder is not null)
        {
            ExportFolder = folder;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartRender))]
    private async Task ExportAsync()
    {
        if (_project.Duration <= 0)
        {
            _notifications.Notify("Adicione itens à linha do tempo antes de exportar.", ToastKind.Warning);
            return;
        }

        string output;
        try
        {
            output = ExportPlan.OutputPath(ExportFolder, ExportFileName);
        }
        catch (Exception error)
        {
            ExportError = "Escolha uma pasta de destino válida.";
            ExportDetail = error.Message;
            return;
        }

        SyncProjectFields();
        ExportError = null;
        ExportDetail = null;
        var result = await RunRenderAsync(RenderKind.Export, new RenderJob
        {
            Project = _project,
            OutputPath = output,
            MediaBaseDirectory = _paths.Data,
            Preset = SelectedExportPreset.WithCrf(ExportPlan.ClampCrf(ExportCrf))
        });

        if (result is null)
        {
            return;
        }

        ExportPercent = 100;
        ExportStatus = $"Concluído · {result.Width}×{result.Height} · {RenderText.Short(result.Duration)}";
        LastExportPath = result.OutputPath;
        _notifications.Notify($"Exportado: {Path.GetFileName(result.OutputPath)}", ToastKind.Success);
        if (OpenFolderWhenDone)
        {
            _dialogs.RevealFolder(Path.GetDirectoryName(result.OutputPath)!);
        }
    }

    [RelayCommand]
    private void OpenExportFile()
    {
        if (LastExportPath is { } path && File.Exists(path))
        {
            _dialogs.OpenFile(path);
        }
        else
        {
            _notifications.Notify("O arquivo exportado não está mais no disco.", ToastKind.Warning);
        }
    }

    [RelayCommand]
    private void OpenExportFolder()
    {
        var folder = LastExportPath is { } path ? Path.GetDirectoryName(path) : ExportFolder;
        if (!string.IsNullOrWhiteSpace(folder))
        {
            _dialogs.RevealFolder(folder);
        }
    }

    [RelayCommand]
    private void CopyExportDetail()
    {
        if (ExportDetail is not { Length: > 0 } detail)
        {
            return;
        }

        _notifications.Notify(
            _dialogs.CopyText(detail) ? "Detalhe técnico copiado." : "Não foi possível copiar o detalhe.",
            ToastKind.Success);
    }

    // ===================== composed draft preview =====================

    [RelayCommand(CanExecute = nameof(CanStartRender))]
    private async Task RenderDraftAsync()
    {
        var plan = PreviewRenderPlan.Build(_project, PlayheadSeconds);
        if (plan is null)
        {
            _notifications.Notify("Adicione mídia à linha do tempo para gerar a prévia.", ToastKind.Warning);
            return;
        }

        var path = Path.Combine(Path.GetTempPath(), $"clipwave-preview-{Guid.NewGuid():N}.mp4");
        var result = await RunRenderAsync(RenderKind.Draft, new RenderJob
        {
            Project = plan.Value.Project,
            OutputPath = path,
            MediaBaseDirectory = _paths.Data,
            Timeout = TimeSpan.FromMinutes(5)
        });

        if (result is null)
        {
            return;
        }

        var previous = _draftPath;
        _draftPath = path;
        DraftPreviewUri = new Uri(path);
        TryDeleteFile(previous);
    }

    [RelayCommand]
    private void CloseDraftPreview()
    {
        var path = _draftPath;
        _draftPath = null;
        DraftPreviewUri = null;
        DraftStatus = "";
        TryDeleteFile(path);
    }

    [RelayCommand(CanExecute = nameof(CanCancelRender))]
    private void CancelRender() => _renderCts?.Cancel();

    // ===================== shared render plumbing =====================

    private async Task<RenderResult?> RunRenderAsync(RenderKind kind, RenderJob job)
    {
        if (IsRendering)
        {
            return null;
        }

        _renderKind = kind;
        _renderCts = new CancellationTokenSource();
        _renderWatch = Stopwatch.StartNew();
        IsRendering = true;
        if (kind == RenderKind.Export)
        {
            IsExporting = true;
            ExportPercent = 0;
            ExportStatus = "Preparando o render…";
        }
        else
        {
            IsDraftRendering = true;
            DraftPercent = 0;
            DraftStatus = "Preparando o rascunho…";
        }

        try
        {
            return await _render.RenderAsync(job, _renderCts.Token);
        }
        catch (OperationCanceledException)
        {
            if (kind == RenderKind.Export)
            {
                ExportStatus = "Exportação cancelada.";
            }
            else
            {
                DraftStatus = "Prévia cancelada.";
            }

            return null;
        }
        catch (Exception error)
        {
            if (kind == RenderKind.Export)
            {
                ExportStatus = "";
                ExportError = FriendlyRenderError(error);
                ExportDetail = RenderErrorDetail(error);
            }
            else
            {
                DraftStatus = "Não foi possível gerar a prévia.";
                _notifications.Notify($"Prévia indisponível: {FriendlyRenderError(error)}", ToastKind.Error);
            }

            return null;
        }
        finally
        {
            _renderCts.Dispose();
            _renderCts = null;
            _renderWatch = null;
            _renderKind = RenderKind.None;
            IsRendering = false;
            if (kind == RenderKind.Export)
            {
                IsExporting = false;
            }
            else
            {
                IsDraftRendering = false;
            }
        }
    }

    /// <summary>RenderService raises progress on the awaiting thread; marshal to the UI once.</summary>
    private void OnRenderProgress(RenderProgress progress)
    {
        UiThread.Run(() =>
        {
            var elapsed = _renderWatch?.Elapsed ?? TimeSpan.Zero;
            var line = RenderText.Line(progress, elapsed);
            switch (_renderKind)
            {
                case RenderKind.Export:
                    ExportPercent = progress.Percent;
                    ExportStatus = line;
                    break;
                case RenderKind.Draft:
                    DraftPercent = progress.Percent;
                    DraftStatus = line;
                    break;
            }
        });
    }

    private static string FriendlyRenderError(Exception error) => error switch
    {
        RenderException => "Não foi possível concluir o render. Confira o espaço em disco e se a mídia do projeto ainda existe.",
        ProjectValidationException => "O projeto tem itens inválidos que impedem o render. Corrija a linha do tempo e tente de novo.",
        InvalidOperationException => error.Message,
        _ => "Algo falhou durante o render. Tente de novo."
    };

    private static string RenderErrorDetail(Exception error) => error switch
    {
        RenderException render => render.Message + (render.LogPath is { } log ? $"\n\nLog: {log}" : ""),
        _ => error.ToString()
    };

    private static void TryDeleteFile(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch
        {
            // still locked by the MediaElement: the OS temp folder cleans it later
        }
    }
}

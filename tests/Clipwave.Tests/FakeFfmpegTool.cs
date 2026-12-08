using Clipwave.Core.Capture;

namespace Clipwave.Tests;

/// <summary>Configurable stand-in for ffmpeg: tests set only the calls they care about.</summary>
internal sealed class FakeFfmpegTool : IFfmpegTool
{
    public Func<string, string, TimeSpan, Task>? OnThumbnail { get; init; }
    public Func<string, Task<FfmpegProbeInfo>>? OnProbe { get; init; }

    public string FfmpegPath => "fake-ffmpeg";

    public bool IsAvailable => true;

    public Task<FfmpegProbeInfo> ProbeAsync(string input, CancellationToken cancellationToken = default) =>
        OnProbe?.Invoke(input) ?? Task.FromResult(new FfmpegProbeInfo(TimeSpan.FromSeconds(10), 1920, 1080, "h264", true));

    public Task ThumbnailAsync(string input, string output, TimeSpan at, CancellationToken cancellationToken = default) =>
        OnThumbnail?.Invoke(input, output, at) ?? Task.CompletedTask;

    public Task TrimAsync(string input, string output, TimeSpan start, TimeSpan duration, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task TrimPreciseAsync(string input, string output, TimeSpan start, TimeSpan duration, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ChangeSpeedAsync(string input, string output, double speed, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SetVolumeAsync(string input, string output, double volumeDb, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task MuteAudioAsync(string input, string output, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ExportMp4Async(string input, string output, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ExtractTailAsync(string input, string output, TimeSpan window, TimeSpan endOffset = default, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RemuxToMp4Async(string input, string output, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ConcatAsync(IReadOnlyList<string> inputs, string output, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

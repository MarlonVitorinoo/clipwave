using Clipwave.Core.Capture;
using Xunit;

namespace Clipwave.Tests;

public class HighlightDetectorTests
{
    private static HighlightDetector Create(int sensitivity = 6, TimeSpan? cooldown = null) =>
        new(new HighlightOptions
        {
            Sensitivity = sensitivity,
            Cooldown = cooldown ?? TimeSpan.FromSeconds(20),
            Floor = 0.08,
            Sustain = TimeSpan.FromMilliseconds(300)
        });

    private static DateTime T => new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Silence_does_not_trigger()
    {
        var detector = Create();
        var hits = new List<HighlightDetected>();
        detector.Detected += hits.Add;

        for (var i = 0; i < 200; i++)
        {
            detector.AddSample(0.001, T.AddMilliseconds(i * 50));
        }

        Assert.Empty(hits);
    }

    [Fact]
    public void Sustained_peak_triggers_with_the_start_of_the_peak()
    {
        var detector = Create();
        var hits = new List<HighlightDetected>();
        detector.Detected += hits.Add;

        for (var i = 0; i < 200; i++)
        {
            detector.AddSample(0.02, T.AddMilliseconds(i * 50));
        }

        var peakStart = T.AddMilliseconds(200 * 50);
        for (var i = 0; i < 20; i++)
        {
            detector.AddSample(0.5, peakStart.AddMilliseconds(i * 50));
        }

        var hit = Assert.Single(hits);
        Assert.Equal(peakStart, hit.Start);
        Assert.True(hit.Score > 1, $"score should express how far above the threshold the peak was, got {hit.Score}");
    }

    [Fact]
    public void Short_blip_does_not_trigger()
    {
        var detector = Create();
        var hits = new List<HighlightDetected>();
        detector.Detected += hits.Add;

        detector.AddSample(0.9, T);
        detector.AddSample(0.9, T.AddMilliseconds(100));
        detector.AddSample(0.02, T.AddMilliseconds(150));

        Assert.Empty(hits);
    }

    [Fact]
    public void Cooldown_suppresses_back_to_back_highlights()
    {
        var detector = Create(cooldown: TimeSpan.FromSeconds(5));
        var hits = new List<HighlightDetected>();
        detector.Detected += hits.Add;

        Feed(detector, 0.5, T, TimeSpan.FromMilliseconds(500));
        Assert.Single(hits);

        Feed(detector, 0.01, T.AddSeconds(1), TimeSpan.FromSeconds(1));
        Feed(detector, 0.5, T.AddSeconds(2), TimeSpan.FromMilliseconds(500));
        Assert.Single(hits);

        Feed(detector, 0.01, T.AddSeconds(4), TimeSpan.FromSeconds(4));
        Feed(detector, 0.5, T.AddSeconds(8), TimeSpan.FromMilliseconds(500));
        Assert.Equal(2, hits.Count);
    }

    [Fact]
    public void Sensitivity_changes_the_threshold()
    {
        var low = Create(sensitivity: 1);
        var high = Create(sensitivity: 10);
        var lowHits = new List<HighlightDetected>();
        var highHits = new List<HighlightDetected>();
        low.Detected += lowHits.Add;
        high.Detected += highHits.Add;

        foreach (var detector in new[] { low, high })
        {
            for (var i = 0; i < 100; i++)
            {
                detector.AddSample(0.05, T.AddMilliseconds(i * 50));
            }
        }

        Feed(low, 0.15, T.AddSeconds(6), TimeSpan.FromSeconds(1));
        Feed(high, 0.15, T.AddSeconds(6), TimeSpan.FromSeconds(1));

        Assert.Empty(lowHits);
        Assert.Single(highHits);
    }

    [Fact]
    public void Baseline_is_not_poisoned_by_a_spike()
    {
        var detector = Create(cooldown: TimeSpan.Zero);
        for (var i = 0; i < 600; i++)
        {
            detector.AddSample(0.05, T.AddMilliseconds(i * 50));
        }

        Feed(detector, 0.9, T.AddSeconds(30), TimeSpan.FromSeconds(3));

        Assert.InRange(detector.Baseline, 0.04, 0.06);

        var hits = new List<HighlightDetected>();
        detector.Detected += hits.Add;
        Feed(detector, 0.2, T.AddSeconds(40), TimeSpan.FromSeconds(1));
        Assert.NotEmpty(hits);
    }

    [Fact]
    public void AddSample_is_safe_when_audio_callbacks_overlap()
    {
        var detector = Create();

        // AudioMonitor emits from a thread-pool timer: two callbacks can overlap, which used
        // to enumerate the baseline queue while another thread modified it.
        Parallel.For(0, 8, thread =>
        {
            for (var i = 0; i < 3000; i++)
            {
                detector.AddSample((i % 100) / 100.0, T.AddMilliseconds(i * 50 + thread));
            }
        });

        Assert.InRange(detector.Baseline, 0, 1);
    }

    private static void Feed(HighlightDetector detector, double rms, DateTime start, TimeSpan duration)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += TimeSpan.FromMilliseconds(50))
        {
            detector.AddSample(rms, start + elapsed);
        }
    }
}

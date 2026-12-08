namespace Clipwave.Core.Capture;

/// <summary>One normalized RMS audio measurement (0..1) with its wall-clock time.</summary>
public sealed record AudioLevelSample(double Rms, DateTime Timestamp);

/// <summary>A detected audio highlight. <see cref="Start"/> is the beginning of the sustained peak, not its end.</summary>
public sealed record HighlightDetected(double Score, string Reason, DateTime Start);

public sealed class HighlightOptions
{
    /// <summary>1 (few clips) .. 10 (very eager). Lowers the multiplier over the baseline.</summary>
    public int Sensitivity { get; init; } = 6;

    /// <summary>Absolute RMS floor: quiet audio never triggers, even with a near-zero baseline.</summary>
    public double Floor { get; init; } = 0.08;

    /// <summary>How long the level must stay above the threshold before it counts as a highlight.</summary>
    public TimeSpan Sustain { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Minimum time between two highlights.</summary>
    public TimeSpan Cooldown { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Window used for the moving baseline.</summary>
    public TimeSpan BaselineWindow { get; init; } = TimeSpan.FromSeconds(60);
}

/// <summary>
/// Pure highlight logic: a moving median baseline (robust against spikes), a
/// sensitivity-scaled threshold, sustain time and cooldown. No audio dependency,
/// so it is fully testable with plain numbers.
/// </summary>
public sealed class HighlightDetector
{
    private readonly HighlightOptions _options;
    private readonly Queue<AudioLevelSample> _baselineSamples = new();
    private readonly object _gate = new();
    private DateTime? _peakStart;
    private double _peakRms;
    private DateTime? _lastDetection;

    /// <summary>At 20 samples/s this is ~0.5 s of audio before the baseline is trusted.</summary>
    private const int MinimumBaselineSamples = 10;

    public HighlightDetector(HighlightOptions? options = null) => _options = options ?? new HighlightOptions();

    public event Action<HighlightDetected>? Detected;

    /// <summary>Median RMS of the baseline window. The median ignores short spikes by design.</summary>
    public double Baseline
    {
        get
        {
            lock (_gate)
            {
                return BaselineLocked();
            }
        }
    }

    private double BaselineLocked()
    {
        // With fewer samples the "median" is just the latest values, so a single loud
        // sample would raise its own threshold. Trust the baseline only after ~0.5 s.
        if (_baselineSamples.Count < MinimumBaselineSamples)
        {
            return 0;
        }

        var sorted = _baselineSamples.Select(sample => sample.Rms).OrderBy(rms => rms).ToArray();
        // Lower median: biases the threshold down, so spikes never win by rounding.
        return sorted[(sorted.Length - 1) / 2];
    }

    /// <summary>Sensitivity scales how far above the baseline a peak must be; the floor always wins.</summary>
    public double Threshold => Math.Max(_options.Floor, Baseline * Multiplier(_options.Sensitivity));

    public void AddSample(double rms, DateTime timestamp)
    {
        HighlightDetected? detection;
        lock (_gate)
        {
            rms = Math.Clamp(rms, 0, 1);
            while (_baselineSamples.Count > 0 && _baselineSamples.Peek().Timestamp < timestamp - _options.BaselineWindow)
            {
                _baselineSamples.Dequeue();
            }

            // Baseline is the past only: the sample being judged must not raise its own threshold.
            var threshold = Threshold;
            detection = Evaluate(rms, timestamp, threshold);
            _baselineSamples.Enqueue(new AudioLevelSample(rms, timestamp));
        }

        if (detection is not null)
        {
            Detected?.Invoke(detection);
        }
    }

    private HighlightDetected? Evaluate(double rms, DateTime timestamp, double threshold)
    {
        if (rms < threshold)
        {
            _peakStart = null;
            _peakRms = 0;
            return null;
        }

        _peakStart ??= timestamp;
        _peakRms = Math.Max(_peakRms, rms);

        if (timestamp - _peakStart.Value < _options.Sustain)
        {
            return null;
        }

        if (_lastDetection is { } last && timestamp - last < _options.Cooldown)
        {
            // Keep the peak anchored after the cooldown, not seconds before it.
            _peakStart = timestamp;
            _peakRms = rms;
            return null;
        }

        var start = _peakStart.Value;
        var score = _peakRms / Math.Max(threshold, 1e-6);
        var reason = $"pico de áudio {_peakRms:0.00} vs limiar {threshold:0.00} (baseline {Baseline:0.00})";
        _lastDetection = timestamp;
        _peakStart = null;
        _peakRms = 0;
        return new HighlightDetected(score, reason, start);
    }

    /// <summary>Sensitivity 1..10 maps to a 4.0..1.75 multiplier over the baseline.</summary>
    private static double Multiplier(int sensitivity) => 4.0 - (Math.Clamp(sensitivity, 1, 10) - 1) * 0.25;
}

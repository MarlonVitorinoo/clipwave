using NAudio.Wave;

namespace Clipwave.Core.Capture;

public interface IAudioMonitor : IDisposable
{
    /// <summary>Emitted roughly every 50 ms while running.</summary>
    event Action<AudioLevelSample>? LevelSampled;

    bool IsRunning { get; }

    void Start();
    void Stop();
}

/// <summary>
/// Measures the system output level with WASAPI loopback (NAudio). It only
/// measures - the actual audio track is written by the capture engine - so
/// both can share the same render device in shared mode.
/// </summary>
public sealed class AudioMonitor : IAudioMonitor
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(50);

    private readonly object _gate = new();
    private WasapiLoopbackCapture? _capture;
    private Timer? _timer;
    private double _sumSquares;
    private long _sampleCount;

    public event Action<AudioLevelSample>? LevelSampled;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _capture is not null;
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_capture is not null)
            {
                return;
            }

            var capture = new WasapiLoopbackCapture();
            try
            {
                capture.DataAvailable += OnDataAvailable;
                capture.StartRecording();
            }
            catch
            {
                // No device / device busy: release the WASAPI resources before reporting.
                capture.DataAvailable -= OnDataAvailable;
                capture.Dispose();
                throw;
            }

            _capture = capture;
            _timer = new Timer(_ => Emit(), null, Window, Window);
        }
    }

    public void Stop()
    {
        WasapiLoopbackCapture? capture;
        Timer? timer;
        lock (_gate)
        {
            capture = _capture;
            timer = _timer;
            _capture = null;
            _timer = null;
            _sumSquares = 0;
            _sampleCount = 0;
        }

        timer?.Dispose();
        if (capture is null)
        {
            return;
        }

        capture.DataAvailable -= OnDataAvailable;
        try
        {
            capture.StopRecording();
        }
        catch
        {
            // device may have vanished; disposal below is what matters
        }

        capture.Dispose();
    }

    public void Dispose() => Stop();

    private void OnDataAvailable(object? sender, WaveInEventArgs args)
    {
        if (sender is not WasapiLoopbackCapture capture)
        {
            return;
        }

        var (sum, count) = Measure(args.Buffer, args.BytesRecorded, capture.WaveFormat);
        lock (_gate)
        {
            _sumSquares += sum;
            _sampleCount += count;
        }
    }

    private void Emit()
    {
        double rms;
        lock (_gate)
        {
            rms = _sampleCount == 0 ? 0 : Math.Sqrt(_sumSquares / _sampleCount);
            _sumSquares = 0;
            _sampleCount = 0;
        }

        LevelSampled?.Invoke(new AudioLevelSample(Math.Clamp(rms, 0, 1), DateTime.Now));
    }

    /// <summary>Sum of squares plus sample count, honoring the stream's sample format.</summary>
    private static (double Sum, long Count) Measure(byte[] buffer, int bytes, WaveFormat format)
    {
        double sum = 0;
        long count = 0;

        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            for (var i = 0; i + 4 <= bytes; i += 4)
            {
                var value = BitConverter.ToSingle(buffer, i);
                sum += value * value;
                count++;
            }
        }
        else if (format.BitsPerSample == 16)
        {
            for (var i = 0; i + 2 <= bytes; i += 2)
            {
                var value = BitConverter.ToInt16(buffer, i) / 32768.0;
                sum += value * value;
                count++;
            }
        }
        else if (format.BitsPerSample == 32)
        {
            for (var i = 0; i + 4 <= bytes; i += 4)
            {
                var value = BitConverter.ToInt32(buffer, i) / 2147483648.0;
                sum += value * value;
                count++;
            }
        }
        else
        {
            // Unknown format: fall back to byte magnitude so the meter still moves.
            for (var i = 0; i < bytes; i++)
            {
                var value = (buffer[i] - 128) / 128.0;
                sum += value * value;
                count++;
            }
        }

        return (sum, count);
    }
}

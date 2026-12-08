using System.Globalization;
using System.Windows.Data;
using Clipwave.Core.Models;

namespace Clipwave.App.Converters;

/// <summary>Seconds to m:ss (h:mm:ss over an hour); placeholder when unknown.</summary>
public sealed class DurationConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not double seconds || seconds <= 0)
        {
            return "--:--";
        }

        var span = TimeSpan.FromSeconds(seconds);
        return span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"m\:ss");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Bytes to a short human label (same scale as HomeViewModel.FormatSize).</summary>
public sealed class FileSizeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is long bytes
            ? bytes switch
            {
                >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
                >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
                >= 1L << 10 => $"{bytes / 1024.0:0} KB",
                _ => $"{bytes} B"
            }
            : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Clip trigger enum to the short PT-BR badge used on cards.</summary>
public sealed class TriggerLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            ClipTrigger.AutoEvent => "Evento",
            ClipTrigger.AutoAudio or ClipTrigger.AutoScene => "Auto",
            ClipTrigger.Manual => "Manual",
            _ => ""
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

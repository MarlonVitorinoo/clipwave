using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;

namespace Clipwave.App.ViewModels;

/// <summary>One effect of the selected item: friendly label, enable toggle and its parameters.</summary>
public sealed partial class EffectViewModel : ObservableObject
{
    private readonly Func<EffectViewModel, string, string?, string?> _apply;

    public EffectViewModel(EffectInstance model, Func<EffectViewModel, string, string?, string?> apply)
    {
        Model = model;
        _apply = apply;
        var descriptor = EffectCatalog.Find(model.TypeId);
        Label = descriptor?.Label ?? model.TypeId;
        Description = descriptor?.Description ?? "";
        foreach (var parameter in descriptor?.Parameters ?? Array.Empty<EffectParameterDescriptor>())
        {
            Parameters.Add(new EffectParameterViewModel(
                this,
                parameter,
                model.Parameters.TryGetValue(parameter.Name, out var value) ? value : null));
        }
    }

    public EffectInstance Model { get; }

    public string Label { get; }

    public string Description { get; }

    public ObservableCollection<EffectParameterViewModel> Parameters { get; } = new();

    public bool HasParameters => Parameters.Count > 0;

    public bool IsEnabled
    {
        get => Model.Enabled;
        set
        {
            if (Model.Enabled == value)
            {
                return;
            }

            Model.Enabled = value;
            OnPropertyChanged();
            _apply(this, "", null);
        }
    }

    internal string? Apply(string name, string? raw) => _apply(this, name, raw);

    /// <summary>Re-reads the model after a clamp (fade caps against the item duration).</summary>
    internal void RefreshParameters()
    {
        foreach (var parameter in Parameters)
        {
            parameter.RefreshFromModel();
        }
    }
}

/// <summary>A slider (numbers) or hex field + swatches (colours) for one effect parameter.</summary>
public sealed partial class EffectParameterViewModel : ObservableObject
{
    private static readonly string[] Colors = { "#00FF00", "#0000FF", "#FF00FF", "#FFFFFF", "#000000", "#FF0000" };

    private readonly EffectViewModel _owner;
    private readonly EffectParameterDescriptor _descriptor;
    private bool _syncing;
    private double _max;

    public EffectParameterViewModel(EffectViewModel owner, EffectParameterDescriptor descriptor, string? raw)
    {
        _owner = owner;
        _descriptor = descriptor;
        _max = descriptor.Max;

        var normalized = EffectCatalog.Normalize(descriptor, raw);
        _textValue = normalized;
        if (IsNumber && double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            _numberValue = number;
        }
    }

    public string Name => _descriptor.Name;

    public string Label => _descriptor.Label;

    public string Unit => _descriptor.Unit;

    public bool IsColor => _descriptor.Kind == EffectParameterKind.Color;

    public bool IsNumber => !IsColor;

    public double Minimum => _descriptor.Min;

    public double Maximum => _max;

    public IReadOnlyList<string> ColorPalette => Colors;

    [ObservableProperty] private double _numberValue;
    [ObservableProperty] private string _textValue = "";

    partial void OnNumberValueChanged(double value)
    {
        if (_syncing)
        {
            return;
        }

        Push(value.ToString("0.######", CultureInfo.InvariantCulture));
    }

    [RelayCommand]
    private void CommitText() => Push(TextValue);

    [RelayCommand]
    private void SetColor(string? hex)
    {
        if (hex is not null)
        {
            Push(hex);
        }
    }

    /// <summary>Caps a fade parameter to the selected item's duration.</summary>
    internal void LimitTo(double seconds)
    {
        _max = Math.Clamp(seconds, _descriptor.Min, _descriptor.Max);
        OnPropertyChanged(nameof(Maximum));
        if (NumberValue > _max)
        {
            NumberValue = _max;
        }
    }

    internal void RefreshFromModel()
    {
        var raw = _owner.Model.Parameters.TryGetValue(Name, out var value) ? value : null;
        var normalized = EffectCatalog.Normalize(_descriptor, raw);
        _syncing = true;
        TextValue = normalized;
        if (IsNumber && double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            NumberValue = number;
        }

        _syncing = false;
    }

    private void Push(string? raw)
    {
        var normalized = _owner.Apply(Name, raw);
        if (normalized is null)
        {
            return;
        }

        _syncing = true;
        TextValue = normalized;
        if (IsNumber && double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            NumberValue = number;
        }

        _syncing = false;
    }
}

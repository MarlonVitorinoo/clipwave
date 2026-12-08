using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Clipwave.App.ViewModels;

namespace Clipwave.App.Views;

public partial class OnboardingView : UserControl
{
    private OnboardingViewModel? _viewModel;

    public OnboardingView()
    {
        InitializeComponent();
        DataContextChanged += (_, args) => Attach(args.NewValue as OnboardingViewModel);
        Loaded += (_, _) => Attach(DataContext as OnboardingViewModel);
    }

    private void Attach(OnboardingViewModel? viewModel)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = viewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(OnboardingViewModel.Step))
        {
            AnimateStep();
        }
    }

    /// <summary>160 ms fade + 8 px slide on step change, skipped when Windows asks for less motion.</summary>
    private void AnimateStep()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        StepHost.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });

        if (StepHost.RenderTransform is TranslateTransform slide)
        {
            slide.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }
    }
}

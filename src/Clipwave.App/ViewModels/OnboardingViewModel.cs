using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;

namespace Clipwave.App.ViewModels;

public partial class OnboardingViewModel : ObservableObject
{
    private readonly HomeViewModel _home;
    private readonly NavigationService _navigation;

    public OnboardingViewModel(HomeViewModel home, NavigationService navigation)
    {
        _home = home;
        _navigation = navigation;
    }

    public int StepCount => 3;

    public bool IsFirstStep => Step == 0;

    public bool IsLastStep => Step == StepCount - 1;

    public string StepLabel => $"Passo {Step + 1} de {StepCount}";

    public string NextLabel => IsLastStep ? "Concluir" : "Próximo";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackCommand))]
    private int _step;

    partial void OnStepChanged(int value)
    {
        OnPropertyChanged(nameof(IsFirstStep));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(StepLabel));
        OnPropertyChanged(nameof(NextLabel));
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => Step--;

    private bool CanGoBack() => Step > 0;

    [RelayCommand]
    private void Next()
    {
        if (IsLastStep)
        {
            Finish();
        }
        else
        {
            Step++;
        }
    }

    [RelayCommand]
    private void Finish()
    {
        Step = 0;
        _navigation.Navigate(_home);
    }
}

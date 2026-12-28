using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class StartupPage : ContentPage
{
    private readonly StartupViewModel _viewModel;

    public StartupPage(StartupViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    // "async void" is acceptable here: it is a UI lifecycle override, not a normal method.
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.StartCommand.ExecuteAsync(null);
    }
}

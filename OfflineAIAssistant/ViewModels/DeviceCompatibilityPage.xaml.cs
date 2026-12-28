using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class DeviceCompatibilityPage : ContentPage
{
    private readonly DeviceCompatibilityViewModel _viewModel;

    public DeviceCompatibilityPage(DeviceCompatibilityViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    // "async void" is acceptable here: it is a UI lifecycle override, not a normal method.
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }
}
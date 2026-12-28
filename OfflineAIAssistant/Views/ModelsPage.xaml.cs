using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class ModelsPage : ContentPage
{
    private readonly ModelsViewModel _viewModel;

    public ModelsPage(ModelsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }
}

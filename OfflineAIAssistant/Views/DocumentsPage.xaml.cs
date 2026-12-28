using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class DocumentsPage : ContentPage
{
    private readonly DocumentsViewModel _viewModel;

    public DocumentsPage(DocumentsViewModel viewModel)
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

    // The Android back button closes the details panel first, instead of leaving the app.
    protected override bool OnBackButtonPressed()
    {
        if (_viewModel.HasDetails)
        {
            _viewModel.CloseDetailsCommand.Execute(null);
            return true;
        }

        return base.OnBackButtonPressed();
    }
}

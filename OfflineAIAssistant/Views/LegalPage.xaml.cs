using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class LegalPage : ContentPage
{
    public LegalPage(LegalViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

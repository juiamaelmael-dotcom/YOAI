using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class SetupWizardPage : ContentPage
{
    public SetupWizardPage(SetupWizardViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

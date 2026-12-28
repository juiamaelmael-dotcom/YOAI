using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class SettingsPage : ContentPage
{
    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
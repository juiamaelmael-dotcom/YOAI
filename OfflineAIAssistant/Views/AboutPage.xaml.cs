using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class AboutPage : ContentPage
{
    public AboutPage(AboutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
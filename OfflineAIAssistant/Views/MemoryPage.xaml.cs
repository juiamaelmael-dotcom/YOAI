using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class MemoryPage : ContentPage
{
    private readonly MemoryViewModel _viewModel;

    public MemoryPage(MemoryViewModel viewModel)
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

    private async void OnMemoryEnabledToggled(object? sender, ToggledEventArgs e)
    {
        if (_viewModel.MemoryEnabled != e.Value)
        {
            await _viewModel.SetMemoryEnabledAsync(e.Value);
        }
    }

    private async void OnMemoryItemToggled(object? sender, ToggledEventArgs e)
    {
        if (sender is Switch { BindingContext: MemoryItemViewModel item } && item.IsEnabled != e.Value)
        {
            await item.SetEnabledAsync(e.Value);
        }
    }
}

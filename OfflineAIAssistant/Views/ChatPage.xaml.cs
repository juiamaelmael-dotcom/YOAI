using OfflineAIAssistant.ViewModels;

namespace OfflineAIAssistant.Views;

public partial class ChatPage : ContentPage
{
    private readonly ChatViewModel _viewModel;

    public ChatPage(ChatViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        _viewModel.ScrollToEndRequested += OnScrollToEndRequested;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.AttachAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Detach();
    }

    // The Android back button closes the history drawer first, instead of leaving the app.
    protected override bool OnBackButtonPressed()
    {
        if (_viewModel.IsHistoryOpen)
        {
            _viewModel.CloseHistoryCommand.Execute(null);
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private void OnScrollToEndRequested(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            var count = _viewModel.Messages.Count;
            if (count > 0)
            {
                MessagesView.ScrollTo(count - 1, position: ScrollToPosition.End, animate: false);
            }
        });
}

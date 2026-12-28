namespace OfflineAIAssistant.Services.Navigation;

public interface INavigationService
{
Task GoToAsync(string route);
}

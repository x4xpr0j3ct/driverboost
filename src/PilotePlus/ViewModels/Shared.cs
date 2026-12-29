using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PilotePlus.Services;

namespace PilotePlus.ViewModels;

/// <summary>Une page du menu de gauche.</summary>
public abstract partial class PageViewModel(string titleKey, string icon) : ObservableObject
{
    public string TitleKey { get; } = titleKey;
    public string Title => Loc.T(TitleKey);
    public string Icon { get; } = icon;

    [ObservableProperty] public partial bool IsSelected { get; set; }

    public virtual Task ActivateAsync() => Task.CompletedTask;
    public virtual void Deactivate() { }
    /// <summary>Appelé quand la langue change, pour les textes composés en code.</summary>
    public virtual void OnLanguageChanged() => OnPropertyChanged(string.Empty);
}

/// <summary>Message affiché par-dessus la fenêtre.</summary>
public sealed partial class DialogViewModel : ObservableObject
{
    private TaskCompletionSource<bool>? _answer;

    [ObservableProperty] public partial bool IsOpen { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string Accept { get; set; } = "";
    [ObservableProperty] public partial bool HasCancel { get; set; }

    public Task<bool> AskAsync(string title, string message, string accept) => ShowAsync(title, message, accept, true);
    /// <summary>Sans réponse dans le délai, la réponse est non.</summary>
    public async Task<bool> AskAsync(string title, string message, string accept, TimeSpan delay)
    {
        var answer = ShowAsync(title, message, accept, true);
        if (await Task.WhenAny(answer, Task.Delay(delay)) != answer) Close("no");
        return await answer;
    }

    public Task TellAsync(string title, string message) => ShowAsync(title, message, Loc.T("btn.ok"), false);

    private Task<bool> ShowAsync(string title, string message, string accept, bool cancel)
    {
        _answer?.TrySetResult(false);
        (Title, Message, Accept, HasCancel) = (title, message, accept, cancel);
        _answer = new TaskCompletionSource<bool>();
        IsOpen = true;
        return _answer.Task;
    }

    [RelayCommand]
    private void Close(string accepted)
    {
        IsOpen = false;
        _answer?.TrySetResult(accepted == "yes");
    }
}

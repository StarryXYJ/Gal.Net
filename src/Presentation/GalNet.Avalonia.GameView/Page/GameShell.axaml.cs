using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GalNet.Avalonia.GameView.Composition;
using GalNet.Avalonia.GameView.Presentation;
using GalNet.Avalonia.GameView.Navigation;
using GalNet.Avalonia.GameView.Services;
using GalNet.Avalonia.GameView.ViewModels;
using Serilog;

namespace GalNet.Avalonia.GameView.Page;

/// <summary>Reusable page host. Editors and players inject different services but reuse this layout.</summary>
public partial class GameShell : UserControl, IDisposable
{
    private static readonly TimeSpan PageTransitionDuration = TimeSpan.FromMilliseconds(180);

    private readonly GameShellViewModel _viewModel;
    private readonly IPageViewFactory _views;
    private readonly IGameScreenshotService _screenshots;
    private readonly IGameSessionService _session;
    private readonly IGameNavigationService _navigation;
    private readonly GameNavigationTransitionCoordinator _transitions;
    private readonly SemaphoreSlim _transitionGate = new(1, 1);
    private GamePresentationState? _gameplay;
    private readonly Action _showTitle;
    private readonly Func<string, Task> _applicationAction;
    private bool _hadActiveRun;
    private bool _returningToTitle;
    private GamePresentationState? _modalGame;
    private bool _resumeAuto;
    /// <summary>Optional player confirmation policy; embedded previews may keep direct navigation.</summary>
    public Func<Task<bool>>? ConfirmReturnToTitleAsync { get; set; }

    /// <summary>Blocks player actions and suspends automated playback for a host-owned modal.</summary>
    public void SetConfirmationOpen(bool open, bool restorePlayback = true)
    {
        if (open)
        {
            _modalGame = _gameplay;
            _resumeAuto = _modalGame?.IsAutoMode == true;
            if (_modalGame is not null)
            {
                _modalGame.IsInteractionBlocked = true;
                _modalGame.CancelPlayback();
            }
        }
        else if (_modalGame is { } game)
        {
            _modalGame = null;
            game.IsInteractionBlocked = false;
            if (restorePlayback && _resumeAuto && ReferenceEquals(game, _gameplay) && _session.IsPlaying)
                game.ToggleAutoCommand.Execute(null);
            _resumeAuto = false;
        }
    }
    private bool _disposed;
    private byte[]? _savePreview;
    private readonly GalNet.Avalonia.GameView.Input.PlayerInputRouter? _inputRouter;
    private readonly GalNet.Avalonia.GameView.Input.TouchInputRecognizer? _touchInput;
    private readonly GalNet.Avalonia.GameView.Input.PlayerInputSettings? _inputSettings;
    private readonly GalNet.Avalonia.GameView.Input.PageBackInputListener _pageBackInput;

    public GameShell(
        GameShellViewModel viewModel,
        IPageViewFactory views,
        IGameScreenshotService screenshots,
        IGameSessionService session,
        IGameNavigationService navigation,
        GameNavigationTransitionCoordinator transitions,
        IPlayerSettingsService settings,
        Action showTitle,
        Func<string, Task> applicationAction)
    {
        _showTitle = showTitle;
        _applicationAction = applicationAction;
        _viewModel = viewModel;
        _views = views;
        _screenshots = screenshots;
        _session = session;
        if (session is ISavePreviewSource previewSource) previewSource.CaptureSavePreview = CaptureSavePreview;
        _navigation = navigation;
        _transitions = transitions;
        _inputSettings = settings.Input;
        InitializeComponent();
        DataContext = viewModel;
        session.PropertyChanged += OnSessionPropertyChanged;
        _transitions.Attach(ShowPageAsync);
        ShowCurrentPage();
        _pageBackInput = new(this, () => _viewModel.CurrentViewModel as BackNavigablePageViewModel,
            () => _inputSettings?.IsCapturing == true);
        if (settings.Input is { } input)
        {
            _inputRouter = new(this, input, () => GetGameplay(_viewModel.CurrentViewModel), session, GoBack, _applicationAction, () => PageHost.Content as Control);
            _touchInput = new(this, input, () => GetGameplay(_viewModel.CurrentViewModel) is { IsChoiceVisible: false, IsSkipConfirmationOpen: false, IsHistoryOpen: false }, _inputRouter.DispatchAsync);
        }
    }

    private static GamePresentationState? GetGameplay(PageViewModelBase? page) => (page as IGameplayPage)?.State;

    /// <summary>Routes gamepad input to a host-owned modal until it closes.</summary>
    public void SetNavigationScope(Control? scope, Action? cancel = null) => _inputRouter?.SetNavigationScope(scope, cancel);

    private void GoBack()
    {
        if (GetGameplay(_viewModel.CurrentViewModel) is { IsHistoryOpen: true } game)
        {
            game.CloseHistoryCommand.Execute(null);
            return;
        }
        if (_viewModel.CurrentViewModel is BackNavigablePageViewModel page)
        {
            if (page.BackCommand.CanExecute(null)) page.BackCommand.Execute(null);
        }
        else _navigation.GoBack();
    }

    public void Dispose()
    {
        _disposed = true;
        SetConfirmationOpen(false, restorePlayback: false);
        ConfirmReturnToTitleAsync = null;
        if (_session is ISavePreviewSource previewSource) previewSource.CaptureSavePreview = null;
        _pageBackInput.Dispose();
        _inputRouter?.Dispose();
        _touchInput?.Dispose();
        _transitions.Detach();
        _session.PropertyChanged -= OnSessionPropertyChanged;
        if (_gameplay is not null)
        {
            _gameplay.PropertyChanged -= OnGameplayInputChanged;
            _gameplay.CancelPlayback();
            _gameplay.CancelSkipCommand.Execute(null);
            _gameplay.ScreenshotRequested -= OnScreenshotRequested;
            _gameplay.ReturnToTitleRequested -= OnReturnToTitleRequested;
        }
        GC.SuppressFinalize(this);
    }

    private void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName != nameof(IGameSessionService.IsPlaying)) return;
        if (_session.IsPlaying)
        {
            _hadActiveRun = true;
            return;
        }

        if (!_hadActiveRun || _returningToTitle) return;
        _hadActiveRun = false;
        Dispatcher.UIThread.Post(async () =>
        {
            // Do not rewrite history if a new run has already started or the host navigated
            // away while the old run was stopping.
            if (_session.IsPlaying || GetGameplay(_viewModel.CurrentViewModel) is null) return;
            try
            {
                await _session.StopAsync();
                if (!_session.IsPlaying && GetGameplay(_viewModel.CurrentViewModel) is not null)
                    _showTitle();
            }
            catch (Exception error) { Log.Logger.Error(error, "Unable to stop completed game"); }
        });
    }

    private void ShowCurrentPage()
    {
        var viewModel = _viewModel.CurrentViewModel;
        TrackGameplay(viewModel);
        PageHost.PageTransition = null;
        PageHost.Content = viewModel is not null ? _views.Create(viewModel) : null;
    }

    private async Task ShowPageAsync(PageViewModelBase? viewModel, NavigationTransition transition)
    {
        await _transitionGate.WaitAsync();
        try
        {
            await SetTransitionContentAsync(
                () =>
                {
                    TrackGameplay(viewModel);
                    return viewModel is not null ? _views.Create(viewModel) : null;
                },
                transition == NavigationTransition.CrossFade);
        }
        finally { _transitionGate.Release(); }
    }

    private async Task SetTransitionContentAsync(
        Func<object?> contentFactory,
        bool animate,
        CancellationToken cancellationToken = default)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<TransitionCompletedEventArgs>? handler = null;
        object? targetContent = null;
        var shouldWaitForTransition = false;

        await OnUiAsync(() =>
        {
            if (_disposed)
            {
                completed.TrySetCanceled(cancellationToken);
                return;
            }

            if (PageHost.Content is GamePage page && _viewModel.CurrentViewModel is IGameSavePreviewPage destination)
                _savePreview = destination.RequiresSavePreview ? TryCaptureScene(page) : null;
            targetContent = contentFactory();
            if (ReferenceEquals(PageHost.Content, targetContent))
            {
                // A repeated reset (for example OnPause while already on the title)
                // must not detach the page from its own current presenter.
                completed.TrySetResult();
                return;
            }
            if (targetContent is Visual targetVisual &&
                targetVisual.GetVisualParent() is ContentPresenter previousPresenter)
            {
                // TransitionCompleted is raised before Avalonia has necessarily removed the
                // outgoing presenter. A scoped page control can therefore still have a stale
                // parent when it is reused for the next run.
                previousPresenter.Content = null;
            }

            shouldWaitForTransition = animate &&
                                      (PageHost.Content is not null || targetContent is not null) &&
                                      !ReferenceEquals(PageHost.Content, targetContent);

            PageHost.ApplyTemplate();
            var presenterCount = PageHost.GetVisualDescendants().OfType<ContentPresenter>().Count();

            Log.Logger.Debug("Page transition prepared: from={From}, to={To}, animate={Animate}",
                PageHost.Content?.GetType().Name ?? "null",
                targetContent?.GetType().Name ?? "null",
                shouldWaitForTransition);
            Log.Logger.Debug("Page transition host state: attached={Attached}, template={Template}, presenters={Presenters}",
                PageHost.IsAttachedToVisualTree(), PageHost.Template is not null, presenterCount);

            if (!shouldWaitForTransition)
            {
                PageHost.PageTransition = null;
                PageHost.Content = targetContent;
                completed.TrySetResult();
                return;
            }

            handler = (_, _) =>
            {
                Log.Logger.Debug("Page crossfade completed: active={Active}",
                    targetContent?.GetType().Name ?? "null");
                // Avalonia raises TransitionCompleted before it removes the old presenter.
                // Complete on the next UI turn so a scoped view can be reused safely.
                Dispatcher.UIThread.Post(() => completed.TrySetResult());
            };
            PageHost.TransitionCompleted += handler;
            PageHost.PageTransition = new CrossFade(PageTransitionDuration);
            Log.Logger.Debug("Page crossfade started: from={From}, to={To}",
                PageHost.Content?.GetType().Name ?? "null",
                targetContent?.GetType().Name ?? "null");
            try { PageHost.Content = targetContent; }
            catch (Exception exception)
            {
                PageHost.TransitionCompleted -= handler;
                completed.TrySetException(exception);
            }
        });

        try
        {
            await completed.Task.WaitAsync(cancellationToken);
            Dispatcher.UIThread.Post(() => { if (!_disposed) _inputRouter?.RefreshNavigation(); }, DispatcherPriority.Loaded);
        }
        finally
        {
            if (handler is not null)
            {
                await OnUiAsync(() =>
                {
                    PageHost.TransitionCompleted -= handler;
                });
            }
        }
    }

    private static Task OnUiAsync(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(() =>
        {
            try { action(); completion.SetResult(); }
            catch (Exception exception) { completion.SetException(exception); }
        });
        return completion.Task;
    }

    private void TrackGameplay(PageViewModelBase? viewModel)
    {
        if (_inputSettings is not null) _inputSettings.SelectedDevice = null;
        _inputRouter?.ResetInput();
        _touchInput?.Reset();
        var gameplay = GetGameplay(viewModel);
        if (!ReferenceEquals(_gameplay, gameplay))
        {
            if (_gameplay is not null)
            {
                _gameplay.PropertyChanged -= OnGameplayInputChanged;
                _gameplay.CancelPlayback();
                _gameplay.CancelSkipCommand.Execute(null);
                _gameplay.ScreenshotRequested -= OnScreenshotRequested;
                _gameplay.ReturnToTitleRequested -= OnReturnToTitleRequested;
            }
            _gameplay = gameplay;
            SkipPrompt.DataContext = _gameplay;
            if (_gameplay is not null)
            {
                _gameplay.PropertyChanged += OnGameplayInputChanged;
                _gameplay.ScreenshotRequested += OnScreenshotRequested;
                _gameplay.ReturnToTitleRequested += OnReturnToTitleRequested;
            }
        }
    }

    private void OnGameplayInputChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GamePresentationState.IsChoiceVisible) or nameof(GamePresentationState.IsHistoryOpen) or
            nameof(GamePresentationState.IsSkipConfirmationOpen) or nameof(GamePresentationState.IsUiHidden))
            Dispatcher.UIThread.Post(() => { if (!_disposed) _inputRouter?.RefreshNavigation(); }, DispatcherPriority.Loaded);
    }

    private async void OnScreenshotRequested()
    {
        _gameplay?.CancelPlayback();
        var page = PageHost.Content as GamePage;
        if (page is null) return;
        var owner = TopLevel.GetTopLevel(this);
        await _screenshots.CaptureAsync(new GameScreenshotRequest(
            _session.GameTitle,
            owner,
            includeUi => CaptureScreenshotAsync(page, includeUi, null))
        {
            CapturePreviewPngAsync = includeUi => CaptureScreenshotAsync(page, includeUi, new PixelSize(720, 405)),
            SetNavigationScope = SetNavigationScope
        });
    }

    private async void OnReturnToTitleRequested()
    {
        if (_returningToTitle) return;
        _returningToTitle = true;
        try
        {
            if (ConfirmReturnToTitleAsync is { } confirm && !await confirm()) return;
            if (_disposed) return;
            await _session.StopAsync();
            if (GetGameplay(_viewModel.CurrentViewModel) is not null)
                _showTitle();
        }
        catch (Exception error) { Log.Logger.Error(error, "Unable to return to title"); }
        finally
        {
            _returningToTitle = false;
            if (!_disposed && !_session.IsPlaying)
                OnSessionPropertyChanged(_session, new(nameof(IGameSessionService.IsPlaying)));
        }
    }

    private byte[]? CaptureSavePreview() => PageHost.Content is GamePage page ? TryCaptureScene(page) : _savePreview;

    private static byte[]? TryCaptureScene(GamePage page)
    {
        try { return page.SceneHost.CapturePng(new PixelSize(480, 270)); }
        catch (Exception error) { Log.Logger.Warning(error, "Unable to capture save preview"); return null; }
    }

    private async Task<byte[]> CaptureScreenshotAsync(GamePage page, bool includeUi, PixelSize? maximumSize)
    {
        using var bitmap = page.SceneHost.CaptureControl(includeUi ? this : page.Scene, maximumSize);
        return await Task.Run(() =>
        {
            using var stream = new MemoryStream();
            bitmap.Save(stream);
            return stream.ToArray();
        });
    }
}

using System;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GenLauncherGO.Features.Settings.Installations;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using GenLauncherGO.Shared.Shell;

namespace GenLauncherGO.Features.Settings;

internal sealed class LauncherSettingsViewModel : ObservableObject
{
    private readonly string _logsDirectory;

    private readonly ILauncherPreferencesService _preferencesService;

    private readonly LauncherRuntimeContext _runtimeContext;

    private readonly ILauncherShellService _shellService;

    private readonly ILauncherStringLocalizer _stringLocalizer;

    private LauncherPreferences _preferences;

    public LauncherSettingsViewModel(
        ILauncherPreferencesService preferencesService,
        ILauncherShellService shellService,
        LauncherRuntimeContext runtimeContext,
        LauncherInstallationsViewModel installations,
        ILauncherStringLocalizer stringLocalizer)
    {
        _preferencesService = preferencesService ?? throw new ArgumentNullException(nameof(preferencesService));
        _shellService = shellService ?? throw new ArgumentNullException(nameof(shellService));
        ArgumentNullException.ThrowIfNull(runtimeContext);

        Installations = installations ?? throw new ArgumentNullException(nameof(installations));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _logsDirectory = runtimeContext.StoragePaths.LogsDirectory;
        _runtimeContext = runtimeContext;
        _preferences = _preferencesService.Current;

        CloseCommand = new RelayCommand(RequestClose);
        OpenGeneralsOnlineDiscordCommand =
            new RelayCommand(() => OpenUri(LauncherApplicationDefaults.GeneralsOnlineDiscordUrl));
        OpenLogsDirectoryCommand = new RelayCommand(OpenLogsDirectory);
        OpenGitHubRepositoryCommand =
            new RelayCommand(() => OpenUri(LauncherApplicationDefaults.GetLauncherRepositoryUrl()));
    }

    public LauncherInstallationsViewModel Installations { get; }

    public IRelayCommand CloseCommand { get; }

    public IRelayCommand OpenGeneralsOnlineDiscordCommand { get; }

    public IRelayCommand OpenLogsDirectoryCommand { get; }

    public IRelayCommand OpenGitHubRepositoryCommand { get; }

    public SupportedGame ActiveGame => _runtimeContext.CurrentlyManagedGame;

    public string ActiveGameName => GetGameName(ActiveGame);

    public string LauncherVersionLabel => _runtimeContext.LauncherVersionLabel;

    public string GameArguments
    {
        get => ActiveGamePreferences.GameArguments;
        set => TryUpdateGamePreferences(ActiveGamePreferences with { GameArguments = value ?? string.Empty });
    }

    public string WorldBuilderArguments
    {
        get => ActiveGamePreferences.WorldBuilderArguments;
        set => TryUpdateGamePreferences(ActiveGamePreferences with
        {
            WorldBuilderArguments = value ?? string.Empty
        });
    }

    public bool AutoDeleteOldVersions
    {
        get => _preferences.Shared.AutoDeleteOldVersions;
        set => TryUpdatePreferences(_preferences with
        {
            Shared = _preferences.Shared with { AutoDeleteOldVersions = value }
        });
    }

    public bool HideLauncherAfterGameStart
    {
        get => _preferences.Shared.HideLauncherAfterGameStart;
        set => TryUpdatePreferences(_preferences with
        {
            Shared = _preferences.Shared with { HideLauncherAfterGameStart = value }
        });
    }

    public bool EnableDiagnosticLogging
    {
        get => _preferences.Shared.EnableDiagnosticLogging;
        set => TryUpdatePreferences(_preferences with
        {
            Shared = _preferences.Shared with { EnableDiagnosticLogging = value }
        });
    }

    public bool UseEnglishLanguage
    {
        get => _preferences.Shared.UseEnglishLanguage;
        set
        {
            if (value == _preferences.Shared.UseEnglishLanguage)
            {
                return;
            }

            if (!TryUpdatePreferences(_preferences with
            {
                Shared = _preferences.Shared with { UseEnglishLanguage = value }
            }))
            {
                OnPropertyChanged(nameof(UseSystemLanguage));
                return;
            }

            OnPropertyChanged(nameof(UseSystemLanguage));
            LanguagePreferenceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool UseSystemLanguage
    {
        get => !_preferences.Shared.UseEnglishLanguage;
        set
        {
            if (value)
            {
                UseEnglishLanguage = false;
            }
        }
    }

    private LauncherGamePreferences ActiveGamePreferences =>
        _preferences.Games.Get(_runtimeContext.CurrentlyManagedGame);

    public event EventHandler? CloseRequested;

    /// <summary>
    ///     Occurs after a changed language preference has been persisted and requires a restart prompt.
    /// </summary>
    public event EventHandler? LanguagePreferenceChanged;

    /// <summary>
    ///     Occurs when a user-requested preference change could not be persisted and was not applied.
    /// </summary>
    public event EventHandler? PreferencesSaveFailed;

    /// <summary>
    ///     Refreshes cached and displayed game-management state after paths or the live session change.
    /// </summary>
    public void RefreshAfterGameManagementChange()
    {
        _preferences = _preferencesService.Current;
        OnPropertyChanged(nameof(ActiveGame));
        OnPropertyChanged(nameof(ActiveGameName));
        OnPropertyChanged(nameof(GameArguments));
        OnPropertyChanged(nameof(WorldBuilderArguments));
    }

    private bool TryUpdatePreferences(
        LauncherPreferences preferences,
        [CallerMemberName] string? propertyName = null)
    {
        if (preferences == _preferences)
        {
            return true;
        }

        if (!LauncherPreferencesUpdate.TryApply(_preferencesService, preferences))
        {
            OnPropertyChanged(propertyName);
            PreferencesSaveFailed?.Invoke(this, EventArgs.Empty);
            return false;
        }

        _preferences = _preferencesService.Current;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void TryUpdateGamePreferences(LauncherGamePreferences gamePreferences)
    {
        TryUpdatePreferences(_preferences with
        {
            Games = _preferences.Games.With(_runtimeContext.CurrentlyManagedGame, gamePreferences)
        });
    }

    private string GetGameName(SupportedGame game)
    {
        return _stringLocalizer[PerGame.ShortNameKey(game)];
    }

    private void RequestClose()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OpenUri(string uri)
    {
        _shellService.OpenUri(uri);
    }

    private void OpenLogsDirectory()
    {
        _shellService.OpenFolder(_logsDirectory, createIfMissing: true);
    }
}

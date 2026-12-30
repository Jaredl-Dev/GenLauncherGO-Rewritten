using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Images;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Features.Startup.Installations;
using GenLauncherGO.Features.Updating;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Launcher;

/// <summary>
///     Provides bindable state and model-facing operations for the main launcher window.
/// </summary>
internal sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly ILauncherContentCatalog _catalog;

    private readonly LauncherExecutableSelectionService _executableSelectionService;

    private readonly LauncherLaunchCoordinator _launchCoordinator;
    private readonly ILauncherPreferencesService _launcherPreferencesService;

    private readonly ILogger<MainWindowViewModel> _logger;

    private readonly IModificationImageFileService _modificationImageFileService;

    private readonly ModificationImageSourceFactory _modificationImageSourceFactory;

    private readonly ILogger<ModificationViewModel> _modificationViewModelLogger;

    private readonly LauncherPackageActivityService _packageActivityService;

    private readonly LauncherRuntimeContext _runtimeContext;

    private readonly ILauncherStringLocalizer _stringLocalizer;

    private readonly HashSet<ModificationViewModel> _trackedChildActivityTiles = [];
    private bool _mainControlsEnabled = true;
    private ExecutableOption? _selectedGameClientOption;

    private ExecutableOption? _selectedWorldBuilderOption;

    private bool _startupAddModPromptEvaluated;

    public MainWindowViewModel(
        ILauncherPreferencesService launcherPreferencesService,
        LauncherExecutableSelectionService executableSelectionService,
        ILauncherContentCatalog catalog,
        LauncherRuntimeContext runtimeContext,
        ILauncherStringLocalizer stringLocalizer,
        ModificationImageSourceFactory modificationImageSourceFactory,
        IModificationImageFileService modificationImageFileService,
        LauncherPackageActivityService packageActivityService,
        ILogger<ModificationViewModel> modificationViewModelLogger,
        LauncherLaunchCoordinator launchCoordinator,
        ILogger<MainWindowViewModel> logger)
    {
        _launcherPreferencesService = launcherPreferencesService ??
                                      throw new ArgumentNullException(nameof(launcherPreferencesService));
        _executableSelectionService = executableSelectionService ??
                                      throw new ArgumentNullException(nameof(executableSelectionService));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _runtimeContext = runtimeContext ?? throw new ArgumentNullException(nameof(runtimeContext));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _modificationImageSourceFactory = modificationImageSourceFactory ??
                                          throw new ArgumentNullException(nameof(modificationImageSourceFactory));
        _modificationImageFileService = modificationImageFileService ??
                                        throw new ArgumentNullException(nameof(modificationImageFileService));
        _packageActivityService = packageActivityService ??
                                  throw new ArgumentNullException(nameof(packageActivityService));
        _modificationViewModelLogger = modificationViewModelLogger ??
                                       throw new ArgumentNullException(nameof(modificationViewModelLogger));
        _launchCoordinator = launchCoordinator ?? throw new ArgumentNullException(nameof(launchCoordinator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        GameChoices =
        [
            new LauncherGameChoiceViewModel(SupportedGame.Generals, stringLocalizer, false),
            new LauncherGameChoiceViewModel(SupportedGame.ZeroHour, stringLocalizer, false)
        ];

        _launcherPreferencesService.PreferencesChanged += LauncherPreferencesService_PreferencesChanged;
        _launchCoordinator.PropertyChanged += LaunchCoordinator_PropertyChanged;
    }

    public ObservableCollection<ModificationViewModel> ModsListSource
    {
        get;
        private set => SetProperty(ref field, value);
    } = [];

    public ObservableCollection<ModificationViewModel> PatchesListSource
    {
        get;
        private set => SetProperty(ref field, value);
    } = [];

    public ObservableCollection<ModificationViewModel> AddonsListSource
    {
        get;
        private set => SetProperty(ref field, value);
    } = [];

    public IReadOnlyList<ModificationViewModel> SelectedModifications =>
        ModsListSource.Where(modification => modification.IsSelected).ToList();

    public IReadOnlyList<ModificationViewModel> SelectedPatches =>
        PatchesListSource.Where(modification => modification.IsSelected).ToList();

    public IReadOnlyList<ModificationViewModel> SelectedAddons =>
        AddonsListSource.Where(modification => modification.IsSelected).ToList();

    /// <summary>
    ///     Gets selected content in deployment order: optional modification, optional patch, then all add-ons.
    /// </summary>
    public IReadOnlyList<ModificationViewModel> SelectedContent =>
        SelectedModifications
            .Concat(SelectedPatches)
            .Concat(SelectedAddons)
            .ToList();

    public ObservableCollection<ExecutableOption> SupportedGameClients { get; } = [];

    public ObservableCollection<ExecutableOption> SupportedWorldBuilders { get; } = [];

    public ExecutableOption? SelectedGameClientOption
    {
        get => _selectedGameClientOption;
        set
        {
            if (SetProperty(ref _selectedGameClientOption, value))
            {
                if (value != null)
                {
                    UpdateActiveGamePreferences(preferences =>
                        preferences with { SelectedGameClient = value.ExecutablePath });
                }

                OnMainControlStateChanged();
            }
        }
    }

    public ExecutableOption? SelectedWorldBuilderOption
    {
        get => _selectedWorldBuilderOption;
        set
        {
            if (SetProperty(ref _selectedWorldBuilderOption, value))
            {
                if (value != null)
                {
                    UpdateActiveGamePreferences(preferences =>
                        preferences with { SelectedWorldBuilder = value.ExecutablePath });
                }

                OnMainControlStateChanged();
            }
        }
    }

    public string WindowTitle
    {
        get;
        private set => SetProperty(ref field, value);
    } = "GenLauncherGO";

    public string ManagedGameShortName =>
        _stringLocalizer[PerGame.ShortNameKey(_runtimeContext.CurrentlyManagedGame)];

    /// <summary>
    ///     Gets one switcher option per supported game, in the order the game-choice screen offers them.
    /// </summary>
    public IReadOnlyList<LauncherGameChoiceViewModel> GameChoices { get; }

    public string LauncherVersionLabel => _runtimeContext.LauncherVersionLabel;

    public bool IsWindowedMode
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsQuickStartMode
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    ///     Gets what the launch button starts: the selected modification, when there is one, and the game client.
    /// </summary>
    /// <remarks>
    ///     An advertisement tile can be selected but never launched, so it is left out rather than named here.
    /// </remarks>
    public string LaunchSummaryText => string.Join(
        " · ",
        new[]
            {
                SelectedModifications
                    .FirstOrDefault(modification =>
                        modification.ContainerModification.ModificationType != ModificationType.Advertising)?
                    .ContainerModification.Name,
                SelectedGameClientOption?.DisplayName
            }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

    public string PatchesTabText
    {
        get;
        private set => SetProperty(ref field, value);
    } = string.Empty;

    public string AddonsTabText
    {
        get;
        private set => SetProperty(ref field, value);
    } = string.Empty;

    public string ManualAddPatchText
    {
        get;
        private set => SetProperty(ref field, value);
    } = string.Empty;

    public string ManualAddAddonText
    {
        get;
        private set => SetProperty(ref field, value);
    } = string.Empty;

    public bool GameClientSelectorEnabled => MainControlsEnabled && SupportedGameClients.Count > 0;

    /// <summary>
    ///     Gets a value indicating whether the start-game button can accept a launch attempt.
    ///     Executable availability is rechecked by the launch workflow so a missing selection can present feedback.
    /// </summary>
    public bool StartGameButtonEnabled => MainControlsEnabled && SelectedGameClientOption != null;

    public bool WorldBuilderSelectorEnabled => MainControlsEnabled && SupportedWorldBuilders.Count > 0;

    /// <summary>
    ///     Gets a value indicating whether the World Builder button can accept a launch attempt.
    ///     Executable availability is rechecked by the launch workflow so a missing selection can present feedback.
    /// </summary>
    public bool WorldBuilderButtonEnabled =>
        MainControlsEnabled && SelectedWorldBuilderOption != null;

    public bool MainControlsEnabled =>
        _mainControlsEnabled &&
        !_launchCoordinator.IsLaunchInProgress;

    public bool WindowedModeEnabled =>
        MainControlsEnabled &&
        !IsGeneralsOnlineSelected;

    public string? WindowedModeToolTip =>
        IsGeneralsOnlineSelected
            ? _stringLocalizer["GeneralsOnlineWindowedModeDisabledToolTip"]
            : null;

    private bool IsGeneralsOnlineSelected => SelectedGameClientOption?.IsGeneralsOnline == true;

    /// <summary>
    ///     Gets whether the loading animation shows. It stops while the launched program runs, to avoid redraws then.
    /// </summary>
    public bool IsLoadingIndicatorVisible => !MainControlsEnabled && !_launchCoordinator.HasActiveProcess;

    public bool CanAddRepositoryModification => _runtimeContext.Connected;

    public bool IsAddModButtonVisible =>
        ActiveContentView == LauncherContentViewKind.Modifications &&
        CanAddRepositoryModification;

    public LauncherContentViewKind ActiveContentView
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsAddModButtonVisible));
            }
        }
    } = LauncherContentViewKind.Modifications;

    public bool IsPatchesButtonVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsAddonsButtonVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsPatchesTabDownloadIndicatorVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsAddonsTabDownloadIndicatorVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool AddModButtonBlinking
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsRunningProcessOverlayVisible =>
        _launchCoordinator.HasActiveProcess && !_launchCoordinator.ShouldHideLauncherWindow;

    public string RunningProcessTitle => _launchCoordinator.ActiveTargetDisplayName is { } targetName
        ? string.Format(CultureInfo.CurrentCulture, _stringLocalizer["RunningProcessOverlayTitle"], targetName)
        : string.Empty;

    public string RunningProcessStatusText => _launchCoordinator.ActiveExecutableDisplayName ?? string.Empty;

    public bool ShouldHideLauncherWindow => _launchCoordinator.ShouldHideLauncherWindow;

    public double ModsListVerticalOffset => ModsListSource.Count == 0
        ? 0
        : GetActiveGamePreferences(_launcherPreferencesService.Current).ModsListVerticalOffset;

    public void Dispose()
    {
        _launcherPreferencesService.PreferencesChanged -= LauncherPreferencesService_PreferencesChanged;
        _launchCoordinator.PropertyChanged -= LaunchCoordinator_PropertyChanged;
    }

    /// <summary>
    ///     Initializes bindable launcher state.
    /// </summary>
    public void Initialize(bool countLauncherStart = true)
    {
        HashSet<LauncherContentKey> persistedSelection = GetPersistedSelectionKeys();

        UpdateWindowTitle();
        RefreshGameClientOptions();
        RefreshWorldBuilderOptions();
        if (countLauncherStart)
        {
            UpdateLaunchesCount();
        }

        ActiveContentView = LauncherContentViewKind.Modifications;
        RefreshModsList(persistedSelection);
        RestorePersistedChildSelection(persistedSelection);
        if (RefreshTabs())
        {
            RefreshPatchesList();
            RefreshAddonsList();
            UpdateAddonAndPatchTabLabels();
        }

        UpdateGameArgumentState(_launcherPreferencesService.Current);
        RefreshGameChoices(_launcherPreferencesService.Current);
        // The client is chosen before the restored modification selection, so the summary is only complete now.
        RefreshLaunchSummary();
    }

    /// <summary>
    ///     Rebuilds all game-specific presentation state from the active catalog, after a restartless session switch or a
    ///     Mods folder refresh.
    /// </summary>
    /// <remarks>
    ///     Tiles with package activity are kept rather than rebuilt, because the activity's progress and its Resume and
    ///     Cancel actions are bound to them. A Mods folder refresh runs beside at most a paused download, which keeps
    ///     its tile and, for a patch or add-on, its mod's tile. A game switch suspends any paused download first, so it
    ///     rebuilds every tile.
    /// </remarks>
    public void ReloadForActiveGame()
    {
        foreach (ModificationViewModel tile in _trackedChildActivityTiles
                     .Where(tile => !tile.HasActivePackageActivity)
                     .ToList())
        {
            UntrackChildTile(tile);
        }

        _selectedGameClientOption = null;
        _selectedWorldBuilderOption = null;
        OnPropertyChanged(nameof(SelectedGameClientOption));
        OnPropertyChanged(nameof(SelectedWorldBuilderOption));
        OnPropertyChanged(nameof(CanAddRepositoryModification));
        OnPropertyChanged(nameof(IsAddModButtonVisible));
        if (!ModsListSource.Any(tile => tile.HasActivePackageActivity))
        {
            ModsListSource = [];
        }

        PatchesListSource = [];
        AddonsListSource = [];
        Initialize(false);
    }

    private ModificationViewModel CreateModificationViewModel(LauncherContent modification)
    {
        return new ModificationViewModel(
            modification,
            _modificationImageSourceFactory,
            _runtimeContext,
            _modificationImageFileService,
            _stringLocalizer,
            _packageActivityService,
            _modificationViewModelLogger);
    }

    public void RefreshGameClientOptions()
    {
        string selectedClientExecutable = SelectedGameClientOption?.ExecutablePath
                                          ?? GetActiveGamePreferences(_launcherPreferencesService.Current)
                                              .SelectedGameClient;

        SelectedGameClientOption = RefreshExecutableOptions(
            SupportedGameClients,
            _executableSelectionService.GetOptions(GameLaunchTargetKind.GameClient),
            selectedClientExecutable);
        OnMainControlStateChanged();
    }

    public void RefreshWorldBuilderOptions()
    {
        string selectedWorldBuilderExecutable = SelectedWorldBuilderOption?.ExecutablePath
                                                ?? GetActiveGamePreferences(_launcherPreferencesService.Current)
                                                    .SelectedWorldBuilder;

        SelectedWorldBuilderOption = RefreshExecutableOptions(
            SupportedWorldBuilders,
            _executableSelectionService.GetOptions(GameLaunchTargetKind.WorldBuilder),
            selectedWorldBuilderExecutable);
        OnMainControlStateChanged();
    }

    private static ExecutableOption? RefreshExecutableOptions(
        ObservableCollection<ExecutableOption> destination,
        IReadOnlyList<ExecutableOption> options,
        string? selectedExecutable)
    {
        destination.Clear();
        foreach (ExecutableOption option in options)
        {
            destination.Add(option);
        }

        return LauncherExecutableSelectionService.SelectPreferredOption(
            destination,
            selectedExecutable);
    }

    /// <summary>
    ///     Mirrors the active game's windowed and quick-start arguments into the sidebar checkboxes.
    /// </summary>
    private void UpdateGameArgumentState(LauncherPreferences preferences)
    {
        LauncherGamePreferences gamePreferences = GetActiveGamePreferences(preferences);

        IsWindowedMode = LauncherGameArgumentService.ContainsArgument(
            gamePreferences.GameArguments,
            LauncherGameArgumentService.WindowedArgument);
        IsQuickStartMode = LauncherGameArgumentService.ContainsArgument(
            gamePreferences.GameArguments,
            LauncherGameArgumentService.QuickStartArgument);
    }

    /// <summary>
    ///     Toggles one managed game executable argument in launcher preferences.
    /// </summary>
    public void ToggleGameArgument(string argument)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(argument);

        try
        {
            if (string.Equals(
                    argument,
                    LauncherGameArgumentService.WindowedArgument,
                    StringComparison.OrdinalIgnoreCase) &&
                IsGeneralsOnlineSelected)
            {
                return;
            }

            LauncherGamePreferences preferences = GetActiveGamePreferences(_launcherPreferencesService.Current);
            bool enabled = !LauncherGameArgumentService.ContainsArgument(preferences.GameArguments, argument);
            string updatedArguments = LauncherGameArgumentService.SetArgumentEnabled(
                preferences.GameArguments,
                argument,
                enabled);

            UpdateActiveGamePreferences(currentPreferences =>
                currentPreferences with { GameArguments = updatedArguments });
        }
        finally
        {
            // A checkbox ticks itself when clicked. Republishing the persisted state puts it back whenever the
            // toggle was refused or could not be saved.
            OnPropertyChanged(nameof(IsWindowedMode));
            OnPropertyChanged(nameof(IsQuickStartMode));
        }
    }

    /// <summary>
    ///     Republishes the launch button's summary after the selected modification changes.
    /// </summary>
    public void RefreshLaunchSummary()
    {
        OnPropertyChanged(nameof(LaunchSummaryText));
    }

    public void SetMainControlsEnabled(bool isEnabled)
    {
        if (_mainControlsEnabled == isEnabled)
        {
            return;
        }

        _mainControlsEnabled = isEnabled;
        OnMainControlStateChanged();
    }

    public void RefreshModsList()
    {
        var selectedKeys = ModsListSource
            .Where(modification => modification.IsSelected)
            .Select(modification => modification.ContainerModification.ContentKey)
            .ToHashSet();

        RefreshModsList(selectedKeys);
    }

    private void RefreshModsList(IReadOnlySet<LauncherContentKey> selectedKeys)
    {
        IReadOnlyList<LauncherContent> mods = GetModificationsForDisplay();
        var tiles = mods
            .Select(modification => FindActiveModTile(modification) ?? CreateModificationViewModel(modification))
            .ToList();
        if (tiles.Any(ModsListSource.Contains))
        {
            UpdateModsListInPlace(tiles);
        }
        else
        {
            ModsListSource = new ObservableCollection<ModificationViewModel>(tiles);
        }

        RestoreSelection(ModsListSource, selectedKeys, false);
        AddModButtonBlinking = !_startupAddModPromptEvaluated && ModsListSource.Count == 0;
        _startupAddModPromptEvaluated = true;
        SetIndexNumbersForMods();
    }

    public void RefreshPatchesList()
    {
        IReadOnlyList<LauncherContent> patches = _catalog.Data.GetPatchesFor(
            SelectedModifications.FirstOrDefault()?.ContainerModification);
        PatchesListSource = CreateChildActivityViewModels(patches);
        NormalizeSelection(PatchesListSource, false);
        TrackChildActivityTiles(PatchesListSource);
        UpdateChildDownloadTabIndicators();
    }

    public void RefreshAddonsList()
    {
        IReadOnlyList<LauncherContent> addons = _catalog.Data.GetAddonsFor(
            SelectedModifications.FirstOrDefault()?.ContainerModification,
            SelectedPatches.FirstOrDefault()?.ContainerModification);
        AddonsListSource = CreateChildActivityViewModels(addons);
        TrackChildActivityTiles(AddonsListSource);
        UpdateChildDownloadTabIndicators();
    }

    /// <summary>
    ///     Adds the tile of a repository modification the catalog just loaded to the top of the list.
    /// </summary>
    public void AddModToList(LauncherContent modification)
    {
        ArgumentNullException.ThrowIfNull(modification);

        ModificationViewModel tile = CreateModificationViewModel(modification);
        tile.NotifyInstallAvailable();
        AddModButtonBlinking = false;
        ModsListSource.Add(tile);
        MoveModInList(ModsListSource.Count - 1, 0);
    }

    public void MoveModInList(int sourceIndex, int targetIndex)
    {
        ModsListSource.Move(sourceIndex, targetIndex);
        SetIndexNumbersForMods();
    }

    private IReadOnlyList<LauncherContent> GetModificationsForDisplay()
    {
        var modifications = _catalog.Data.Modifications
            .OrderBy(modification => modification.NumberInList)
            .ToList();

        if (!_runtimeContext.Connected || _catalog.Advertising is not { } advertising)
        {
            return modifications;
        }

        if (modifications.Count < 3)
        {
            return modifications;
        }

        int advertisingPosition = Math.Clamp(
            GetActiveGamePreferences(_launcherPreferencesService.Current).AdvertisingPositionInList,
            0,
            modifications.Count);
        modifications.Insert(advertisingPosition, new LauncherContent(advertising));

        return modifications;
    }

    public void SetIndexNumbersForMods()
    {
        int advertisingPosition = -1;
        for (int index = 0; index < ModsListSource.Count; index++)
        {
            LauncherContent modification = ModsListSource[index].ContainerModification;
            modification.NumberInList = index;
            if (modification.ModificationType == ModificationType.Advertising)
            {
                advertisingPosition = index;
            }
        }

        SaveAdvertisingPositionInList(advertisingPosition);
    }

    /// <summary>
    ///     Persists where the advertising tile now sits, so it reopens in the row the user dragged it to.
    /// </summary>
    /// <remarks>
    ///     The tile is not part of the persisted catalog, so its row cannot ride along with the modification order
    ///     that <see cref="SetIndexNumbersForMods" /> writes and needs its own per-game preference.
    /// </remarks>
    /// <param name="advertisingPosition">
    ///     The tile's row, or a negative value when the list has no advertising tile. A session that never shows the
    ///     tile, because it is offline or has too few modifications, must leave the row the user chose alone.
    /// </param>
    private void SaveAdvertisingPositionInList(int advertisingPosition)
    {
        if (advertisingPosition < 0)
        {
            return;
        }

        UpdateNonCriticalActiveGamePreferences(
            preferences => preferences with { AdvertisingPositionInList = advertisingPosition },
            "advertising tile position");
    }

    public async Task UpdateAddonsAndPatchesAsync(LauncherContent mod)
    {
        if (mod != null)
        {
            await _catalog.ReadPatchesAndAddonsForModAsync(mod.ContentKey, CancellationToken.None);
        }
    }

    /// <summary>
    ///     Loads any required original-game content and shows the requested content view.
    /// </summary>
    public async Task ShowContentViewAsync(
        LauncherContentViewKind viewKind,
        CancellationToken cancellationToken = default)
    {
        if (viewKind == LauncherContentViewKind.Hidden)
        {
            throw new ArgumentOutOfRangeException(nameof(viewKind), viewKind, "Hidden is a transient launcher view.");
        }

        LauncherContentViewKind previousView = ActiveContentView;
        ActiveContentView = LauncherContentViewKind.Hidden;
        try
        {
            bool requiresOriginalGameContent =
                viewKind is LauncherContentViewKind.Patches or LauncherContentViewKind.Addons &&
                SelectedModifications.Count == 0;
            if (requiresOriginalGameContent)
            {
                SetMainControlsEnabled(false);
                try
                {
                    await _catalog.ReadOriginalGameAddonsAndPatchesAsync(cancellationToken);
                }
                finally
                {
                    SetMainControlsEnabled(true);
                }
            }

            ActiveContentView = viewKind;
        }
        catch
        {
            ActiveContentView = previousView;
            throw;
        }
    }

    public void UpdateAddonAndPatchTabLabels()
    {
        RefreshTabs();
        UpdateChildDownloadTabIndicators();
    }

    /// <summary>
    ///     Returns every current or activity-retained tile used to preserve semantic selection during list refresh.
    /// </summary>
    internal IReadOnlyList<ModificationViewModel> GetKnownContentTiles()
    {
        return ModsListSource
            .Concat(PatchesListSource)
            .Concat(AddonsListSource)
            .Concat(_trackedChildActivityTiles)
            .Distinct()
            .ToList();
    }

    /// <summary>
    ///     Selects the requested content tile in its semantic content collection.
    /// </summary>
    public void SelectContent(ModificationViewModel modification)
    {
        ArgumentNullException.ThrowIfNull(modification);

        ModificationType contentType = modification.ContainerModification.ModificationType;
        IReadOnlyList<ModificationViewModel> source = GetContentListSource(contentType) is { } contentList
            ? contentList
            : Array.Empty<ModificationViewModel>();

        if (contentType == ModificationType.Addon)
        {
            modification.IsSelected = true;
            return;
        }

        foreach (ModificationViewModel candidate in source)
        {
            candidate.IsSelected = ReferenceEquals(candidate, modification);
        }
    }

    /// <summary>
    ///     Projects semantic UI selection onto the persistence model.
    /// </summary>
    public void ApplySelectionToPersistenceModel()
    {
        var selectedKeys = GetKnownContentTiles()
            .Where(modification => modification.IsSelected)
            .Select(modification => modification.ContainerModification.ContentKey)
            .ToHashSet();

        foreach (LauncherContent modification in _catalog.Data.AllContent)
        {
            modification.IsSelected = selectedKeys.Contains(modification.ContentKey);
        }
    }

    /// <summary>
    ///     Saves launcher data through the UI selection persistence boundary.
    /// </summary>
    public void SaveLauncherData()
    {
        ApplySelectionToPersistenceModel();
        _catalog.SaveLauncherData();
    }

    /// <summary>
    ///     Persists the active game's main modification-list position without letting optional UI state block shutdown.
    /// </summary>
    public void SaveModsListVerticalOffset(double verticalOffset)
    {
        double normalizedOffset = ModsListSource.Count == 0 || !double.IsFinite(verticalOffset)
            ? 0
            : Math.Max(0, verticalOffset);

        UpdateNonCriticalActiveGamePreferences(
            preferences => preferences with { ModsListVerticalOffset = normalizedOffset },
            "modification-list scroll position");
    }

    /// <summary>
    ///     Gets the selected versions that integrity should verify before a launch.
    /// </summary>
    /// <remarks>
    ///     A version with a suspended download is deliberately half-written, so it is excluded: verifying it would
    ///     report the user's own paused transfer as damaged content and offer to repair it away.
    /// </remarks>
    public IReadOnlyList<LauncherContentVersion> GetSelectedVersionsOfAllSelectedModifications()
    {
        return SelectedContent
            .Select(modification => modification.SelectedVersion)
            .OfType<LauncherContentVersion>()
            .Where(version => !version.Installation.DownloadSuspended)
            .ToList();
    }

    public IReadOnlyList<string> GetNotAddedRepositoryModificationNames()
    {
        var addedModificationKeys = _catalog.Data.Modifications
            .Select(modification => LauncherContentKey.ForModificationName(modification.Name))
            .ToHashSet();
        IReadOnlyList<string> repositoryModificationNames =
            _catalog.RepositoryModificationNames ?? Array.Empty<string>();

        return repositoryModificationNames
            .Where(name => !addedModificationKeys.Contains(LauncherContentKey.ForModificationName(name)))
            .ToList();
    }

    public string? GetSelectedModificationName()
    {
        return SelectedModifications.FirstOrDefault()?.ContainerModification.Name;
    }

    public void AddImportedContentToList(LauncherContent importedContent)
    {
        ArgumentNullException.ThrowIfNull(importedContent);

        ModificationViewModel tile = CreateModificationViewModel(importedContent);
        ModificationType contentType = importedContent.ModificationType;
        ObservableCollection<ModificationViewModel>? source = GetContentListSource(contentType);
        if (contentType == ModificationType.Advertising || source is null)
        {
            throw new ArgumentOutOfRangeException(
                nameof(importedContent),
                contentType,
                "Unknown manual import kind.");
        }

        if (contentType == ModificationType.Mod)
        {
            AddModButtonBlinking = false;
            if (!ReplaceMatchingContent(source, tile))
            {
                source.Add(tile);
            }

            MoveModInList(source.IndexOf(tile), 0);
            return;
        }

        AddImportedChildContent(source, tile);
    }

    public void RemoveContentFromList(ModificationViewModel modification)
    {
        ArgumentNullException.ThrowIfNull(modification);

        modification.IsSelected = false;
        ModificationType contentType = modification.ContainerModification.ModificationType;
        if (contentType == ModificationType.Advertising || GetContentListSource(contentType) is not { } source)
        {
            return;
        }

        if (contentType == ModificationType.Mod)
        {
            source.Remove(modification);
            SetIndexNumbersForMods();
            return;
        }

        RemoveChildContent(source, modification);
    }

    private ObservableCollection<ModificationViewModel>? GetContentListSource(ModificationType contentType)
    {
        return contentType switch
        {
            ModificationType.Mod or ModificationType.Advertising => ModsListSource,
            ModificationType.Patch => PatchesListSource,
            ModificationType.Addon => AddonsListSource,
            _ => null
        };
    }

    public void RefreshModificationContainerData()
    {
        foreach (ModificationViewModel tile in ModsListSource)
        {
            tile.RefreshFromModel();
        }
    }

    private void UpdateLaunchesCount()
    {
        LauncherPreferences preferences = _launcherPreferencesService.Current;
        LauncherGamePreferences gamePreferences = GetActiveGamePreferences(preferences);
        int launchesCount = gamePreferences.LaunchesCount;

        if (launchesCount < 0)
        {
            launchesCount = LauncherApplicationDefaults.LaunchesCountForUpdateAdvertising;
        }

        if (launchesCount > LauncherApplicationDefaults.LaunchesCountForUpdateAdvertising)
        {
            launchesCount = 0;
        }

        try
        {
            LauncherGamePreferences updatedGamePreferences =
                gamePreferences with { LaunchesCount = launchesCount + 1 };
            _launcherPreferencesService.Update(preferences with
            {
                Games = preferences.Games.With(
                    _runtimeContext.CurrentlyManagedGame,
                    updatedGamePreferences)
            });
        }
        catch (LauncherPreferencesPersistenceException exception)
        {
            _logger.LogWarning(
                exception,
                "The non-critical launcher count could not be persisted; startup will continue with the previous value.");
        }
    }

    private void UpdateLauncherPreferences(Func<LauncherPreferences, LauncherPreferences> update)
    {
        ArgumentNullException.ThrowIfNull(update);

        _launcherPreferencesService.Update(update(_launcherPreferencesService.Current));
    }

    private void UpdateActiveGamePreferences(
        Func<LauncherGamePreferences, LauncherGamePreferences> update)
    {
        ArgumentNullException.ThrowIfNull(update);

        UpdateLauncherPreferences(preferences =>
        {
            SupportedGame game = _runtimeContext.CurrentlyManagedGame;
            LauncherGamePreferences updated = update(preferences.Games.Get(game));
            return preferences with { Games = preferences.Games.With(game, updated) };
        });
    }

    /// <summary>
    ///     Persists optional UI state without allowing a settings write failure to block the active workflow.
    /// </summary>
    private void UpdateNonCriticalActiveGamePreferences(
        Func<LauncherGamePreferences, LauncherGamePreferences> update,
        string preferenceName)
    {
        try
        {
            UpdateActiveGamePreferences(update);
        }
        catch (LauncherPreferencesPersistenceException exception)
        {
            _logger.LogWarning(
                exception,
                "The non-critical {PreferenceName} could not be persisted.",
                preferenceName);
        }
    }

    private LauncherGamePreferences GetActiveGamePreferences(LauncherPreferences preferences)
    {
        return preferences.Games.Get(_runtimeContext.CurrentlyManagedGame);
    }

    private void LauncherPreferencesService_PreferencesChanged(
        object? sender,
        LauncherPreferences preferences)
    {
        UpdateGameArgumentState(preferences);
        RefreshGameChoices(preferences);
    }

    /// <summary>
    ///     Marks the managed game and which games have an installation folder to switch to.
    /// </summary>
    private void RefreshGameChoices(LauncherPreferences preferences)
    {
        foreach (LauncherGameChoiceViewModel choice in GameChoices)
        {
            choice.IsSelected = choice.Game == _runtimeContext.CurrentlyManagedGame;
            choice.IsAvailable = !string.IsNullOrWhiteSpace(preferences.Installations.GetPath(choice.Game));
        }
    }

    private void LaunchCoordinator_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LauncherLaunchCoordinator.IsLaunchInProgress))
        {
            OnMainControlStateChanged();
            return;
        }

        if (e.PropertyName is (nameof(LauncherLaunchCoordinator.HasActiveProcess)) or
            (nameof(LauncherLaunchCoordinator.ShouldHideLauncherWindow)))
        {
            OnPropertyChanged(nameof(IsRunningProcessOverlayVisible));
            OnPropertyChanged(nameof(IsLoadingIndicatorVisible));
        }

        if (e.PropertyName == nameof(LauncherLaunchCoordinator.ActiveTargetDisplayName))
        {
            OnPropertyChanged(nameof(RunningProcessTitle));
        }

        if (e.PropertyName == nameof(LauncherLaunchCoordinator.ActiveExecutableDisplayName))
        {
            OnPropertyChanged(nameof(RunningProcessStatusText));
        }

        if (e.PropertyName == nameof(LauncherLaunchCoordinator.ShouldHideLauncherWindow))
        {
            OnPropertyChanged(nameof(ShouldHideLauncherWindow));
        }
    }

    private void UpdateWindowTitle()
    {
        string title = "GenLauncherGO";
        WindowTitle = Environment.IsPrivilegedProcess
            ? string.Format(CultureInfo.CurrentCulture, _stringLocalizer["AdministratorWindowTitle"], title)
            : title;
    }

    /// <summary>
    ///     Refreshes launcher tab labels and visibility.
    /// </summary>
    /// <returns><see langword="true" /> when child content lists should be refreshed.</returns>
    public bool RefreshTabs()
    {
        LauncherContent? currentModification =
            SelectedModifications.FirstOrDefault()?.ContainerModification;
        if (currentModification?.ModificationType == ModificationType.Advertising)
        {
            IsPatchesButtonVisible = false;
            IsAddonsButtonVisible = false;
            IsPatchesTabDownloadIndicatorVisible = false;
            IsAddonsTabDownloadIndicatorVisible = false;
            return false;
        }

        string targetName = currentModification?.Name ?? ManagedGameShortName;
        int activePatchCount = SelectedPatches.FirstOrDefault()?.SelectedVersion?.Installation.Installed == true
            ? 1
            : 0;
        int activeAddonCount = SelectedAddons.Count(addon =>
            addon.SelectedVersion?.Installation.Installed == true);

        PatchesTabText = CreateCountedTabLabel(
            _stringLocalizer["Patches"],
            targetName,
            activePatchCount);
        AddonsTabText = CreateCountedTabLabel(
            _stringLocalizer["Addons"],
            targetName,
            activeAddonCount);
        ManualAddPatchText = string.Format(CultureInfo.CurrentCulture, _stringLocalizer["AddPatchFromFiles"], targetName);
        ManualAddAddonText = string.Format(CultureInfo.CurrentCulture, _stringLocalizer["AddAddonFromFiles"], targetName);
        IsPatchesButtonVisible = true;
        IsAddonsButtonVisible = true;
        return true;
    }

    private static string CreateCountedTabLabel(string prefix, string targetName, int activeCount)
    {
        string label = prefix + targetName;
        return activeCount <= 0
            ? label
            : $"{label} ({activeCount})";
    }

    private void UpdateChildDownloadTabIndicators()
    {
        IsPatchesTabDownloadIndicatorVisible =
            PatchesListSource.Any(modification => modification.HasActivePackageActivity);
        IsAddonsTabDownloadIndicatorVisible =
            AddonsListSource.Any(modification => modification.HasActivePackageActivity);
    }

    /// <summary>
    ///     Creates child-content tiles while preserving active package activity tiles across list rebuilds.
    /// </summary>
    private ObservableCollection<ModificationViewModel> CreateChildActivityViewModels(
        IEnumerable<LauncherContent> modifications)
    {
        ArgumentNullException.ThrowIfNull(modifications);

        var viewModels = new ObservableCollection<ModificationViewModel>();
        foreach (LauncherContent modification in modifications)
        {
            viewModels.Add(FindTrackedChildTile(modification) ?? CreateModificationViewModel(modification));
        }

        return viewModels;
    }

    private ModificationViewModel? FindTrackedChildTile(LauncherContent modification)
    {
        return _trackedChildActivityTiles.FirstOrDefault(tile =>
            IsSameContent(modification, tile.ContainerModification));
    }

    /// <summary>
    ///     Finds a listed mod tile with package activity, which a rebuild keeps as it does a tracked child tile.
    /// </summary>
    private ModificationViewModel? FindActiveModTile(LauncherContent modification)
    {
        return ModsListSource.FirstOrDefault(tile =>
            tile.HasActivePackageActivity && IsSameContent(modification, tile.ContainerModification));
    }

    /// <summary>
    ///     Changes the mods list to <paramref name="tiles" /> without removing the rows of tiles it already holds.
    /// </summary>
    /// <remarks>
    ///     Each row binds its selection to its tile in both directions. Replacing the list would give a kept tile a
    ///     new row while its old one is torn down, and the two would overwrite the tile's selection in turn, each
    ///     time reloading the mod's patches and add-ons with the controls disabled.
    /// </remarks>
    private void UpdateModsListInPlace(IReadOnlyList<ModificationViewModel> tiles)
    {
        foreach (ModificationViewModel staleTile in ModsListSource.Except(tiles).ToList())
        {
            ModsListSource.Remove(staleTile);
        }

        for (int index = 0; index < tiles.Count; index++)
        {
            int currentIndex = ModsListSource.IndexOf(tiles[index]);
            if (currentIndex < 0)
            {
                ModsListSource.Insert(index, tiles[index]);
            }
            else if (currentIndex != index)
            {
                ModsListSource.Move(currentIndex, index);
            }
        }
    }

    private void TrackChildActivityTiles(IEnumerable<ModificationViewModel> modifications)
    {
        foreach (ModificationViewModel modification in modifications)
        {
            if (_trackedChildActivityTiles.Add(modification))
            {
                modification.PackageActivityChanged += ChildPackageActivityChanged;
            }
        }

        PruneInactiveChildActivityTiles();
    }

    private void ChildPackageActivityChanged(object? sender, EventArgs e)
    {
        if (sender is not ModificationViewModel childTile)
        {
            return;
        }

        UpdateForwardedChildPackageActivity(childTile);
        UpdateChildDownloadTabIndicators();
        PruneInactiveChildActivityTiles();
    }

    private void UpdateForwardedChildPackageActivity(ModificationViewModel childTile)
    {
        ModificationViewModel? parentTile = FindParentModificationTile(childTile);
        if (parentTile == null)
        {
            return;
        }

        IReadOnlyList<ModificationViewModel> activeChildren = _trackedChildActivityTiles
            .Where(tile => IsChildOfParent(tile, parentTile.ContainerModification.Name))
            .Where(tile => tile.HasActivePackageActivity)
            .ToList();

        if (activeChildren.Count == 0)
        {
            parentTile.CompleteForwardedChildPackageActivity();
            return;
        }

        string message = activeChildren
            .Select(tile => tile.ProgressMessage)
            .LastOrDefault(message => !string.IsNullOrWhiteSpace(message)) ?? _stringLocalizer["Preparing"];
        int percentage = Convert.ToInt32(activeChildren.Average(tile => tile.ProgressValue));
        parentTile.ReportForwardedChildPackageActivity(message, percentage);
    }

    /// <summary>
    ///     Removes inactive child activity subscriptions that are no longer shown in current child lists.
    /// </summary>
    private void PruneInactiveChildActivityTiles()
    {
        foreach (ModificationViewModel tile in _trackedChildActivityTiles
                     .Where(tile =>
                         !tile.HasActivePackageActivity &&
                         (!CatalogContains(tile) || (!tile.IsSelected && !IsCurrentChildTile(tile))))
                     .ToList())
        {
            UntrackChildTile(tile);
        }
    }

    private void UntrackChildTile(ModificationViewModel tile)
    {
        if (_trackedChildActivityTiles.Remove(tile))
        {
            tile.PackageActivityChanged -= ChildPackageActivityChanged;
        }
    }

    private ModificationViewModel? FindParentModificationTile(ModificationViewModel childTile)
    {
        return ModsListSource.FirstOrDefault(tile =>
            IsChildOfParent(childTile, tile.ContainerModification.Name));
    }

    private bool IsCurrentChildTile(ModificationViewModel tile)
    {
        return PatchesListSource.Contains(tile) || AddonsListSource.Contains(tile);
    }

    private bool CatalogContains(ModificationViewModel tile)
    {
        LauncherContentKey contentKey = tile.ContainerModification.ContentKey;
        return _catalog.Data.AllContent.Any(content => content.ContentKey == contentKey);
    }

    private static bool IsChildOfParent(ModificationViewModel childTile, string parentName)
    {
        return !string.IsNullOrWhiteSpace(parentName) &&
               childTile.ContainerModification.ContentKey.IsChildOf(
                   LauncherContentKey.ForModificationName(parentName));
    }

    private static bool IsSameContent(LauncherContent left, LauncherContent right)
    {
        return left.ContentKey == right.ContentKey;
    }

    private HashSet<LauncherContentKey> GetPersistedSelectionKeys()
    {
        return _catalog.Data.AllContent
            .Where(modification => modification.IsSelected)
            .Select(modification => modification.ContentKey)
            .ToHashSet();
    }

    private void RestorePersistedChildSelection(IReadOnlySet<LauncherContentKey> selectedKeys)
    {
        ObservableCollection<ModificationViewModel> restoredPatches = CreateChildActivityViewModels(_catalog.Data.Patches);
        ObservableCollection<ModificationViewModel> restoredAddons = CreateChildActivityViewModels(_catalog.Data.Addons);

        foreach (IGrouping<string, ModificationViewModel> patchesForParent in restoredPatches.GroupBy(
                     patch => patch.ContainerModification.ContentKey.ParentIdentity,
                     StringComparer.OrdinalIgnoreCase))
        {
            RestoreSelection(patchesForParent, selectedKeys, false);
        }

        RestoreSelection(restoredAddons, selectedKeys, true);
        TrackChildActivityTiles(restoredPatches);
        TrackChildActivityTiles(restoredAddons);
    }

    private static void RestoreSelection(
        IEnumerable<ModificationViewModel> modifications,
        IReadOnlySet<LauncherContentKey> selectedKeys,
        bool allowsMultiple)
    {
        bool selectionRestored = false;
        foreach (ModificationViewModel modification in modifications)
        {
            bool isSelected = selectedKeys.Contains(modification.ContainerModification.ContentKey) &&
                              (allowsMultiple || !selectionRestored);
            modification.IsSelected = isSelected;
            selectionRestored |= isSelected;
        }
    }

    private static void NormalizeSelection(
        IEnumerable<ModificationViewModel> modifications,
        bool allowsMultiple)
    {
        IReadOnlyList<ModificationViewModel> materialized = modifications.ToList();
        var selectedKeys = materialized
            .Where(modification => modification.IsSelected)
            .Select(modification => modification.ContainerModification.ContentKey)
            .ToHashSet();
        RestoreSelection(materialized, selectedKeys, allowsMultiple);
    }

    private void AddImportedChildContent(
        ObservableCollection<ModificationViewModel> source,
        ModificationViewModel tile)
    {
        if (!ReplaceMatchingContent(source, tile))
        {
            source.Add(tile);
        }

        TrackChildActivityTiles([tile]);
        source.Move(source.IndexOf(tile), 0);
    }

    private void RemoveChildContent(
        ObservableCollection<ModificationViewModel> source,
        ModificationViewModel tile)
    {
        source.Remove(tile);
        UntrackChildTile(tile);
        UpdateChildDownloadTabIndicators();
        PruneInactiveChildActivityTiles();
    }

    private bool ReplaceMatchingContent(
        ObservableCollection<ModificationViewModel> source,
        ModificationViewModel replacement)
    {
        ModificationViewModel? existing = source.FirstOrDefault(modification =>
            modification.ContainerModification.ContentKey ==
            replacement.ContainerModification.ContentKey);
        if (existing == null)
        {
            return false;
        }

        int existingIndex = source.IndexOf(existing);
        replacement.IsSelected = existing.IsSelected;
        source[existingIndex] = replacement;
        UntrackChildTile(existing);
        return true;
    }

    private void OnMainControlStateChanged()
    {
        OnPropertyChanged(nameof(GameClientSelectorEnabled));
        OnPropertyChanged(nameof(StartGameButtonEnabled));
        OnPropertyChanged(nameof(WorldBuilderSelectorEnabled));
        OnPropertyChanged(nameof(WorldBuilderButtonEnabled));
        OnPropertyChanged(nameof(WindowedModeEnabled));
        OnPropertyChanged(nameof(WindowedModeToolTip));
        OnPropertyChanged(nameof(LaunchSummaryText));
        OnPropertyChanged(nameof(MainControlsEnabled));
        OnPropertyChanged(nameof(IsLoadingIndicatorVisible));
    }
}

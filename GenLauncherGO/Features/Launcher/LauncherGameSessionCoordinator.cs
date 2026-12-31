using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using GenLauncherGO.Features.Launching;
using GenLauncherGO.Features.Launching.Deployment;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Features.Settings.Installations;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using GenLauncherGO.Shared.Themes;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Launcher;

/// <summary>
///     Owns restartless game-session switching, cleanup, initialization, persistence, and rollback.
/// </summary>
internal sealed class LauncherGameSessionCoordinator
{
    private readonly ILauncherContentCatalog _catalog;
    private readonly ILauncherDialogService _dialogService;
    private readonly GameFolderWriteAccess _gameFolderWriteAccess;
    private readonly IGameInstallationService _installationService;
    private readonly LauncherLaunchCoordinator _launchCoordinator;
    private readonly ILaunchPreparationService _launchPreparationService;
    private readonly ILogger<LauncherGameSessionCoordinator> _logger;
    private readonly LauncherPackageActivityService _packageActivityService;
    private readonly ILauncherPreferencesService _preferencesService;
    private readonly LauncherRuntimeContext _runtimeContext;
    private readonly ILauncherStringLocalizer _stringLocalizer;

    public LauncherGameSessionCoordinator(
        LauncherRuntimeContext runtimeContext,
        ILauncherPreferencesService preferencesService,
        IGameInstallationService installationService,
        ILaunchPreparationService launchPreparationService,
        GameFolderWriteAccess gameFolderWriteAccess,
        ILauncherContentCatalog catalog,
        LauncherPackageActivityService packageActivityService,
        LauncherLaunchCoordinator launchCoordinator,
        ILauncherDialogService dialogService,
        ILauncherStringLocalizer stringLocalizer,
        ILogger<LauncherGameSessionCoordinator> logger)
    {
        _runtimeContext = runtimeContext ?? throw new ArgumentNullException(nameof(runtimeContext));
        _preferencesService = preferencesService ?? throw new ArgumentNullException(nameof(preferencesService));
        _installationService = installationService ?? throw new ArgumentNullException(nameof(installationService));
        _launchPreparationService = launchPreparationService ??
                                    throw new ArgumentNullException(nameof(launchPreparationService));
        _gameFolderWriteAccess = gameFolderWriteAccess ??
                                 throw new ArgumentNullException(nameof(gameFolderWriteAccess));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _packageActivityService = packageActivityService ??
                                  throw new ArgumentNullException(nameof(packageActivityService));
        _launchCoordinator = launchCoordinator ?? throw new ArgumentNullException(nameof(launchCoordinator));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Gets the active session's paths, which only an applied session change replaces.
    /// </summary>
    public LauncherPaths ActivePaths => _runtimeContext.LauncherPaths;

    public bool IsOnline => _catalog.RepositoryModificationNames != null;

    public async Task<bool> SwitchGameAsync(
        SupportedGame game,
        Window owner,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (!await CanChangeSessionAsync(owner))
        {
            return false;
        }

        LauncherPreferences previous = _preferencesService.Current;
        return await ApplySessionAsync(
            game,
            previous,
            previous.Installations,
            previous.LastSelectedGame,
            owner,
            cancellationToken);
    }

    public async Task<bool> ApplyInstallationChangesAsync(
        LauncherInstallations previousInstallations,
        SupportedGame? previousSelectedGame,
        Window owner,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(previousInstallations);
        ArgumentNullException.ThrowIfNull(owner);
        if (!await CanChangeSessionAsync(owner))
        {
            RollBackPreferences(previousInstallations, previousSelectedGame);
            return false;
        }

        LauncherPreferences current = _preferencesService.Current;
        SupportedGame activeGame = _runtimeContext.CurrentlyManagedGame;
        SupportedGame targetGame = current.Installations.ResolvePreferredGame(activeGame) ??
                                   SupportedGame.Unknown;

        return await ApplySessionAsync(
            targetGame,
            current,
            previousInstallations,
            previousSelectedGame,
            owner,
            cancellationToken);
    }

    private async Task<bool> ApplySessionAsync(
        SupportedGame game,
        LauncherPreferences currentPreferences,
        LauncherInstallations rollbackInstallations,
        SupportedGame? rollbackSelectedGame,
        Window owner,
        CancellationToken cancellationToken)
    {
        if (game is not SupportedGame.Generals and not SupportedGame.ZeroHour)
        {
            return false;
        }

        LauncherInstallationsValidationResult installationsValidation = _installationService.ValidateInstallations(
            currentPreferences.Installations,
            _runtimeContext.StoragePaths.ExecutableDirectory);
        GameInstallationValidationResult validation = installationsValidation.GetValidation(game);
        if (!installationsValidation.IsValid || !validation.IsValid || string.IsNullOrWhiteSpace(validation.CanonicalPath))
        {
            // A valid target still fails the set when the other game's configured folder no longer validates.
            SupportedGame failedGame = validation.IsValid
                ? PerGame.Select(game, SupportedGame.ZeroHour, SupportedGame.Generals)
                : game;
            return await RejectSessionChangeAsync(
                owner,
                _stringLocalizer[installationsValidation.GetStatusMessageKey(failedGame)],
                rollbackInstallations,
                rollbackSelectedGame);
        }

        LauncherPaths oldPaths = _runtimeContext.RuntimePaths.ActivePaths;
        ColorsInfo oldColors = _runtimeContext.Colors;
        LauncherPaths newPaths = _runtimeContext.StoragePaths.CreateGamePaths(game, validation.CanonicalPath);

        if (oldPaths.Game == newPaths.Game &&
            LexicalPath.AreEquivalent(oldPaths.GameDirectory, newPaths.GameDirectory))
        {
            return await TryPersistSelectedGameAsync(game, rollbackInstallations, rollbackSelectedGame, owner);
        }

        bool switched = false;
        try
        {
            // Checked before anything changes, so a refused folder leaves the current session and its deployment
            // intact.
            if (!await _gameFolderWriteAccess.EnsureWritableAsync(newPaths, cancellationToken))
            {
                return await RejectSessionChangeAsync(
                    owner,
                    GameFolderWriteAccess.DescribeAccessDenied(_stringLocalizer, newPaths),
                    rollbackInstallations,
                    rollbackSelectedGame);
            }

            if (!await TryPersistSelectedGameAsync(game, rollbackInstallations, rollbackSelectedGame, owner))
            {
                return false;
            }

            _catalog.SaveLauncherData();
            bool cleanupSucceeded = await Task.Run(
                () => _launchPreparationService.Cleanup(oldPaths, cancellationToken),
                cancellationToken);
            if (!cleanupSucceeded)
            {
                throw new InvalidOperationException(_stringLocalizer["GameSwitchRecoveryFailed"]);
            }

            LauncherDirectories.PrepareGameDirectories(newPaths, true);
            _runtimeContext.RuntimePaths.SwitchActive(newPaths);
            switched = true;

            bool recoverySucceeded = await Task.Run(
                () => _launchPreparationService.Recover(newPaths, cancellationToken),
                cancellationToken);
            if (!recoverySucceeded)
            {
                throw new InvalidOperationException(_stringLocalizer["GameSwitchRecoveryFailed"]);
            }

            _runtimeContext.Colors = LauncherThemePresets.Create(game);
            await _catalog.InitDataAsync(newPaths, cancellationToken);
            _logger.LogInformation(
                "Switched the active launcher session from {OldGame} to {NewGame}.",
                oldPaths.Game,
                newPaths.Game);
            return true;
        }
        catch (Exception exception)
        {
            if (switched)
            {
                RollBackSession(oldPaths, oldColors);
            }

            if (exception is OperationCanceledException)
            {
                RollBackPreferences(rollbackInstallations, rollbackSelectedGame);
                _logger.LogInformation("Canceled the live game-session change and restored the previous session.");
                throw;
            }

            _logger.LogError(exception, "Could not apply the requested live game-session change.");
            return await RejectSessionChangeAsync(
                owner,
                exception.Message,
                rollbackInstallations,
                rollbackSelectedGame);
        }
    }

    /// <summary>
    ///     Restores the previous session after a failed change.
    /// </summary>
    /// <remarks>
    ///     The catalog needs no restoring: reading it is the last step that can fail, and it keeps its previous data then.
    /// </remarks>
    private void RollBackSession(LauncherPaths oldPaths, ColorsInfo oldColors)
    {
        _runtimeContext.RuntimePaths.SwitchActive(oldPaths);
        // Restoring the theme republishes it at application scope, so every open window rolls back with it.
        _runtimeContext.Colors = oldColors;
    }

    private async Task<bool> TryPersistSelectedGameAsync(
        SupportedGame game,
        LauncherInstallations rollbackInstallations,
        SupportedGame? rollbackSelectedGame,
        Window owner)
    {
        if (_preferencesService.Current.LastSelectedGame == game)
        {
            return true;
        }

        try
        {
            _preferencesService.Update(_preferencesService.Current with { LastSelectedGame = game });
            return true;
        }
        catch (LauncherPreferencesPersistenceException)
        {
            return await RejectSessionChangeAsync(
                owner,
                _stringLocalizer["SettingsSaveFailedDetails"],
                rollbackInstallations,
                rollbackSelectedGame);
        }
    }

    private void RollBackPreferences(
        LauncherInstallations installations,
        SupportedGame? selectedGame)
    {
        try
        {
            _preferencesService.Update(_preferencesService.Current with
            {
                Installations = installations,
                LastSelectedGame = selectedGame
            });
        }
        catch (LauncherPreferencesPersistenceException exception)
        {
            _logger.LogError(exception, "Could not restore the previous installation preferences.");
        }
    }

    private async Task<bool> CanChangeSessionAsync(Window owner)
    {
        await _packageActivityService.ReleasePausedDownloadAsync();

        if (!_launchCoordinator.IsLaunchInProgress &&
            !_launchCoordinator.HasActiveProcess &&
            !_launchCoordinator.IsPreparingLaunch &&
            !_packageActivityService.IsActive)
        {
            return true;
        }

        await _dialogService.ShowInfoAsync(
            new LauncherInfoDialogRequest(
                _stringLocalizer["GameSwitchBlockedTitle"],
                _stringLocalizer["GameSwitchBlockedDetails"]),
            owner);
        return false;
    }

    /// <summary>
    ///     Restores the previous preferences, then tells the user why the session did not change.
    /// </summary>
    /// <returns><see langword="false" />, for callers to return as the session change result.</returns>
    private async Task<bool> RejectSessionChangeAsync(
        Window owner,
        string details,
        LauncherInstallations rollbackInstallations,
        SupportedGame? rollbackSelectedGame)
    {
        RollBackPreferences(rollbackInstallations, rollbackSelectedGame);
        await _dialogService.ShowErrorAsync(
            new LauncherInfoDialogRequest(
                _stringLocalizer["GameSwitchFailedTitle"],
                string.Format(CultureInfo.CurrentCulture, _stringLocalizer["GameSwitchFailedDetails"], details)),
            owner);
        return false;
    }
}

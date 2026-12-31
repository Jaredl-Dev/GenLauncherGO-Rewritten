using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using GenLauncherGO.Features.Integrity.Views;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Packages;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Runtime;
using Microsoft.Extensions.Logging;

namespace GenLauncherGO.Features.Integrity.Resolution;

/// <summary>
///     Coordinates launch content integrity review, repair, and snapshot workflows for the launcher.
/// </summary>
internal sealed class LaunchContentIntegrityCoordinator
{
    private readonly ILogger<LaunchContentIntegrityCoordinator> _logger;
    private readonly LauncherPackageActivityService _packageActivityService;
    private readonly ILaunchContentIntegrityResolutionService _resolutionService;
    private readonly LauncherRuntimePathContext _runtimePaths;
    private readonly ILauncherStringLocalizer _stringLocalizer;

    public LaunchContentIntegrityCoordinator(
        ILaunchContentIntegrityResolutionService resolutionService,
        LauncherRuntimePathContext runtimePaths,
        LauncherPackageActivityService packageActivityService,
        ILauncherStringLocalizer stringLocalizer,
        ILogger<LaunchContentIntegrityCoordinator> logger)
    {
        _resolutionService = resolutionService ?? throw new ArgumentNullException(nameof(resolutionService));
        _runtimePaths = runtimePaths ?? throw new ArgumentNullException(nameof(runtimePaths));
        _packageActivityService =
            packageActivityService ?? throw new ArgumentNullException(nameof(packageActivityService));
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Verifies active launch content and resolves user-approved issues before launch.
    /// </summary>
    public async Task<bool> EnsureReadyToLaunchAsync(
        IReadOnlyList<LauncherContentVersion> activeVersions,
        IReadOnlyList<ModificationViewModel> activeProgressTargets,
        Window owner)
    {
        ArgumentNullException.ThrowIfNull(activeVersions);
        ArgumentNullException.ThrowIfNull(activeProgressTargets);
        ArgumentNullException.ThrowIfNull(owner);

        IntegrityResolutionProgress resolutionProgress = new(
            activeProgressTargets,
            _stringLocalizer,
            Dispatcher.UIThread);
        CancellationToken cancellationToken = CancellationToken.None;
        LauncherPaths launcherPaths = _runtimePaths.ActivePaths;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            LaunchContentIntegrityVerificationResult verification;
            try
            {
                verification = await _resolutionService.VerifyAsync(
                    launcherPaths,
                    activeVersions,
                    cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Active launch content verification failed.");
                await ShowBlockedVerificationDialogAsync(owner, exception.Message);
                return false;
            }

            ContentIntegrityReport report = verification.Report;
            IReadOnlyList<LaunchContentIntegrityTargetContext> contexts = verification.TargetContexts;
            if (!report.HasIssues)
            {
                return true;
            }

            try
            {
                if (await _resolutionService.InitializeUntrackedManagedContentAsync(
                        verification,
                        cancellationToken))
                {
                    continue;
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to initialize managed remote content integrity.");
                await ShowBlockedVerificationDialogAsync(owner, exception.Message);
                return false;
            }

            bool resolutionConfirmed = await ShowReviewAsync(report, owner);

            if (!resolutionConfirmed || report.HasBlockingIssues)
            {
                return false;
            }

            LauncherPackageActivityService.LauncherPackageActivityLease? activityLease = null;
            try
            {
                if (RequiresPackageActivity(report) &&
                    !_packageActivityService.TryBegin(
                        _stringLocalizer["LaunchVerificationRunning"],
                        out activityLease))
                {
                    await ShowBlockedVerificationDialogAsync(
                        owner,
                        _packageActivityService.ActiveDisplayName);
                    return false;
                }

                resolutionProgress.Begin(report, contexts);
                await _resolutionService.ResolveAsync(
                    verification,
                    resolutionProgress,
                    cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to resolve active launch content integrity issues.");
                await ShowBlockedVerificationDialogAsync(owner, exception.Message);
                return false;
            }
            finally
            {
                activityLease?.Dispose();
                resolutionProgress.Reset();
            }
        }

        await ShowBlockedVerificationDialogAsync(
            owner,
            _stringLocalizer["IntegrityRepeatedFailure"]);
        return false;
    }

    /// <summary>
    ///     Captures an integrity snapshot for a managed installed version.
    /// </summary>
    public async Task CaptureManagedInstallSnapshotAsync(LauncherContentVersion version)
    {
        if (version == null)
        {
            return;
        }

        try
        {
            await _resolutionService.CaptureManagedInstallSnapshotAsync(
                _runtimePaths.ActivePaths,
                version,
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Could not initialize the integrity snapshot for {ContentName}; launch verification will migrate it.",
                version.DisplayName);
        }
    }

    public bool IsManual(LauncherContentVersion version)
    {
        return version != null && version.EffectiveContentSourceKind == ContentSourceKind.Manual;
    }

    private Task ShowBlockedVerificationDialogAsync(Window owner, string message)
    {
        ContentIntegrityReport report = new(new[]
        {
            new ContentIntegrityIssue(
                "verification",
                "GenLauncherGO",
                ContentSourceKind.UnknownLegacy,
                IntegrityIssueKind.VerificationError,
                IntegrityIssueAction.Block,
                ".",
                message)
        });
        return ShowReviewAsync(report, owner);
    }

    private async Task<bool> ShowReviewAsync(ContentIntegrityReport report, Window owner)
    {
        IntegrityReviewDialog dialog = new(new IntegrityReviewViewModel(report, _stringLocalizer));
        bool confirmed = await AvaloniaDialog.ShowAsync(
            dialog,
            owner,
            () => dialog.ResolutionConfirmed);
        _logger.LogDebug(
            "Integrity review dialog completed with confirmed: {Confirmed}; issues: {IssueCount}.",
            confirmed,
            report.Issues.Count);
        return confirmed;
    }

    private static bool RequiresPackageActivity(ContentIntegrityReport report)
    {
        return report.Issues.Any(issue =>
            issue.Action is IntegrityIssueAction.Repair or IntegrityIssueAction.Redownload);
    }

    private sealed class IntegrityResolutionProgress : IProgress<LaunchContentIntegrityResolutionProgress>
    {
        private readonly HashSet<ModificationViewModel> _activeProgressTargets = [];

        private readonly Dispatcher _dispatcher;

        private readonly Dictionary<LauncherContentKey, ModificationViewModel> _progressTargetsByVersion;

        private readonly ILauncherStringLocalizer _stringLocalizer;

        private Dictionary<string, LaunchContentIntegrityTargetContext> _contextsByTargetId =
            new(StringComparer.Ordinal);

        public IntegrityResolutionProgress(
            IReadOnlyList<ModificationViewModel> activeProgressTargets,
            ILauncherStringLocalizer stringLocalizer,
            Dispatcher dispatcher)
        {
            _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _progressTargetsByVersion = activeProgressTargets
                .GroupBy(target => target.ActiveVersion.ContentKey)
                .ToDictionary(group => group.Key, group => group.First());
        }

        public void Report(LaunchContentIntegrityResolutionProgress value)
        {
            RunOnDispatcher(() => ReportOnDispatcher(value));
        }

        public void Begin(
            ContentIntegrityReport report,
            IReadOnlyList<LaunchContentIntegrityTargetContext> contexts)
        {
            RunOnDispatcher(() =>
            {
                _contextsByTargetId = contexts.ToDictionary(
                    context => context.Target.Id,
                    StringComparer.Ordinal);

                var affectedTargetIds = report.Issues
                    .Where(issue => issue.Action != IntegrityIssueAction.Block)
                    .Select(issue => issue.TargetId)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (LaunchContentIntegrityTargetContext context in contexts
                             .Where(context => affectedTargetIds.Contains(context.Target.Id)))
                {
                    Begin(context);
                }
            });
        }

        public void Reset()
        {
            RunOnDispatcher(() =>
            {
                foreach (ModificationViewModel progressTarget in _activeProgressTargets.ToList())
                {
                    progressTarget.CompleteIntegrityProgress();
                }

                _activeProgressTargets.Clear();
                _contextsByTargetId.Clear();
            });
        }

        /// <summary>
        ///     Applies a progress update on the dispatcher that owns the bound UI targets.
        /// </summary>
        private void ReportOnDispatcher(LaunchContentIntegrityResolutionProgress value)
        {
            if (!_contextsByTargetId.TryGetValue(value.TargetId, out LaunchContentIntegrityTargetContext? context))
            {
                return;
            }

            ModificationViewModel? progressTarget = FindProgressTarget(context);
            if (progressTarget == null)
            {
                return;
            }

            Report(progressTarget, value.PackageProgress);
        }

        private void Begin(LaunchContentIntegrityTargetContext context)
        {
            ModificationViewModel? progressTarget = FindProgressTarget(context);
            if (progressTarget == null)
            {
                return;
            }

            _activeProgressTargets.Add(progressTarget);
            progressTarget.BeginIntegrityProgress(_stringLocalizer["Preparing"]);
        }

        private ModificationViewModel? FindProgressTarget(LaunchContentIntegrityTargetContext context)
        {
            _progressTargetsByVersion.TryGetValue(context.Version.ContentKey,
                out ModificationViewModel? progressTarget);
            return progressTarget;
        }

        private void Report(ModificationViewModel progressTarget, PackageUpdateProgress progress)
        {
            if (!PackageProgressTextFormatter.TryFormat(
                    progress,
                    _stringLocalizer,
                    out string message,
                    out int percentage))
            {
                return;
            }

            progressTarget.ReportIntegrityProgress(message, percentage);
        }

        /// <summary>
        ///     Runs an action on the dispatcher that owns the bound UI targets.
        /// </summary>
        private void RunOnDispatcher(Action action)
        {
            if (_dispatcher.CheckAccess())
            {
                action();
                return;
            }

            _dispatcher.Invoke(action);
        }
    }
}

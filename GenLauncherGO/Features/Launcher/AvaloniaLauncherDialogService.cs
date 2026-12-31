using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using GenLauncherGO.Features.Integrity;
using GenLauncherGO.Features.Integrity.Views;
using GenLauncherGO.Features.Launcher.Views;
using GenLauncherGO.Features.Mods;
using GenLauncherGO.Features.Mods.Import;
using GenLauncherGO.Features.Mods.Views;
using GenLauncherGO.Features.Updating;
using GenLauncherGO.Shared.Dialogs;
using GenLauncherGO.Shared.Dialogs.Views;
using GenLauncherGO.Shared.Localization;
using GenLauncherGO.Shared.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Features.Launcher;

internal sealed class AvaloniaLauncherDialogService : ILauncherDialogService
{
    private readonly ILogger<AddModificationViewModel> _addModificationLogger;

    private readonly ILauncherContentCatalog _catalog;

    private readonly ILogger<AvaloniaLauncherDialogService> _logger;

    private readonly ManagedPackageSourceResolver _packageSizeResolver;

    private readonly ILauncherShellService _shellService;

    private readonly ILauncherStringLocalizer _stringLocalizer;

    public AvaloniaLauncherDialogService(
        ILauncherStringLocalizer stringLocalizer,
        ILauncherContentCatalog catalog,
        ManagedPackageSourceResolver packageSizeResolver,
        ILauncherShellService shellService,
        ILogger<AvaloniaLauncherDialogService>? logger = null,
        ILogger<AddModificationViewModel>? addModificationLogger = null)
    {
        _stringLocalizer = stringLocalizer ?? throw new ArgumentNullException(nameof(stringLocalizer));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _packageSizeResolver = packageSizeResolver ?? throw new ArgumentNullException(nameof(packageSizeResolver));
        _shellService = shellService ?? throw new ArgumentNullException(nameof(shellService));
        _logger = logger ?? NullLogger<AvaloniaLauncherDialogService>.Instance;
        _addModificationLogger = addModificationLogger ?? NullLogger<AddModificationViewModel>.Instance;
    }

    public Task ShowInfoAsync(LauncherInfoDialogRequest request, Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        _logger.LogDebug("Showing launcher info dialog {DialogTitle}.", request.MainMessage);
        return ShowInfoDialogAsync(request, InfoDialogKind.Info, owner);
    }

    public Task<bool> ShowInfoActionAsync(
        LauncherInfoDialogRequest request,
        string actionText,
        Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionText);

        _logger.LogDebug("Showing launcher info action dialog {DialogTitle}.", request.MainMessage);
        return ShowInfoDialogAsync(
            request,
            InfoDialogKind.InfoAction,
            owner,
            actionText: actionText);
    }

    public async Task<bool?> ShowInfoChoiceAsync(
        LauncherInfoDialogRequest request,
        string primaryActionText,
        string secondaryActionText,
        Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryActionText);
        ArgumentException.ThrowIfNullOrWhiteSpace(secondaryActionText);

        _logger.LogDebug("Showing launcher choice dialog {DialogTitle}.", request.MainMessage);
        InfoWindow dialog = CreateInfoWindow(
            request,
            InfoDialogKind.Choice,
            actionText: primaryActionText,
            secondaryActionText: secondaryActionText);
        bool? choice = await AvaloniaDialog.ShowAsync(dialog, owner, () => dialog.ViewModel.DialogResult);
        _logger.LogDebug(
            "Launcher choice dialog {DialogTitle} completed with choice: {Choice}.",
            request.MainMessage,
            choice);
        return choice;
    }

    public Task ShowErrorAsync(LauncherInfoDialogRequest request, Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        _logger.LogDebug("Showing launcher error dialog {DialogTitle}.", request.MainMessage);
        return ShowInfoDialogAsync(request, InfoDialogKind.Error, owner);
    }

    public async Task<bool> ShowWarningConfirmationAsync(
        LauncherInfoDialogRequest request,
        string? continueText = null,
        Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        bool confirmed = await ShowInfoDialogAsync(
            request,
            InfoDialogKind.WarningConfirmation,
            owner,
            continueText ?? _stringLocalizer["Continue"]);
        _logger.LogDebug(
            "Launcher warning confirmation {DialogTitle} completed with confirmed: {Confirmed}.",
            request.MainMessage,
            confirmed);
        return confirmed;
    }

    public async Task<string?> ShowModificationSelectionAsync(
        IReadOnlyList<string> modificationNames,
        Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(modificationNames);

        using AddModificationViewModel viewModel = new(
            modificationNames,
            _catalog,
            _packageSizeResolver,
            _stringLocalizer,
            _addModificationLogger);
        AddModificationWindow dialog = new(viewModel);

        Task metadataLoadingTask = viewModel.LoadMetadataAsync();
        bool accepted;
        try
        {
            accepted = await AvaloniaDialog.ShowAsync(
                dialog,
                owner,
                () => dialog.ViewModel.DialogResult == true);
        }
        finally
        {
            viewModel.CancelMetadataLoading();
            await metadataLoadingTask;
        }

        if (!accepted)
        {
            _logger.LogDebug(
                "Repository modification selection dialog was canceled. Available options: {ModificationCount}.",
                modificationNames.Count);
            return null;
        }

        _logger.LogDebug(
            "Repository modification selection dialog selected {ModificationName}.",
            dialog.SelectedModificationName);
        return dialog.SelectedModificationName;
    }

    public async Task<ManualModificationDialogResult?> ShowManualModificationImportAsync(
        IReadOnlyList<string> files,
        Func<string, string?> getNameRefusal,
        Func<string, string, bool> isVersionInstalled,
        Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(files);

        ManualAddModificationWindow dialog = new(
            new ManualAddModificationViewModel(
                new List<string>(files),
                getNameRefusal,
                isVersionInstalled,
                _stringLocalizer,
                this));

        if (!await AvaloniaDialog.ShowAsync(
                dialog,
                owner,
                () => dialog.ViewModel.DialogResult == true))
        {
            _logger.LogDebug("Manual modification import dialog was canceled.");
            return null;
        }

        _logger.LogDebug("Manual modification import dialog produced an import request.");
        return dialog.ImportResult;
    }

    public async Task<bool> ShowIntegrityReviewAsync(
        ContentIntegrityReport report,
        Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(report);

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

    private Task<bool> ShowInfoDialogAsync(
        LauncherInfoDialogRequest request,
        InfoDialogKind kind,
        Window? owner,
        string? continueText = null,
        string? actionText = null)
    {
        InfoWindow dialog = CreateInfoWindow(request, kind, continueText, actionText);
        return AvaloniaDialog.ShowAsync(dialog, owner, () => dialog.Accepted);
    }

    private InfoWindow CreateInfoWindow(
        LauncherInfoDialogRequest request,
        InfoDialogKind kind,
        string? continueText = null,
        string? actionText = null,
        string? secondaryActionText = null)
    {
        string cancelText = request.CancelText ??
                            (kind == InfoDialogKind.InfoAction
                                ? _stringLocalizer["Ok"]
                                : _stringLocalizer["Cancel"]);
        return new InfoWindow(
            request,
            kind,
            continueText,
            cancelText,
            actionText,
            secondaryActionText,
            _shellService.OpenUri);
    }
}

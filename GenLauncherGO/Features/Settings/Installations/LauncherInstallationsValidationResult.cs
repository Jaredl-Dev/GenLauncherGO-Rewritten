using GenLauncherGO.Shared.IO;
using GenLauncherGO.Shared.Runtime;

namespace GenLauncherGO.Features.Settings.Installations;

/// <summary>
///     Describes each game's validation outcome and whether the two installations can be used together.
/// </summary>
internal sealed record LauncherInstallationsValidationResult
{
    private LauncherInstallationsValidationResult(
        GameInstallationValidationResult generalsValidation,
        GameInstallationValidationResult zeroHourValidation,
        bool hasOverlappingPaths,
        LauncherInstallations? validInstallations)
    {
        GeneralsValidation = generalsValidation;
        ZeroHourValidation = zeroHourValidation;
        HasOverlappingPaths = hasOverlappingPaths;
        ValidInstallations = validInstallations;
    }

    private GameInstallationValidationResult GeneralsValidation { get; }

    private GameInstallationValidationResult ZeroHourValidation { get; }

    public bool HasOverlappingPaths { get; }

    /// <summary>
    ///     Gets the canonical paths of the whole set, or <see langword="null" /> when the set cannot be used.
    /// </summary>
    public LauncherInstallations? ValidInstallations { get; }

    /// <summary>
    ///     Judges the installation set as a whole from each game's own outcome.
    ///     Empty paths remain optional, but every nonempty path must be valid, at least one installation must remain,
    ///     and the two games must not resolve to overlapping physical directory trees.
    /// </summary>
    public static LauncherInstallationsValidationResult Create(
        LauncherInstallations installations,
        GameInstallationValidationResult generals,
        GameInstallationValidationResult zeroHour)
    {
        string? enteredGeneralsPath = installations.Generals?.Trim();
        string? enteredZeroHourPath = installations.ZeroHour?.Trim();
        bool hasGeneralsPath = !string.IsNullOrEmpty(enteredGeneralsPath);
        bool hasZeroHourPath = !string.IsNullOrEmpty(enteredZeroHourPath);
        bool hasInvalidNonemptyPath =
            (hasGeneralsPath && !generals.IsValid) ||
            (hasZeroHourPath && !zeroHour.IsValid);
        bool hasOverlappingEnteredPaths =
            hasGeneralsPath &&
            hasZeroHourPath &&
            LexicalPath.AreOverlapping(enteredGeneralsPath, enteredZeroHourPath);
        bool hasOverlappingCanonicalPaths =
            generals.IsValid &&
            zeroHour.IsValid &&
            LexicalPath.AreOverlapping(generals.CanonicalPath, zeroHour.CanonicalPath);
        bool hasOverlappingPaths = hasOverlappingEnteredPaths || hasOverlappingCanonicalPaths;
        bool isValid = !hasInvalidNonemptyPath &&
                       !hasOverlappingPaths &&
                       (generals.IsValid || zeroHour.IsValid);

        return new LauncherInstallationsValidationResult(
            generals,
            zeroHour,
            hasOverlappingPaths,
            isValid
                ? new LauncherInstallations { Generals = generals.CanonicalPath, ZeroHour = zeroHour.CanonicalPath }
                : null);
    }

    public GameInstallationValidationResult GetValidation(SupportedGame game)
    {
        return PerGame.Select(game, GeneralsValidation, ZeroHourValidation);
    }

    /// <summary>
    ///     Gets the localization key that explains one game's outcome. Overlapping folders take precedence because they
    ///     make both selections unusable.
    /// </summary>
    /// <remarks>
    ///     Failure messages name the game's folder because a failed game switch shows them without that game's setup card.
    /// </remarks>
    public string GetStatusMessageKey(SupportedGame game)
    {
        if (HasOverlappingPaths)
        {
            return "OverlappingGameFolders";
        }

        GameInstallationValidationResult validation = GetValidation(game);
        return validation.Failure switch
        {
            GameInstallationValidationFailure.None => PerGame.Select(
                game,
                "ValidGeneralsInstallation",
                "ValidZeroHourInstallation"),
            GameInstallationValidationFailure.PathMissing => PerGame.Select(
                game,
                "ChooseGeneralsFolder",
                "ChooseZeroHourFolder"),
            GameInstallationValidationFailure.DirectoryNotFound => PerGame.Select(
                game,
                "GeneralsFolderNotFound",
                "ZeroHourFolderNotFound"),
            GameInstallationValidationFailure.LauncherLocationOverlapsGame => PerGame.Select(
                game,
                "GeneralsFolderContainsLauncher",
                "ZeroHourFolderContainsLauncher"),
            GameInstallationValidationFailure.GameArchivesNotFound => PerGame.Select(
                game,
                "MissingGeneralsGameFiles",
                "MissingZeroHourGameFiles"),
            _ => PerGame.Select(
                game,
                "GeneralsFolderUnavailable",
                "ZeroHourFolderUnavailable")
        };
    }
}

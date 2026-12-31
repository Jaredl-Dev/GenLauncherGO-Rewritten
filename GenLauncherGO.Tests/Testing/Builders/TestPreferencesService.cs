using System.IO;
using GenLauncherGO.Features.Settings;
using GenLauncherGO.Shared.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenLauncherGO.Tests.Testing.Builders;

/// <summary>
///     Builds the real preferences service over a file the test owns.
/// </summary>
internal static class TestPreferencesService
{
    private const string FileName = "LauncherPreferences.yaml";

    /// <summary>
    ///     Loads preferences from a file, which does not have to exist.
    /// </summary>
    public static PreferencesService Load(string filePath)
    {
        AtomicFileWriter fileWriter = new();
        return new PreferencesService(
            new YamlDocumentStore<LauncherPreferencesSchemaDocument>(
                filePath,
                fileWriter,
                NullLogger<YamlDocumentStore<LauncherPreferencesSchemaDocument>>.Instance),
            new YamlDocumentStore<LauncherPreferencesDocument>(
                filePath,
                fileWriter,
                NullLogger<YamlDocumentStore<LauncherPreferencesDocument>>.Instance),
            new YamlDocumentStore<LegacyLauncherPreferencesDocument>(
                filePath,
                fileWriter,
                NullLogger<YamlDocumentStore<LegacyLauncherPreferencesDocument>>.Instance));
    }

    /// <summary>
    ///     Loads the preferences saved in the test's folder.
    /// </summary>
    public static PreferencesService Load(TestDirectory directory)
    {
        return Load(directory.GetPath(FileName));
    }

    /// <summary>
    ///     Saves preferences in the test's folder and returns the service that owns them.
    /// </summary>
    public static PreferencesService Create(TestDirectory directory, LauncherPreferences preferences)
    {
        PreferencesService service = Load(directory);
        service.Update(preferences);
        return service;
    }

    /// <summary>
    ///     Builds default preferences for a test that never saves them. Saving fails, because the file would have to be
    ///     inside this assembly's own file, so a test that does save must bring its own folder.
    /// </summary>
    public static PreferencesService CreateDefault()
    {
        return Load(Path.Combine(typeof(TestPreferencesService).Assembly.Location, FileName));
    }

    /// <summary>
    ///     Keeps the preferences file open, so saving fails until the handle is disposed.
    /// </summary>
    public static FileStream BlockSaving(TestDirectory directory)
    {
        return new FileStream(directory.GetPath(FileName), FileMode.Open, FileAccess.Read, FileShare.Read);
    }
}

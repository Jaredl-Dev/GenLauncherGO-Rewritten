using System;
using GenLauncherGO.Shared.Persistence;

namespace GenLauncherGO.Features.Settings;

/// <summary>
///     Persists launcher preferences as a standalone YAML document.
/// </summary>
internal sealed class PreferencesService
{
    private readonly YamlDocumentStore<LauncherPreferencesDocument> _documentStore;

    private readonly YamlDocumentStore<LegacyLauncherPreferencesDocument> _legacyDocumentStore;
    private readonly YamlDocumentStore<LauncherPreferencesSchemaDocument> _schemaDocumentStore;

    private bool _loadedPreferencesNeedSaving;

    public PreferencesService(
        YamlDocumentStore<LauncherPreferencesSchemaDocument> schemaDocumentStore,
        YamlDocumentStore<LauncherPreferencesDocument> documentStore,
        YamlDocumentStore<LegacyLauncherPreferencesDocument> legacyDocumentStore)
    {
        _schemaDocumentStore = schemaDocumentStore;
        _documentStore = documentStore;
        _legacyDocumentStore = legacyDocumentStore;
        Current = LoadPreferences();
    }

    /// <summary>
    ///     Occurs after launcher preferences have changed.
    /// </summary>
    public event EventHandler<LauncherPreferences>? PreferencesChanged;

    /// <summary>
    ///     Gets the current launcher preferences.
    /// </summary>
    public LauncherPreferences Current { get; private set; }

    /// <summary>
    ///     Persists the supplied launcher preferences and publishes the updated state.
    /// </summary>
    /// <exception cref="LauncherPreferencesPersistenceException">
    ///     Thrown when the requested preferences cannot be persisted. In that case,
    ///     <see cref="Current" /> and <see cref="PreferencesChanged" /> remain unchanged.
    /// </exception>
    public void Update(LauncherPreferences preferences)
    {
        LauncherPreferences normalizedPreferences = LauncherPreferencesDocumentMapper.Normalize(preferences);
        if (normalizedPreferences == Current)
        {
            return;
        }

        SavePreferences(normalizedPreferences);

        Current = normalizedPreferences;
        PreferencesChanged?.Invoke(this, Current);
    }

    /// <summary>
    ///     Saves the preferences that loading converted from an older format or reset, and does nothing otherwise.
    /// </summary>
    /// <remarks>
    ///     Loading never writes, so startup can confirm the launcher's location and folder access before the
    ///     preferences file is touched.
    /// </remarks>
    /// <exception cref="LauncherPreferencesPersistenceException">
    ///     Thrown when the loaded preferences cannot be persisted.
    /// </exception>
    public void PersistLoadedPreferences()
    {
        if (_loadedPreferencesNeedSaving)
        {
            SavePreferences(Current);
        }
    }

    private LauncherPreferences LoadPreferences()
    {
        if (!_schemaDocumentStore.DocumentExists)
        {
            return new LauncherPreferences();
        }

        LauncherPreferencesSchemaDocument schemaDocument = _schemaDocumentStore.Load(
            new LauncherPreferencesSchemaDocument { SchemaVersion = null });
        if (!schemaDocument.HasSchemaVersion || schemaDocument.SchemaVersion == 0)
        {
            return LoadLegacyPreferences();
        }

        if (schemaDocument.SchemaVersion != LauncherPreferencesDocument.CurrentSchemaVersion)
        {
            return ResetPreferences();
        }

        LauncherPreferencesDocument document = _documentStore.Load(new LauncherPreferencesDocument());
        return document.SchemaVersion == LauncherPreferencesDocument.CurrentSchemaVersion
            ? LauncherPreferencesDocumentMapper.ToPreferences(document)
            : ResetPreferences();
    }

    private LauncherPreferences LoadLegacyPreferences()
    {
        LegacyLauncherPreferencesDocument legacyDocument =
            _legacyDocumentStore.Load(new LegacyLauncherPreferencesDocument());
        if (!legacyDocument.HasKnownValues)
        {
            return ResetPreferences();
        }

        _loadedPreferencesNeedSaving = true;
        return LauncherPreferencesDocumentMapper.MigrateLegacyPreferences(legacyDocument);
    }

    private LauncherPreferences ResetPreferences()
    {
        _loadedPreferencesNeedSaving = true;
        return new LauncherPreferences();
    }

    private void SavePreferences(LauncherPreferences preferences)
    {
        try
        {
            _documentStore.Save(LauncherPreferencesDocumentMapper.ToDocument(preferences));
            _loadedPreferencesNeedSaving = false;
        }
        catch (Exception exception)
        {
            throw new LauncherPreferencesPersistenceException(exception);
        }
    }
}

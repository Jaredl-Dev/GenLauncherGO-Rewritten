using System;
using System.Collections.Generic;
using System.Linq;

namespace GenLauncherGO.Features.Launching;

/// <summary>
///     Updates game executable command-line arguments controlled by launcher settings.
/// </summary>
internal static class LauncherGameArgumentService
{
    /// <summary>
    ///     The argument that starts the game in windowed mode.
    /// </summary>
    public const string WindowedArgument = "-win";

    /// <summary>
    ///     The argument that skips the normal game startup sequence.
    /// </summary>
    public const string QuickStartArgument = "-quickstart";

    /// <summary>
    ///     The GeneralsOnline launcher switch that selects the game it opens on, <c>generals</c> or <c>zerohour</c>.
    /// </summary>
    /// <remarks>
    ///     The launcher handles its own <c>--</c> switches and forwards every other argument to the game client, ahead of
    ///     the <c>-setCwd</c> it adds for its own game folder.
    /// </remarks>
    public const string GeneralsOnlineGameArgument = "--game";

    /// <summary>
    ///     The GeneralsOnline client settings overlay that leaves out the community data patch for one launch.
    /// </summary>
    /// <remarks>
    ///     <c>-settings</c> layers inline JSON over the client's <c>settings.client.json</c> without saving it. Its
    ///     <c>data.include</c> replaces the pack list the launcher writes at every Play, and the relative <c>data</c>
    ///     entry loads every pack in the client's own <c>data</c> folder, so it keeps working across client updates. Any
    ///     other pack the launcher would add, such as a future map pack, is left out as well. Windows command-line
    ///     quoting hands the launcher the bare JSON, and the launcher quotes it again when it forwards it to the client.
    /// </remarks>
    public const string GeneralsOnlineWithoutCommunityDataPatchArgument = """
        -settings "{\"data\":{\"include\":[\"data\"]}}"
        """;

    /// <summary>
    ///     Adds or removes a command-line argument.
    /// </summary>
    public static string SetArgumentEnabled(string? arguments, string argument, bool enabled)
    {
        return enabled
            ? AddArgument(arguments, argument)
            : RemoveArgument(arguments, argument);
    }

    /// <summary>
    ///     Determines whether the argument string contains a standalone command-line argument.
    /// </summary>
    public static bool ContainsArgument(string? arguments, string argument)
    {
        EnsureArgument(argument);

        return EnumerateTokens(arguments)
            .Any(token => string.Equals(token.Value, argument, StringComparison.OrdinalIgnoreCase));
    }

    private static string AddArgument(string? arguments, string argument)
    {
        if (ContainsArgument(arguments, argument))
        {
            return arguments ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(arguments))
        {
            return argument;
        }

        return $"{arguments.Trim()} {argument}";
    }

    private static string RemoveArgument(string? arguments, string argument)
    {
        EnsureArgument(argument);

        if (string.IsNullOrWhiteSpace(arguments))
        {
            return string.Empty;
        }

        return string.Join(
            ' ',
            EnumerateTokens(arguments)
                .Where(token => !string.Equals(token.Value, argument, StringComparison.OrdinalIgnoreCase))
                .Select(token => token.Raw));
    }

    private static void EnsureArgument(string argument)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(argument);
    }

    /// <summary>
    ///     Enumerates whitespace-delimited command-line tokens while preserving quoted token text.
    /// </summary>
    private static IEnumerable<(string Raw, string Value)> EnumerateTokens(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            yield break;
        }

        int index = 0;
        while (index < arguments.Length)
        {
            while (index < arguments.Length && char.IsWhiteSpace(arguments[index]))
            {
                index++;
            }

            if (index >= arguments.Length)
            {
                yield break;
            }

            int start = index;
            bool isQuoted = arguments[index] == '"';
            bool inQuotes = isQuoted;
            if (isQuoted)
            {
                index++;
            }

            while (index < arguments.Length)
            {
                char current = arguments[index];
                if (current == '"')
                {
                    inQuotes = !inQuotes;
                    index++;
                    continue;
                }

                if (!inQuotes && char.IsWhiteSpace(current))
                {
                    break;
                }

                index++;
            }

            int end = index;
            string raw = arguments[start..end];
            string value = GetComparableTokenValue(raw, isQuoted);
            yield return (raw, value);
        }
    }

    private static string GetComparableTokenValue(string raw, bool isQuoted)
    {
        return isQuoted && raw.Length >= 2 && raw[^1] == '"'
            ? raw[1..^1]
            : raw;
    }
}

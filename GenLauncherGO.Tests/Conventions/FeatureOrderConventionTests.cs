using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace GenLauncherGO.Tests.Conventions;

public sealed partial class FeatureOrderConventionTests
{
    private static readonly string[] _featureOrder =
        ["Settings", "Mods", "Updating", "Integrity", "Launching", "Launcher", "Startup"];

    [Fact]
    public void Sources_UseOnlyFeaturesToTheirLeft()
    {
        List<string> wrongWayLinks = [];
        foreach (FileInfo source in TestAppProjectSources.Enumerate("*.cs")
                     .Concat(TestAppProjectSources.Enumerate("*.axaml")))
        {
            string path = Path.GetRelativePath(TestAppProjectSources.ProjectDirectory.FullName, source.FullName);
            string[] folders = path.Split(Path.DirectorySeparatorChar);
            if (folders[0] is not ("Features" or "Shared") || source.Name == "LauncherYamlContext.cs")
            {
                continue;
            }

            // Shared sits left of every feature, so it may use none.
            int position = folders[0] == "Shared" ? -1 : Array.IndexOf(_featureOrder, folders[1]);
            wrongWayLinks.AddRange(FeatureNamespace().Matches(File.ReadAllText(source.FullName))
                .Where(match => Array.IndexOf(_featureOrder, match.Groups[1].Value) > position)
                .Select(match => $"{path} uses {match.Groups[1].Value}")
                .Distinct());
        }

        wrongWayLinks.Should().BeEmpty();
    }

    [GeneratedRegex(@"\bGenLauncherGO\.Features\.(\w+)")]
    private static partial Regex FeatureNamespace();
}

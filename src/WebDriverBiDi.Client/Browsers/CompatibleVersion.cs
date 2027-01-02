// <copyright file="CompatibleVersion.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Client.Browsers;

/// <summary>
/// Chooses the driver version for a browser version that has no driver of its own, as a respin of Chrome for one
/// platform has none: the newest of the same build, and then of the same major version.
/// </summary>
internal static class CompatibleVersion
{
    /// <summary>
    /// Finds the version, among those available, that best matches a requested one.
    /// </summary>
    /// <param name="requested">The requested version.</param>
    /// <param name="available">The available versions.</param>
    /// <returns>The requested version if it is available, else the closest compatible one, or <see langword="null"/> if none is.</returns>
    public static string? FindClosest(string requested, IEnumerable<string> available)
    {
        List<string> versions = [.. available];
        if (versions.Find(version => version.Equals(requested, StringComparison.OrdinalIgnoreCase)) is string exact)
        {
            return exact;
        }

        if (!System.Version.TryParse(requested, out Version? parsedRequest))
        {
            return null;
        }

        // The highest version of the same build, or else of the same major version.
        CandidateVersion? sameBuild = null;
        CandidateVersion? sameMajor = null;
        foreach (string version in versions)
        {
            if (!System.Version.TryParse(version, out Version? parsed) || parsed.Major != parsedRequest.Major)
            {
                continue;
            }

            CandidateVersion candidate = new(version, parsed);
            if (sameMajor is null || parsed > sameMajor.Parsed)
            {
                sameMajor = candidate;
            }

            bool isSameBuild = parsed.Minor == parsedRequest.Minor && parsed.Build == parsedRequest.Build;
            if (isSameBuild && (sameBuild is null || parsed > sameBuild.Parsed))
            {
                sameBuild = candidate;
            }
        }

        return (sameBuild ?? sameMajor)?.Text;
    }

    private sealed record CandidateVersion(string Text, Version Parsed);
}

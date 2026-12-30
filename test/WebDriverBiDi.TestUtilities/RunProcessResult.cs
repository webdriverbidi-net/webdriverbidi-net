// <copyright file="RunProcessResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.TestUtilities;

public record RunProcessResult
{
    public string FileName { get; init; } = string.Empty;

    public int ExitCode { get; init; } = 0;

    public string StandardOutputConsoleContent { get; init; } = string.Empty;

    public string StandardErrorConsoleContent { get; init; } = string.Empty;

    /// <summary>
    /// Describes how the process ended and what it wrote, so that a failed assertion shows why it failed.
    /// </summary>
    /// <returns>The description of the result.</returns>
    public string Describe()
    {
        return $"'{this.FileName}' exited with code {this.ExitCode}.\nstdout:\n{this.StandardOutputConsoleContent}\nstderr:\n{this.StandardErrorConsoleContent}";
    }
}

// <copyright file="BrowsingContextInfoExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.BrowsingContext;

using WebDriverBiDi.BrowsingContext;

/// <summary>
/// Provides the properties that Firefox adds to <see cref="BrowsingContextInfo"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// A property is <see langword="null"/> if the browser did not send the value, or sent one that this package does not
/// know. The additional data holds whatever was sent. Firefox sends these values only when system access is allowed, by
/// setting the environment variable <c>MOZ_REMOTE_ALLOW_SYSTEM_ACCESS=1</c> for its process.
/// </remarks>
public static class BrowsingContextInfoExtensions
{
    extension(BrowsingContextInfo info)
    {
        /// <summary>
        /// Gets the name of the browsing context, which a page can set: <c>window.name</c>, or the <c>name</c> of its frame.
        /// </summary>
        public string? Name => AdditionalDataValues.Get(info.AdditionalData, "moz:name") as string;

        /// <summary>
        /// Gets the kind of the browsing context.
        /// </summary>
        public BrowsingContextScope? Scope => BrowsingContextScopeValues.Parse(AdditionalDataValues.Get(info.AdditionalData, "moz:scope"));
    }
}

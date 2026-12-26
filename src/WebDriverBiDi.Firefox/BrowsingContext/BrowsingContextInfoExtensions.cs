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
/// know. The additional data holds whatever was sent.
/// </remarks>
public static class BrowsingContextInfoExtensions
{
    extension(BrowsingContextInfo info)
    {
        /// <summary>
        /// Gets the name that Firefox gives the browsing context.
        /// </summary>
        public string? Name => AdditionalDataValues.Get(info.AdditionalData, "moz:name") as string;

        /// <summary>
        /// Gets the kind of the browsing context.
        /// </summary>
        public BrowsingContextScope? Scope => BrowsingContextScopeValues.Parse(AdditionalDataValues.Get(info.AdditionalData, "moz:scope"));
    }
}

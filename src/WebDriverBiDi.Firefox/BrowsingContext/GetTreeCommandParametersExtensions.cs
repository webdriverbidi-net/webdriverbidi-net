// <copyright file="GetTreeCommandParametersExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.BrowsingContext;

using WebDriverBiDi.BrowsingContext;

/// <summary>
/// Provides the properties that Firefox adds to <see cref="GetTreeCommandParameters"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// Setting a property to <see langword="null"/> removes its value, so that it is not sent.
/// </remarks>
public static class GetTreeCommandParametersExtensions
{
    extension(GetTreeCommandParameters parameters)
    {
        /// <summary>
        /// Gets or sets the kind of browsing contexts to get. When <see langword="null"/>, Firefox returns those that show
        /// pages. <see cref="BrowsingContextScope.Chrome"/> requires system access.
        /// Firefox rejects a command that sets both this property and <c>RootBrowsingContextId</c>.
        /// </summary>
        public BrowsingContextScope? Scope
        {
            get => BrowsingContextScopeValues.Parse(AdditionalDataValues.Get(parameters.AdditionalData, "moz:scope"));
            set => AdditionalDataValues.Set(parameters.AdditionalData, "moz:scope", value?.ToString().ToLowerInvariant());
        }
    }
}

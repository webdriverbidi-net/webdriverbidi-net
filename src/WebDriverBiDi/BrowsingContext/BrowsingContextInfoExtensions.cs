// <copyright file="BrowsingContextInfoExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

/// <summary>
/// Extension methods for <see cref="BrowsingContextInfo"/>.
/// </summary>
public static class BrowsingContextInfoExtensions
{
    /// <summary>
    /// Converts a received browsing context to the event data that its creation is reported with, so that a
    /// browsing context found by the <c>browsingContext.getTree</c> command can be handled by the same code
    /// as one reported by the <c>browsingContext.contextCreated</c> event.
    /// </summary>
    /// <param name="info">The received browsing context to convert.</param>
    /// <param name="parentId">
    /// The ID of the parent browsing context, used when <paramref name="info"/> does not carry one.
    /// </param>
    /// <returns>A <see cref="ContextCreatedEventArgs"/> describing the browsing context.</returns>
    /// <remarks>
    /// The protocol leaves the parent ID out of every browsing context in
    /// <see cref="BrowsingContextInfo.Children"/>, where the nesting gives it. Pass it as
    /// <paramref name="parentId"/> when converting one, or the result describes a top-level browsing context.
    /// <see cref="ContextCreatedEventArgs.HasPlannedNavigation"/> is <see langword="null"/>, because only the
    /// event reports it.
    /// </remarks>
    public static ContextCreatedEventArgs ToContextCreatedEventArgs(this BrowsingContextInfo info, string? parentId = null)
    {
        ContextCreatedEventData eventData = new()
        {
            BrowsingContextId = info.BrowsingContextId,
            ClientWindowId = info.ClientWindowId,
            OriginalOpenerId = info.OriginalOpenerId,
            Url = info.Url,
            UserContextId = info.UserContextId,
            ParentId = info.ParentId ?? parentId,
            Title = info.Title,
            SerializableChildren = info.SerializableChildren,
        };

        return new ContextCreatedEventArgs(eventData) { AdditionalData = info.AdditionalData };
    }
}

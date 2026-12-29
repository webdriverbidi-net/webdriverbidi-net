// <copyright file="SetFileDialogBehaviorCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the browser.setFileDialogBehavior command.
/// </summary>
public class SetFileDialogBehaviorCommandParameters : CommandParameters<SetFileDialogBehaviorCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetFileDialogBehaviorCommandParameters"/> class.
    /// </summary>
    public SetFileDialogBehaviorCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetFileDialogBehaviorCommandParameters"/>
    /// with the <see cref="FileDialogBehavior"/> property set to <see langword="null"/> to clear
    /// the file dialog behavior override at whichever scope the instance targets; the remote end keeps the
    /// setting of each scope separately, so one set at another scope stays in effect. Returns a new instance on each access to allow for
    /// modification of the properties without affecting other uses. Functionally equivalent to
    /// using the parameterless constructor, but provided as a named property to make the intent of
    /// clearing the override more explicit in code that uses this property.
    /// </summary>
    public static SetFileDialogBehaviorCommandParameters ResetFileDialogBehavior => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "browser.setFileDialogBehavior";

    /// <summary>
    /// Gets or sets the file dialog behavior for the browser.
    /// Setting the value to <see langword="null"/> resets the file dialog behavior to the default.
    /// </summary>
    [JsonPropertyName("fileDialogBehavior")]
    public FileDialogBehavior? FileDialogBehavior { get; set; }

    /// <summary>
    /// Gets the list of user contexts for which to set the file dialog behavior.
    /// </summary>
    /// <remarks>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </remarks>
    [JsonIgnore]
    public List<string> UserContextIds { get; } = [];

    /// <summary>
    /// Gets the list of user contexts for which to set the file dialog behavior, for serialization purposes.
    /// </summary>
    [JsonPropertyName("userContexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableUserContextIds
    {
        get
        {
            if (this.UserContextIds.Count == 0)
            {
                return null;
            }

            return this.UserContextIds;
        }
    }
}

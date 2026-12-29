// <copyright file="StackLimit.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.TestUtilities;

using System.Runtime.CompilerServices;

/// <summary>
/// Runs code where little stack remains.
/// </summary>
public static class StackLimit
{
    /// <summary>
    /// Runs an action with less stack remaining than <see cref="RuntimeHelpers.EnsureSufficientExecutionStack"/>
    /// requires, which is still enough to run an action that does not recurse deeply.
    /// </summary>
    /// <param name="action">The action to run.</param>
    /// <returns>The exception the action throws, or <see langword="null"/> if it throws none.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Exception? RecordException(Action action)
    {
        if (RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            Span<byte> usedStack = stackalloc byte[1024];
            Exception? exception = RecordException(action);

            // Using the block after the call keeps it on the stack during the call.
            usedStack.Clear();
            return exception;
        }

        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}

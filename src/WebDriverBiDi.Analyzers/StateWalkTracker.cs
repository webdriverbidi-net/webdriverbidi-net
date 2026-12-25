// <copyright file="StateWalkTracker.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// What one walk of a member body keeps beside the state of the path it is on: the state at each
/// <c>break</c> and <c>continue</c>, until the statement the jump leaves collects it, and what each loop leaves for
/// each state it has been entered with.
/// </summary>
/// <remarks>
/// The walks follow a member's statements in source order, forking the state at each branch and joining the
/// forks after it. A <c>break</c> or a <c>continue</c> carries the state it is reached with to somewhere other
/// than the end of its branch, so that state is recorded here and joined where the jump lands, after any
/// <c>finally</c> block the jump runs on its way. A <c>goto</c>
/// can land anywhere, so a member that contains one is not tracked at all.
/// </remarks>
internal sealed class StateWalkTracker
{
    private readonly SyntaxNode member;
    private readonly Dictionary<SyntaxNode, List<RecordedJump>> breakStates = [];
    private readonly Dictionary<SyntaxNode, List<RecordedJump>> continueStates = [];
    private readonly Dictionary<string, Dictionary<string, bool>> loopExitStates = [];
    private bool? containsGoto;

    /// <summary>
    /// Initializes a new instance of the <see cref="StateWalkTracker"/> class.
    /// </summary>
    /// <param name="member">The member whose body is walked.</param>
    internal StateWalkTracker(SyntaxNode member)
    {
        this.member = member;
    }

    /// <summary>
    /// Gets a value indicating whether the member's body contains a <c>goto</c>, in which case the order its
    /// statements run in is not the order the walk visits them in, and nothing in it can be tracked.
    /// </summary>
    internal bool ContainsGoto => this.containsGoto ??= AnalyzerSymbolHelpers.GetBodyDescendantNodes(this.member).Any(node => node is GotoStatementSyntax);

    /// <summary>
    /// Records the state a <c>break</c> or a <c>continue</c> is reached with, for the statement it leaves.
    /// </summary>
    /// <param name="jump">The <c>break</c> or <c>continue</c> statement.</param>
    /// <param name="state">The state at the jump, which is copied.</param>
    internal void RecordJump(StatementSyntax jump, Dictionary<string, bool> state)
    {
        // A break leaves the nearest loop or switch statement, and a continue the nearest loop. Code that does
        // not compile can have neither.
        bool isBreak = jump is BreakStatementSyntax;
        SyntaxNode? target = jump.Ancestors().FirstOrDefault(ancestor => AnalyzerSymbolHelpers.IsLoop(ancestor) || (isBreak && ancestor is SwitchStatementSyntax));
        if (target is null)
        {
            return;
        }

        Dictionary<SyntaxNode, List<RecordedJump>> jumpStates = isBreak ? this.breakStates : this.continueStates;
        if (!jumpStates.TryGetValue(target, out List<RecordedJump>? jumps))
        {
            jumps = [];
            jumpStates[target] = jumps;
        }

        jumps.Add(new RecordedJump(jump, new Dictionary<string, bool>(state)));
    }

    /// <summary>
    /// Gets the states recorded at each <c>break</c> and <c>continue</c> that leaves a <c>try</c> statement, and
    /// so runs its <c>finally</c> block on the way, for the caller to walk that block from. Each is given once.
    /// </summary>
    /// <param name="tryStatement">The <c>try</c> statement, whose blocks have been walked.</param>
    /// <returns>The states, which the caller updates in place.</returns>
    internal List<Dictionary<string, bool>> GetStatesOfJumpsLeaving(TryStatementSyntax tryStatement)
    {
        List<Dictionary<string, bool>> states = [];
        // A loop or a switch inside the statement has collected its own jumps by now, so every jump still recorded
        // lands on a statement around this one, and leaves it when it is written inside it.
        foreach (RecordedJump jump in this.breakStates.Values.Concat(this.continueStates.Values).SelectMany(jumps => jumps))
        {
            if (tryStatement.Span.Contains(jump.Jump.Span) && jump.FinallyBlocksRun.Add(tryStatement))
            {
                states.Add(jump.State);
            }
        }

        return states;
    }

    /// <summary>
    /// Takes the states recorded at each <c>break</c> that leaves a loop or a <c>switch</c> statement since they
    /// were last taken.
    /// </summary>
    /// <param name="statement">The loop or <c>switch</c> statement.</param>
    /// <returns>The state at each <c>break</c>, which are ways out of the statement.</returns>
    internal List<Dictionary<string, bool>> TakeBreakStates(SyntaxNode statement)
    {
        return Take(this.breakStates, statement);
    }

    /// <summary>
    /// Takes the states recorded at each <c>continue</c> of a loop since they were last taken.
    /// </summary>
    /// <param name="loop">The loop statement.</param>
    /// <returns>The state at each <c>continue</c>, which are ways to the end of the loop's body.</returns>
    internal List<Dictionary<string, bool>> TakeContinueStates(SyntaxNode loop)
    {
        return Take(this.continueStates, loop);
    }

    /// <summary>
    /// Gets a key naming a loop together with the state it is entered with, which is all that what it leaves depends on.
    /// </summary>
    /// <param name="loopBody">The body of the loop.</param>
    /// <param name="state">The state on entry to the loop, after whatever runs before its first iteration.</param>
    /// <returns>The key.</returns>
    internal static string GetLoopEntryKey(StatementSyntax loopBody, Dictionary<string, bool> state)
    {
        // An identifier holds neither separator.
        IEnumerable<string> entries = state.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => entry.Key + (entry.Value ? "+" : "-"));
        return loopBody.SpanStart + ":" + string.Join(";", entries);
    }

    /// <summary>
    /// Replaces a state with what a loop left when it was last walked from it, if it has been.
    /// </summary>
    /// <param name="entryKey">The key from <see cref="GetLoopEntryKey"/>.</param>
    /// <param name="state">The state on entry to the loop, replaced by the state after it.</param>
    /// <returns><see langword="true"/> if the loop has been walked from this state; otherwise <see langword="false"/>.</returns>
    internal bool TryRestoreLoopExit(string entryKey, Dictionary<string, bool> state)
    {
        if (!this.loopExitStates.TryGetValue(entryKey, out Dictionary<string, bool>? exitState))
        {
            return false;
        }

        state.Clear();
        foreach (KeyValuePair<string, bool> entry in exitState)
        {
            state[entry.Key] = entry.Value;
        }

        return true;
    }

    /// <summary>
    /// Records what a loop leaves when it is entered with a state.
    /// </summary>
    /// <param name="entryKey">The key from <see cref="GetLoopEntryKey"/>.</param>
    /// <param name="exitState">The state after the loop, which is copied.</param>
    internal void SaveLoopExit(string entryKey, Dictionary<string, bool> exitState)
    {
        this.loopExitStates[entryKey] = new Dictionary<string, bool>(exitState);
    }

    private static List<Dictionary<string, bool>> Take(Dictionary<SyntaxNode, List<RecordedJump>> jumpStates, SyntaxNode target)
    {
        if (!jumpStates.TryGetValue(target, out List<RecordedJump>? jumps))
        {
            return [];
        }

        jumpStates.Remove(target);
        return jumps.Select(jump => jump.State).ToList();
    }

    private sealed class RecordedJump
    {
        internal RecordedJump(StatementSyntax jump, Dictionary<string, bool> state)
        {
            this.Jump = jump;
            this.State = state;
        }

        internal StatementSyntax Jump { get; }

        internal Dictionary<string, bool> State { get; }

        // The try statements whose finally block has been applied to the state.
        internal HashSet<SyntaxNode> FinallyBlocksRun { get; } = [];
    }
}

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
/// <c>break</c> and <c>continue</c>, until the statement the jump leaves collects it, and what each loop and
/// <c>finally</c> block leaves for each state it has been entered with.
/// </summary>
/// <remarks>
/// The walks follow a member's statements in source order, forking the state at each branch and joining the
/// forks after it. A <c>break</c> or a <c>continue</c> carries the state it is reached with to somewhere other
/// than the end of its branch, so that state is recorded here and joined where the jump lands, after any
/// <c>finally</c> block the jump runs on its way. A <c>goto</c>
/// can land anywhere, so a member that contains one is not walked at all, and neither is one nested too deeply.
/// </remarks>
internal sealed class StateWalkTracker
{
    // The walks call themselves for each construct inside another, and overflow the stack at several times this depth.
    private const int MaximumNesting = 100;

    private readonly SyntaxNode member;
    private readonly Dictionary<SyntaxNode, List<RecordedJump>> breakStates = [];
    private readonly Dictionary<SyntaxNode, List<RecordedJump>> continueStates = [];
    private readonly Dictionary<string, Dictionary<string, bool>> exitStates = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="StateWalkTracker"/> class.
    /// </summary>
    /// <param name="member">The member whose body is walked.</param>
    internal StateWalkTracker(SyntaxNode member)
    {
        this.member = member;
    }

    /// <summary>
    /// Gets the statements of the member's body for a walk to follow: none where it contains a <c>goto</c>, since the
    /// order its statements run in is then not the order the walk visits them in, or where it is nested so deeply that
    /// the walk would overflow the stack.
    /// </summary>
    /// <returns>The top-level statements of the body.</returns>
    internal IEnumerable<StatementSyntax> GetStatementsToWalk()
    {
        return this.IsWalkable() ? AnalyzerSymbolHelpers.GetTopLevelStatements(this.member) : [];
    }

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
    /// Finds what a <c>finally</c> block leaves on each way out of its statement that goes on to other code: the
    /// statement completing, and each <c>break</c> and <c>continue</c> that leaves it.
    /// </summary>
    /// <param name="tryStatement">The <c>try</c> statement, whose other blocks have been walked.</param>
    /// <param name="finallyBlock">The <c>finally</c> block of the statement.</param>
    /// <param name="completionState">The state the statement completes with, updated in place.</param>
    /// <param name="walk">Walks the block from a state, updating it in place, without reporting.</param>
    internal void ApplyFinallyBlock(TryStatementSyntax tryStatement, BlockSyntax finallyBlock, Dictionary<string, bool> completionState, Action<Dictionary<string, bool>> walk)
    {
        // The block is walked once for each state, or nested blocks would be walked twice as often at each level.
        foreach (Dictionary<string, bool> state in this.GetStatesOfJumpsLeaving(tryStatement).Prepend(completionState))
        {
            string entryKey = GetEntryKey(finallyBlock, state);
            if (!this.TryRestoreExit(entryKey, state))
            {
                walk(state);
                this.SaveExit(entryKey, state);
            }
        }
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
    /// Gets a key naming a loop or a <c>finally</c> block together with the state it is entered with, which is all that
    /// what it leaves depends on.
    /// </summary>
    /// <param name="body">The body of the loop, or the <c>finally</c> block.</param>
    /// <param name="state">The state on entry, for a loop after whatever runs before its first iteration.</param>
    /// <returns>The key.</returns>
    internal static string GetEntryKey(StatementSyntax body, Dictionary<string, bool> state)
    {
        // An identifier holds neither separator.
        IEnumerable<string> entries = state.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => entry.Key + (entry.Value ? "+" : "-"));
        return body.SpanStart + ":" + string.Join(";", entries);
    }

    /// <summary>
    /// Replaces a state with what a loop or a <c>finally</c> block left when it was last walked from it, if it has been.
    /// </summary>
    /// <param name="entryKey">The key from <see cref="GetEntryKey"/>.</param>
    /// <param name="state">The state on entry, replaced by the state after it.</param>
    /// <returns><see langword="true"/> if it has been walked from this state; otherwise <see langword="false"/>.</returns>
    internal bool TryRestoreExit(string entryKey, Dictionary<string, bool> state)
    {
        if (!this.exitStates.TryGetValue(entryKey, out Dictionary<string, bool>? exitState))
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
    /// Records what a loop or a <c>finally</c> block leaves when it is entered with a state.
    /// </summary>
    /// <param name="entryKey">The key from <see cref="GetEntryKey"/>.</param>
    /// <param name="exitState">The state after it, which is copied.</param>
    internal void SaveExit(string entryKey, Dictionary<string, bool> exitState)
    {
        this.exitStates[entryKey] = new Dictionary<string, bool>(exitState);
    }

    /// <summary>
    /// Sets each tracked name's state after a branch to whether every path leaves it set, and stops tracking a name that
    /// any path stopped tracking.
    /// </summary>
    /// <param name="state">The state at the branch point, updated in place.</param>
    /// <param name="pathStates">The state at the end of each path.</param>
    internal static void MergeAllPaths(Dictionary<string, bool> state, List<Dictionary<string, bool>> pathStates)
    {
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(state, pathStates);
        foreach (string name in state.Keys.ToList())
        {
            state[name] = pathStates.All(pathState => pathState[name]);
        }
    }

    /// <summary>
    /// Sets each tracked name's state after a branch to whether any path leaves it set, and stops tracking a name that
    /// any path stopped tracking.
    /// </summary>
    /// <param name="state">The state at the branch point, updated in place.</param>
    /// <param name="pathStates">The state at the end of each path.</param>
    internal static void MergeAnyPath(Dictionary<string, bool> state, List<Dictionary<string, bool>> pathStates)
    {
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(state, pathStates);
        foreach (string name in state.Keys.ToList())
        {
            state[name] = pathStates.Any(pathState => pathState[name]);
        }
    }

    // The states at each jump that leaves a try statement, and so runs its finally block on the way. Each is given once.
    private List<Dictionary<string, bool>> GetStatesOfJumpsLeaving(TryStatementSyntax tryStatement)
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

    private static List<Dictionary<string, bool>> Take(Dictionary<SyntaxNode, List<RecordedJump>> jumpStates, SyntaxNode target)
    {
        if (!jumpStates.TryGetValue(target, out List<RecordedJump>? jumps))
        {
            return [];
        }

        jumpStates.Remove(target);
        return jumps.Select(jump => jump.State).ToList();
    }

    private static bool IsWalkedByItself(SyntaxNode node)
    {
        return node switch
        {
            // The walks follow a chain of these in a loop.
            BinaryExpressionSyntax binary => AnalyzerSymbolHelpers.IsShortCircuitOperation(binary)
                && !(binary.Parent is BinaryExpressionSyntax outer && outer.Left == binary && AnalyzerSymbolHelpers.IsShortCircuitOperation(outer)),
            IfStatementSyntax ifStatement => ifStatement.Parent is not ElseClauseSyntax,
            BlockSyntax block => block.Parent is BlockSyntax,
            _ => node is StatementSyntax or AssignmentExpressionSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or SwitchExpressionSyntax,
        };
    }

    private bool IsWalkable()
    {
        Stack<SyntaxNode> enclosing = new();
        foreach (SyntaxNode node in AnalyzerSymbolHelpers.GetBodyDescendantNodes(this.member))
        {
            if (node is GotoStatementSyntax)
            {
                return false;
            }

            if (IsWalkedByItself(node))
            {
                while (enclosing.Count > 0 && enclosing.Peek().Span.End <= node.SpanStart)
                {
                    enclosing.Pop();
                }

                enclosing.Push(node);
                if (enclosing.Count > MaximumNesting)
                {
                    return false;
                }
            }
        }

        return true;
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

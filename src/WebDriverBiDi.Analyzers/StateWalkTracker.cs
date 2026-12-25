// <copyright file="StateWalkTracker.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// What one walk of a member body keeps beside the state of the path it is on: the state at each
/// <c>break</c> and <c>continue</c>, until the statement the jump leaves collects it.
/// </summary>
/// <remarks>
/// The walks follow a member's statements in source order, forking the state at each branch and joining the
/// forks after it. A <c>break</c> or a <c>continue</c> carries the state it is reached with to somewhere other
/// than the end of its branch, so that state is recorded here and joined where the jump lands. A <c>goto</c>
/// can land anywhere, so a member that contains one is not tracked at all.
/// </remarks>
internal sealed class StateWalkTracker
{
    private readonly SyntaxNode member;
    private readonly Dictionary<SyntaxNode, List<Dictionary<string, bool>>> breakStates = [];
    private readonly Dictionary<SyntaxNode, List<Dictionary<string, bool>>> continueStates = [];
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

        Dictionary<SyntaxNode, List<Dictionary<string, bool>>> jumpStates = isBreak ? this.breakStates : this.continueStates;
        if (!jumpStates.TryGetValue(target, out List<Dictionary<string, bool>>? states))
        {
            states = [];
            jumpStates[target] = states;
        }

        states.Add(new Dictionary<string, bool>(state));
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

    private static List<Dictionary<string, bool>> Take(Dictionary<SyntaxNode, List<Dictionary<string, bool>>> jumpStates, SyntaxNode target)
    {
        if (!jumpStates.TryGetValue(target, out List<Dictionary<string, bool>>? states))
        {
            return [];
        }

        jumpStates.Remove(target);
        return states;
    }
}

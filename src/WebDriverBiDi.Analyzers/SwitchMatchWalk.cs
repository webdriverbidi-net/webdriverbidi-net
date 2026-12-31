// <copyright file="SwitchMatchWalk.cs" company="WebDriverBiDi.NET Committers">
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
/// Follows the state of one walk through the labels of a <c>switch</c> statement, or the arms of a <c>switch</c>
/// expression, which are tried in order until one matches.
/// </summary>
/// <remarks>
/// A <c>when</c> clause that is false has still run, so what it does may hold for every label or arm tried after it.
/// </remarks>
internal sealed class SwitchMatchWalk
{
    private readonly Action<SyntaxNode, Dictionary<string, bool>> walk;
    private readonly Action<Dictionary<string, bool>, List<Dictionary<string, bool>>> merge;
    private readonly Action<ExpressionSyntax, Dictionary<string, bool>>? settleFailedCondition;

    /// <summary>
    /// Initializes a new instance of the <see cref="SwitchMatchWalk"/> class.
    /// </summary>
    /// <param name="state">The state once the governing expression has been evaluated, which is copied.</param>
    /// <param name="walk">Walks a node from a state, updating it in place.</param>
    /// <param name="merge">Sets a state to the join of several paths.</param>
    /// <param name="settleFailedCondition">Updates a state with what a condition being false settles, if the rule reads conditions.</param>
    internal SwitchMatchWalk(
        Dictionary<string, bool> state,
        Action<SyntaxNode, Dictionary<string, bool>> walk,
        Action<Dictionary<string, bool>, List<Dictionary<string, bool>>> merge,
        Action<ExpressionSyntax, Dictionary<string, bool>>? settleFailedCondition = null)
    {
        this.NoMatchState = new Dictionary<string, bool>(state);
        this.walk = walk;
        this.merge = merge;
        this.settleFailedCondition = settleFailedCondition;
    }

    /// <summary>
    /// Gets the state when nothing tried so far has matched.
    /// </summary>
    internal Dictionary<string, bool> NoMatchState { get; }

    /// <summary>
    /// Walks every label of a <c>switch</c> statement.
    /// </summary>
    /// <param name="switchStatement">The <c>switch</c> statement.</param>
    /// <returns>The state each section is entered with, in order.</returns>
    internal List<Dictionary<string, bool>> EnterSections(SwitchStatementSyntax switchStatement)
    {
        Dictionary<SwitchLabelSyntax, Dictionary<string, bool>> labelStates = [];
        foreach (SwitchLabelSyntax label in switchStatement.Sections.SelectMany(section => section.Labels))
        {
            if (label is CasePatternSwitchLabelSyntax patternLabel)
            {
                labelStates[label] = this.EnterPattern(patternLabel.Pattern, patternLabel.WhenClause);
            }
            else if (label is CaseSwitchLabelSyntax constantLabel)
            {
                labelStates[label] = this.EnterPattern(constantLabel.Value, null);
            }
        }

        // The default label is chosen only when every other one has failed, wherever it is written.
        List<Dictionary<string, bool>> sectionStates = [];
        foreach (SwitchSectionSyntax section in switchStatement.Sections)
        {
            List<Dictionary<string, bool>> entryStates = section.Labels
                .Select(label => labelStates.TryGetValue(label, out Dictionary<string, bool>? labelState) ? labelState : this.NoMatchState)
                .ToList();
            Dictionary<string, bool> sectionState = new(entryStates[0]);
            this.merge(sectionState, entryStates);
            sectionStates.Add(sectionState);
        }

        return sectionStates;
    }

    /// <summary>
    /// Walks a pattern and its <c>when</c> clause, which are tried when nothing before them has matched.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="whenClause">The <c>when</c> clause, if there is one.</param>
    /// <returns>The state when both match.</returns>
    internal Dictionary<string, bool> EnterPattern(SyntaxNode pattern, WhenClauseSyntax? whenClause)
    {
        Dictionary<string, bool> matchedState = new(this.NoMatchState);
        this.walk(pattern, matchedState);
        if (whenClause is not null)
        {
            this.walk(whenClause.Condition, matchedState);
            Dictionary<string, bool> failedState = new(matchedState);
            this.settleFailedCondition?.Invoke(whenClause.Condition, failedState);
            this.merge(this.NoMatchState, [new Dictionary<string, bool>(this.NoMatchState), failedState]);
        }

        return matchedState;
    }
}

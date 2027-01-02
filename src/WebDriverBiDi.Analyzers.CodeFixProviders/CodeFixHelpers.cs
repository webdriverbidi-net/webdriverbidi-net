// <copyright file="CodeFixHelpers.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Simplification;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Shared helpers for code fix providers.
/// </summary>
internal static class CodeFixHelpers
{
    private const string OptionsTypeName = "ObservableEventHandlerOptions";
    private const string RunHandlerAsynchronouslyName = "RunHandlerAsynchronously";

    private const string HandlerOptionsParameterName = "handlerOptions";

    // The diagnostic property BIDI007 and BIDI023 set for an operation that runs before an async handler's
    // first await (AnalyzerSymbolHelpers.RunsBeforeFirstAwaitPropertyName, which is internal to the analyzer
    // assembly).
    private const string RunsBeforeFirstAwaitPropertyName = "RunsBeforeFirstAwait";

    /// <summary>
    /// Runs an analyzer over a document as it now stands and gets the diagnostics it reports there.
    /// </summary>
    /// <param name="document">The document to analyze.</param>
    /// <param name="analyzer">The analyzer to run.</param>
    /// <param name="cancellationToken">A token to cancel the analysis.</param>
    /// <returns>The analyzer's diagnostics in the document.</returns>
    /// <remarks>
    /// A fix that needs to know what else the analyzer reports, in a document an earlier fix may already have
    /// changed, cannot rely on the diagnostics the host computed for the original. Every analyzer this serves
    /// reports from syntax node actions, whose diagnostics are the semantic diagnostics of the document they are
    /// reported in. Running the analyzer through the project's options honors the same <c>#pragma</c> and severity
    /// configuration the host applies.
    /// </remarks>
    internal static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnosticsAsync(Document document, DiagnosticAnalyzer analyzer, CancellationToken cancellationToken)
    {
        Compilation compilation = (await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false))!;
        SyntaxTree syntaxTree = (await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false))!;
        CompilationWithAnalyzers compilationWithAnalyzers = compilation.WithAnalyzers(ImmutableArray.Create(analyzer), document.Project.AnalyzerOptions);
        return await compilationWithAnalyzers.GetAnalyzerSemanticDiagnosticsAsync(compilation.GetSemanticModel(syntaxTree), null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the line break to use for the lines a fix adds: the file's own, so that the fix never mixes styles.
    /// </summary>
    /// <param name="root">The root of the document.</param>
    /// <returns>The file's first line break, or, for a file written on one line, one the formatter may replace.</returns>
    internal static SyntaxTrivia GetEndOfLine(SyntaxNode root)
    {
        return root.DescendantTrivia().Where(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)).DefaultIfEmpty(SyntaxFactory.ElasticLineFeed).First();
    }

    /// <summary>
    /// Determines whether a rewritten document has compile errors the original does not.
    /// </summary>
    /// <param name="originalSemanticModel">The semantic model of the document before the rewrite.</param>
    /// <param name="changedDocument">The rewritten document.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> if the rewrite adds a compile error; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// For a fix whose effect on the code around the edit cannot be read from the syntax alone: a statement moved out
    /// of the scope of something a later statement names, or a declaration a jump may no longer cross. The text the user
    /// receives is what is compiled, since text may parse as something other than the tree it was written from.
    /// </remarks>
    internal static async Task<bool> IntroducesCompileErrorsAsync(SemanticModel originalSemanticModel, Document changedDocument, CancellationToken cancellationToken)
    {
        // Generated nodes have no spaces between their tokens until they are formatted, as the host does on applying the fix.
        Document formattedDocument = await Formatter.FormatAsync(changedDocument, Formatter.Annotation, null, cancellationToken).ConfigureAwait(false);
        formattedDocument = await Formatter.FormatAsync(formattedDocument, SyntaxAnnotation.ElasticAnnotation, null, cancellationToken).ConfigureAwait(false);
        SourceText changedText = await formattedDocument.GetTextAsync(cancellationToken).ConfigureAwait(false);

        SyntaxTree originalTree = originalSemanticModel.SyntaxTree;
        SyntaxTree changedTree = CSharpSyntaxTree.ParseText(changedText, (CSharpParseOptions)originalTree.Options, originalTree.FilePath, cancellationToken);
        SemanticModel changedSemanticModel = originalSemanticModel.Compilation.ReplaceSyntaxTree(originalTree, changedTree).GetSemanticModel(changedTree);
        return CountErrors(changedSemanticModel, cancellationToken) > CountErrors(originalSemanticModel, cancellationToken);
    }

    private static int CountErrors(SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        // The compiler reports a reference kept across an await (CS4007, CS9217) only when it emits the code.
        return semanticModel.GetDiagnostics(null, cancellationToken).Count(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            + semanticModel.SyntaxTree.GetRoot(cancellationToken).DescendantNodes().OfType<AwaitExpressionSyntax>().Count(await => KeepsReferenceAcross(await, semanticModel));
    }

    /// <summary>
    /// Determines whether a <c>ref</c> local, or a value that can live only on the stack, such as a
    /// <see cref="Span{T}"/>, is made before an <c>await</c> and may be used after it.
    /// </summary>
    /// <param name="await">The <c>await</c>.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <returns><see langword="true"/> if such a value may be kept across the <c>await</c>; otherwise <see langword="false"/>.</returns>
    private static bool KeepsReferenceAcross(AwaitExpressionSyntax await, SemanticModel semanticModel)
    {
        SyntaxNode function = await.Ancestors().First(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MethodDeclarationSyntax or CompilationUnitSyntax);
        List<SyntaxNode> enclosing = await.Ancestors().TakeWhile(ancestor => ancestor != function).ToList();

        // A foreach statement keeps its enumerator, and a using statement or declaration its resource.
        if (enclosing.Any(ancestor => ancestor switch
        {
            ForEachStatementSyntax forEach => semanticModel.GetForEachStatementInfo(forEach).GetEnumeratorMethod?.ReturnType.IsRefLikeType == true,
            UsingStatementSyntax { Expression: { } resource } => semanticModel.GetTypeInfo(resource).Type?.IsRefLikeType == true,
            _ => false,
        }))
        {
            return true;
        }

        // A nested function cannot use such a local of the function around it.
        ISymbol? functionSymbol = semanticModel.GetEnclosingSymbol(await.SpanStart);
        foreach (ILocalSymbol local in semanticModel.LookupSymbols(await.SpanStart).OfType<ILocalSymbol>())
        {
            TextSpan declaration = local.Locations[0].SourceSpan;
            if ((local.RefKind == RefKind.None && !local.Type.IsRefLikeType)
                || declaration.Start > await.SpanStart
                || !SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, functionSymbol))
            {
                continue;
            }

            // A loop around the await that does not declare the local comes back to the uses before it.
            int start = enclosing.Where(ancestor => ancestor is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax && !ancestor.Span.Contains(declaration))
                .Select(loop => loop.SpanStart)
                .Append(await.Span.End)
                .Min();
            if (local.IsUsing || function.DescendantNodes().OfType<IdentifierNameSyntax>().Any(mention => mention.SpanStart >= start && mention.Identifier.ValueText == local.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the C# language version the document is compiled with.
    /// </summary>
    /// <param name="document">The document a fix is being offered for.</param>
    /// <returns>The effective language version of the document's project.</returns>
    /// <remarks>
    /// A fix must not emit syntax the project cannot compile. The library supports consumers on
    /// <c>netstandard2.0</c> and <c>net472</c>, whose default is C# 7.3, and on <c>net6.0</c> and
    /// <c>net7.0</c>, whose defaults are C# 10 and C# 11; a fix written only for the newest syntax
    /// hands all of them code that does not build. The version read here is already the effective
    /// one, because parse options resolve <c>latest</c>, <c>default</c> and <c>preview</c> to a
    /// concrete version when they are constructed. A C# fix is only ever offered for a C# document,
    /// whose project always carries <see cref="CSharpParseOptions"/>, so the cast cannot fail.
    /// </remarks>
    internal static LanguageVersion GetLanguageVersion(Document document)
    {
        return ((CSharpParseOptions)document.Project.ParseOptions!).LanguageVersion;
    }

    /// <summary>
    /// Registers the appropriate fix for a diagnostic reported inside the lambda handler of an
    /// <c>AddObserver</c> invocation.
    /// </summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The diagnostic being fixed.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="invocation">The AddObserver invocation whose handler is the lambda holding the diagnostic.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    /// <remarks>
    /// <c>RunHandlerAsynchronously</c> only moves the handler's returned <c>Task</c> off the
    /// dispatching thread; it does not offload the code that runs before the handler returns.
    /// The fix therefore depends on the handler:
    /// <list type="bullet">
    /// <item><description>A handler bound to the <c>Action&lt;T&gt;</c> overload only needs the option
    /// added.</description></item>
    /// <item><description>An <c>async</c> lambda whose reported operation runs after its first
    /// <c>await</c> only needs the option added. One whose reported operation runs before it has
    /// <c>await Task.Yield()</c> inserted as its first statement, so that the operation runs on the thread
    /// pool, and the option is added if it is missing.</description></item>
    /// <item><description>A non-<c>async</c> <c>Task</c>-returning lambda is converted to an
    /// <c>async</c> lambda that first awaits <c>Task.Yield()</c>, so everything after it runs on
    /// the thread pool, and the option is added if it is missing.</description></item>
    /// </list>
    /// No fix is offered for a handler passed as a method group, because the method declaration
    /// itself would have to change; <see cref="FindEnclosingAddObserver"/> finds no invocation for one.
    /// </remarks>
    internal static async Task RegisterAddObserverHandlerFixAsync(
        CodeFixContext context,
        Diagnostic diagnostic,
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation)
    {
        // The handler need not be written first: AddObserver(handlerOptions: …, handler: …) binds the
        // same overload, and reading Arguments[0] would inspect the option instead.
        AnonymousFunctionExpressionSyntax lambda = (AnonymousFunctionExpressionSyntax)GetWrittenHandler(GetHandlerArgument(invocation));

        IMethodSymbol addObserverMethod = (IMethodSymbol)semanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol!;
        bool boundToAction = addObserverMethod.Parameters[0].Type.Name == "Action";
        bool convertToAsync = !boundToAction && !lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);

        // An async lambda runs on the dispatching thread until its first await, so an operation the analyzer
        // marked as running before that await is moved off it only by awaiting first.
        bool awaitYieldFirst = !boundToAction && !convertToAsync && diagnostic.Properties.ContainsKey(RunsBeforeFirstAwaitPropertyName);
        bool optionPresent = invocation.ArgumentList.Arguments.Any(argument =>
        {
            // Resolve the option semantically rather than by source text, which fails when the option
            // is passed through a variable. RunHandlerAsynchronously has the underlying value 1; a
            // non-constant argument cannot be resolved, so treat it as present.
            if (semanticModel.GetTypeInfo(argument.Expression, context.CancellationToken).Type?.Name != OptionsTypeName)
            {
                return false;
            }

            Optional<object?> constantValue = semanticModel.GetConstantValue(argument.Expression, context.CancellationToken);
            return !constantValue.HasValue || constantValue.Value is int and 1;
        });

        // Rewriting the handler's returns would rewrite only the configuration that is compiled now.
        if (convertToAsync && (lambda.DescendantTokens().Any(FollowsConditionalDirective) || ChangesWhatReturningDoes(lambda, invocation, semanticModel)))
        {
            return;
        }

        if ((convertToAsync || awaitYieldFirst) && CountCommentsAndDirectives(RewriteLambda(lambda, convertToAsync, SyntaxFactory.LineFeed, string.Empty)) < CountCommentsAndDirectives(lambda))
        {
            return;
        }

        // A returned task becomes an await, which a lock body cannot hold (CS1996), and which cannot await a returned
        // null (CS4001) or default (CS8716).
        Document fixedDocument = await ApplyHandlerFixAsync(context.Document, invocation, convertToAsync, awaitYieldFirst, optionPresent, context.CancellationToken).ConfigureAwait(false);
        if (await IntroducesCompileErrorsAsync(semanticModel, fixedDocument, context.CancellationToken).ConfigureAwait(false))
        {
            return;
        }

        string title = convertToAsync
            ? (optionPresent ? "Make handler async" : "Make handler async and add RunHandlerAsynchronously option")
            : awaitYieldFirst
                ? (optionPresent ? "Await Task.Yield() first" : "Await Task.Yield() first and add RunHandlerAsynchronously option")
                : "Add RunHandlerAsynchronously option";

        context.RegisterCodeFix(
            CodeAction.Create(
                title,
                createChangedDocument: _ => Task.FromResult(fixedDocument),
                equivalenceKey: title),
            diagnostic);
    }

    /// <summary>
    /// Determines whether awaiting the tasks a handler returns does something other than returning them: its own
    /// <c>catch</c> clauses begin to handle their failures, or a result that may be read from a captured task is lost.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="registration">The <c>AddObserver</c> invocation the handler is passed to.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <returns><see langword="true"/> if the handler would behave differently; otherwise <see langword="false"/>.</returns>
    private static bool ChangesWhatReturningDoes(AnonymousFunctionExpressionSyntax handler, InvocationExpressionSyntax registration, SemanticModel semanticModel)
    {
        List<ExpressionSyntax> returnedTasks = (handler.ExpressionBody is { } expressionBody
            ? [expressionBody]
            : handler.Block!.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
                .OfType<ReturnStatementSyntax>()
                .Select(returnStatement => returnStatement.Expression!))
            .Where(expression => !IsCompletedTask(expression))
            .ToList();
        bool isCaught = returnedTasks.Any(task => task.Ancestors()
            .TakeWhile(ancestor => ancestor != handler)
            .Any(ancestor => ancestor is BlockSyntax { Parent: TryStatementSyntax { Catches.Count: > 0 } tryStatement } && tryStatement.Block == ancestor));

        // Task<T> itself, or where the expression may choose one: flag ? driver.Session.StatusAsync() : Task.CompletedTask.
        return isCaught
            || (returnedTasks.SelectMany(task => task.DescendantNodesAndSelf(node => node is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax or SwitchExpressionSyntax or SwitchExpressionArmSyntax or BinaryExpressionSyntax or CastExpressionSyntax))
                    .Any(node => semanticModel.GetTypeInfo(node).Type is INamedTypeSymbol { Name: "Task", IsGenericType: true })
                && MayReadCapturedTasks(registration));
    }

    private static bool MayReadCapturedTasks(InvocationExpressionSyntax registration)
    {
        SyntaxNode handle = registration;
        while (handle.Parent is ParenthesizedExpressionSyntax or ConditionalAccessExpressionSyntax or PostfixUnaryExpressionSyntax)
        {
            handle = handle.Parent;
        }

        // A handle that leaves the member may be read anywhere.
        return handle.Parent switch
        {
            ExpressionStatementSyntax or AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" } } => false,
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent.Parent: StatementSyntax } local } => GetEnclosingMember(local)
                .DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Any(name => name.Identifier.ValueText == local.Identifier.ValueText
                    && (name.Parent is not (MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax) || name.Parent.ToString().Contains("Captur"))),
            _ => true,
        };
    }

    /// <summary>
    /// Gets the member a node is written in: a method or a property, say, or for a top-level statement the whole file.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The member.</returns>
    internal static SyntaxNode GetEnclosingMember(SyntaxNode node)
    {
        return node.Ancestors().First(ancestor => ancestor is (MemberDeclarationSyntax and not GlobalStatementSyntax) or CompilationUnitSyntax);
    }

    /// <summary>
    /// Gets the argument holding the handler, whether it is written positionally or by name.
    /// </summary>
    /// <param name="invocation">The <c>AddObserver</c> invocation.</param>
    /// <returns>The handler argument. A reported <c>AddObserver</c> always has one.</returns>
    private static ArgumentSyntax GetHandlerArgument(InvocationExpressionSyntax invocation)
    {
        SeparatedSyntaxList<ArgumentSyntax> arguments = invocation.ArgumentList.Arguments;
        ArgumentSyntax? named = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == "handler");
        if (named is not null)
        {
            return named;
        }

        // Without a name, the handler is the first positional argument: the parameter it binds to is
        // the first, and a named argument earlier in the list would have named it.
        return arguments.First(argument => argument.NameColon is null);
    }

    /// <summary>
    /// Gets the handler expression an argument holds, inside the parentheses and casts written around it:
    /// the lambda of <c>AddObserver((Func&lt;EntryAddedEventArgs, Task&gt;)(e =&gt; ...))</c>.
    /// </summary>
    /// <param name="handlerArgument">The handler argument.</param>
    /// <returns>The expression inside the wrappers.</returns>
    private static ExpressionSyntax GetWrittenHandler(ArgumentSyntax handlerArgument)
    {
        ExpressionSyntax handler = handlerArgument.Expression;
        while (true)
        {
            switch (handler)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    handler = parenthesized.Expression;
                    break;
                case CastExpressionSyntax cast:
                    handler = cast.Expression;
                    break;
                default:
                    return handler;
            }
        }
    }

    /// <summary>
    /// Finds the <c>AddObserver</c> invocation whose handler is the function holding a node, however its receiver is
    /// written: <c>observable.AddObserver(...)</c> or <c>observable?.AddObserver(...)</c>.
    /// </summary>
    /// <param name="node">A node inside the handler.</param>
    /// <returns>The invocation, or <see langword="null"/> when the function holding the node is not written as the handler of an <c>AddObserver</c> call.</returns>
    /// <remarks>
    /// A handler held in a local or declared as a local function may itself be inside another handler, whose
    /// registration is not the one to change. A node in the filter of an <c>AddDataCollector</c> call belongs to that
    /// filter, which takes no handler options.
    /// </remarks>
    internal static InvocationExpressionSyntax? FindEnclosingAddObserver(SyntaxNode node)
    {
        InvocationExpressionSyntax? registration = node.AncestorsAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(invocation => invocation.Expression.GetLastToken().ValueText is "AddObserver" or "AddDataCollector");
        if (registration?.Expression.GetLastToken().ValueText != "AddObserver")
        {
            return null;
        }

        SyntaxNode? enclosingFunction = node.AncestorsAndSelf().FirstOrDefault(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
        return GetWrittenHandler(GetHandlerArgument(registration)) == enclosingFunction ? registration : null;
    }

    private static async Task<Document> ApplyHandlerFixAsync(
        Document document,
        InvocationExpressionSyntax invocation,
        bool convertToAsync,
        bool awaitYieldFirst,
        bool optionPresent,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        SemanticModel semanticModel = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;

        // Qualified for a file without a using of the namespace; the simplifier shortens it where one exists.
        ArgumentSyntax optionsArgument = SyntaxFactory.Argument(
            SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxFactory.ParseExpression($"global::WebDriverBiDi.{OptionsTypeName}").WithAdditionalAnnotations(Simplifier.Annotation),
                SyntaxFactory.IdentifierName(RunHandlerAsynchronouslyName)));

        // A positional argument cannot follow a named one (CS8323), and AddObserver's description
        // parameter is commonly passed by name, so the option is named whenever any argument is.
        if (invocation.ArgumentList.Arguments.Any(argument => argument.NameColon is not null))
        {
            optionsArgument = optionsArgument.WithNameColon(SyntaxFactory.NameColon(SyntaxFactory.IdentifierName(HandlerOptionsParameterName)));
        }

        ArgumentSyntax? existingOptionsArgument = invocation.ArgumentList.Arguments.FirstOrDefault(argument =>
        {
            ITypeSymbol? argumentType = semanticModel.GetTypeInfo(argument.Expression, cancellationToken).Type;
            return argumentType?.Name == OptionsTypeName;
        });

        // An option already present, including one passed through a variable whose value is not known, is kept.
        ArgumentListSyntax newArgumentList = optionPresent
            ? invocation.ArgumentList
            : existingOptionsArgument != null
                ? invocation.ArgumentList.WithArguments(invocation.ArgumentList.Arguments.Replace(existingOptionsArgument, optionsArgument.WithTriviaFrom(existingOptionsArgument)))
                : invocation.ArgumentList.AddArguments(optionsArgument);

        if (convertToAsync || awaitYieldFirst)
        {
            // Taken from the document root rather than from the rewritten argument list, which is a detached tree
            // that holds no line break at all when the handler is a single-line expression-bodied lambda.
            SyntaxTrivia endOfLine = GetEndOfLine(root);

            // The indentation of the line the lambda starts on is likewise read from the original,
            // attached lambda: in the detached tree the first line has none.
            ArgumentSyntax originalHandlerArgument = GetHandlerArgument(invocation);
            string lambdaLineIndentation = GetLineIndentation(originalHandlerArgument.Expression);
            ArgumentSyntax handlerArgument = newArgumentList.Arguments[invocation.ArgumentList.Arguments.IndexOf(originalHandlerArgument)];
            AnonymousFunctionExpressionSyntax lambda = (AnonymousFunctionExpressionSyntax)GetWrittenHandler(handlerArgument);
            newArgumentList = newArgumentList.ReplaceNode(lambda, RewriteLambda(lambda, convertToAsync, endOfLine, lambdaLineIndentation));
        }

        InvocationExpressionSyntax newInvocation = invocation.WithArgumentList(newArgumentList);
        SyntaxNode newRoot = root.ReplaceNode(invocation, newInvocation);
        return document.WithSyntaxRoot(newRoot);
    }

    private static AnonymousFunctionExpressionSyntax RewriteLambda(AnonymousFunctionExpressionSyntax lambda, bool convertToAsync, SyntaxTrivia endOfLine, string lambdaLineIndentation)
    {
        return convertToAsync
            ? ConvertToAsyncLambda(lambda, endOfLine, lambdaLineIndentation)
            : InsertYieldIntoAsyncLambda(lambda, endOfLine, lambdaLineIndentation);
    }

    private static AnonymousFunctionExpressionSyntax ConvertToAsyncLambda(AnonymousFunctionExpressionSyntax lambda, SyntaxTrivia endOfLine, string lambdaLineIndentation)
    {
        SyntaxTriviaList lambdaLeadingTrivia = lambda.GetLeadingTrivia();
        SyntaxToken asyncKeyword = SyntaxFactory.Token(SyntaxKind.AsyncKeyword)
            .WithLeadingTrivia(lambdaLeadingTrivia)
            .WithTrailingTrivia(SyntaxFactory.Space);

        if (lambda.ExpressionBody is ExpressionSyntax expressionBody)
        {
            // 'args => expr' becomes a block whose braces sit at the indentation of the line the
            // lambda starts on, with the statements one level deeper.
            string braceIndentation = lambdaLineIndentation;
            string statementIndentation = braceIndentation + "    ";
            BlockSyntax expressionBlock = CreateBlock(
                [CreateYieldStatement(), expressionBody is ThrowExpressionSyntax throwExpression ? CreateThrowStatement(throwExpression) : CreateAwaitStatement(expressionBody)],
                braceIndentation,
                statementIndentation,
                endOfLine);

            LambdaExpressionSyntax expressionLambda = (LambdaExpressionSyntax)lambda;
            return expressionLambda
                .WithLeadingTrivia()
                .WithAsyncKeyword(asyncKeyword)
                .WithArrowToken(expressionLambda.ArrowToken.WithTrailingTrivia(endOfLine))
                .WithBody(expressionBlock.WithLeadingTrivia(SyntaxFactory.Whitespace(braceIndentation)));
        }

        BlockSyntax originalBlock = lambda.Block!;
        SyntaxList<StatementSyntax> originalStatements = originalBlock.Statements;
        string indentation = GetIndentation(originalStatements[0]);
        List<StatementSyntax> statements =
        [
            CreateYieldStatement().WithLeadingTrivia(SyntaxFactory.Whitespace(indentation)).WithTrailingTrivia(endOfLine),
        ];

        SyntaxToken closeBrace = originalBlock.CloseBraceToken;
        ReturnStatementRewriter rewriter = new(endOfLine);
        for (int index = 0; index < originalStatements.Count; index++)
        {
            StatementSyntax statement = originalStatements[index];
            if (index == originalStatements.Count - 1 && statement is ReturnStatementSyntax finalReturn)
            {
                // A trailing 'return Task.CompletedTask;' is simply dropped; a trailing
                // 'return <task>;' becomes 'await <task>;'.
                if (!IsCompletedTask(finalReturn.Expression!))
                {
                    statements.Add(CreateAwaitStatement(finalReturn.Expression!).WithTriviaFrom(finalReturn));
                }
                else if (finalReturn.GetLeadingTrivia().Concat(finalReturn.GetTrailingTrivia()).Any(IsCommentOrDirective))
                {
                    // The comments and directives around the dropped return stay, each on a line ahead of the closing brace.
                    closeBrace = closeBrace.WithLeadingTrivia(finalReturn.GetLeadingTrivia().Reverse().SkipWhile(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)).Reverse()
                        .Concat(finalReturn.GetTrailingTrivia().Where(IsCommentOrDirective).SelectMany(comment => new[] { SyntaxFactory.Whitespace(GetIndentation(finalReturn)), comment, endOfLine }))
                        .Concat(closeBrace.LeadingTrivia));
                }

                continue;
            }

            statements.Add((StatementSyntax)rewriter.Visit(statement)!);
        }

        return lambda
            .WithLeadingTrivia()
            .WithAsyncKeyword(asyncKeyword)
            .WithBody(originalBlock.WithStatements(SyntaxFactory.List(statements)).WithCloseBraceToken(closeBrace));
    }

    private static AnonymousFunctionExpressionSyntax InsertYieldIntoAsyncLambda(AnonymousFunctionExpressionSyntax lambda, SyntaxTrivia endOfLine, string lambdaLineIndentation)
    {
        if (lambda.ExpressionBody is ExpressionSyntax expressionBody)
        {
            // 'async args => expr' becomes a block laid out as ConvertToAsyncLambda lays one out, which awaits
            // Task.Yield() and then evaluates the expression as a statement. The lambda is already async, so the
            // expression is kept as written rather than awaited again.
            BlockSyntax expressionBlock = CreateBlock(
                [CreateYieldStatement(), expressionBody is ThrowExpressionSyntax throwExpression ? CreateThrowStatement(throwExpression) : SyntaxFactory.ExpressionStatement(expressionBody.WithoutTrivia())],
                lambdaLineIndentation,
                lambdaLineIndentation + "    ",
                endOfLine);

            LambdaExpressionSyntax expressionLambda = (LambdaExpressionSyntax)lambda;
            return expressionLambda
                .WithArrowToken(expressionLambda.ArrowToken.WithTrailingTrivia(endOfLine))
                .WithBody(expressionBlock.WithLeadingTrivia(SyntaxFactory.Whitespace(lambdaLineIndentation)));
        }

        BlockSyntax block = lambda.Block!;
        StatementSyntax yieldStatement = CreateYieldStatement()
            .WithLeadingTrivia(SyntaxFactory.Whitespace(GetIndentation(block.Statements[0])))
            .WithTrailingTrivia(endOfLine);
        return lambda.WithBody(block.WithStatements(block.Statements.Insert(0, yieldStatement)));
    }

    private static BlockSyntax CreateBlock(
        IEnumerable<StatementSyntax> statements,
        string braceIndentation,
        string statementIndentation,
        SyntaxTrivia endOfLine)
    {
        return SyntaxFactory.Block(
            SyntaxFactory.Token(SyntaxKind.OpenBraceToken).WithTrailingTrivia(endOfLine),
            SyntaxFactory.List(statements.Select(statement =>
                statement.WithLeadingTrivia(SyntaxFactory.Whitespace(statementIndentation)).WithTrailingTrivia(endOfLine))),
            SyntaxFactory.Token(SyntaxKind.CloseBraceToken).WithLeadingTrivia(SyntaxFactory.Whitespace(braceIndentation)));
    }

    private static string GetLineIndentation(SyntaxNode node)
    {
        string lineText = node.SyntaxTree.GetText().Lines.GetLineFromPosition(node.SpanStart).ToString();
        return lineText.Substring(0, lineText.Length - lineText.TrimStart().Length);
    }

    /// <summary>
    /// Gets the indentation of a node: the whitespace immediately preceding it on its line.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The indentation, or an empty string when the node has none.</returns>
    internal static string GetIndentation(SyntaxNode node)
    {
        // The whitespace immediately preceding the node on its line; empty when the node has none.
        return node.GetLeadingTrivia().LastOrDefault(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)).ToString();
    }

    /// <summary>
    /// Gets the trailing trivia for a statement being moved: its own trailing trivia, such as a comment on the
    /// same line, with the line break that ended it at its old position replaced by an elastic one.
    /// </summary>
    /// <param name="statement">The statement being moved.</param>
    /// <returns>The trailing trivia for the moved copy.</returns>
    internal static IEnumerable<SyntaxTrivia> GetTrailingTriviaForMove(StatementSyntax statement)
    {
        return statement.GetTrailingTrivia().Where(trivia => !trivia.IsKind(SyntaxKind.EndOfLineTrivia)).Append(SyntaxFactory.ElasticLineFeed);
    }

    /// <summary>
    /// Determines whether <c>await</c> is legal at a node: the nearest enclosing function is
    /// <c>async</c>, or the node is in a top-level statement (for which the compiler generates an
    /// asynchronous entry point), and no <c>lock</c> or <c>unsafe</c> statement stands in between.
    /// </summary>
    /// <param name="node">The node at which an <c>await</c> would be inserted.</param>
    /// <returns><see langword="true"/> if <c>await</c> is legal there; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A fix that inserts an <c>await</c> into a synchronous member would replace the reported
    /// problem with a compile error (CS4033), so callers offer no fix instead and leave the caller to
    /// decide whether the member should become <c>async</c>.
    /// </remarks>
    internal static bool IsInAsyncContext(SyntaxNode node)
    {
        // Every member kind that can carry executable code is a stopping point, not only the ones that
        // can be async. A constructor, an accessor, an operator or a finalizer cannot be made async, so
        // stopping only at methods and lambdas would walk straight past them to some outer node and
        // answer for that instead. BIDI010 is reported per operation and BIDI043 registers constructor
        // declarations, so both do reach these members.
        SyntaxNode? enclosingMember = node.Ancestors().FirstOrDefault(ancestor =>
            ancestor is AnonymousFunctionExpressionSyntax
                or MethodDeclarationSyntax
                or LocalFunctionStatementSyntax
                or ConstructorDeclarationSyntax
                or DestructorDeclarationSyntax
                or OperatorDeclarationSyntax
                or ConversionOperatorDeclarationSyntax
                or AccessorDeclarationSyntax
                or PropertyDeclarationSyntax
                or IndexerDeclarationSyntax
                or LockStatementSyntax
                or UnsafeStatementSyntax
                or GlobalStatementSyntax);

        return enclosingMember switch
        {
            AnonymousFunctionExpressionSyntax anonymousFunction => anonymousFunction.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword),
            MethodDeclarationSyntax method => method.Modifiers.Any(SyntaxKind.AsyncKeyword),
            LocalFunctionStatementSyntax localFunction => localFunction.Modifiers.Any(SyntaxKind.AsyncKeyword),

            // A top-level statement, whose generated entry point is asynchronous.
            GlobalStatementSyntax => true,

            // A member that cannot be async: an expression-bodied property or indexer, an accessor, a
            // constructor, a finalizer, or an operator; or a statement that cannot hold an await, a lock or an
            // unsafe block. Inserting await here would replace the reported problem with a compile error (CS4033,
            // CS1996, CS4004), so no fix is offered.
            _ => false,
        };
    }

    /// <summary>
    /// Determines whether a conditional directive (<c>#if</c>, <c>#elif</c>, <c>#else</c>, <c>#endif</c>) is written
    /// directly before a token, so that code inserted there could land in the wrong configuration.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> if such a directive precedes the token; otherwise <see langword="false"/>.</returns>
    internal static bool FollowsConditionalDirective(SyntaxToken token)
    {
        return token.LeadingTrivia.Any(trivia => trivia.GetStructure() is ConditionalDirectiveTriviaSyntax or ElseDirectiveTriviaSyntax or EndIfDirectiveTriviaSyntax);
    }

    /// <summary>
    /// Determines whether a statement declares the variable a receiver roots in, in the header of a <c>for</c> say, so
    /// that a statement inserted before it could not name the variable.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <param name="receiver">The receiver.</param>
    /// <returns><see langword="true"/> if the statement declares the variable; otherwise <see langword="false"/>.</returns>
    internal static bool DeclaresRootOf(StatementSyntax statement, ExpressionSyntax receiver)
    {
        string? name = GetRootIdentifierName(receiver);
        return statement.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(declarator => declarator.Identifier.ValueText == name);
    }

    /// <summary>
    /// Counts the comments and directives in a tree, which a fix must not delete.
    /// </summary>
    /// <param name="root">The root of the tree.</param>
    /// <returns>The number of comments and directives.</returns>
    internal static int CountCommentsAndDirectives(SyntaxNode root)
    {
        return root.DescendantTrivia().Count(IsCommentOrDirective);
    }

    private static bool IsCommentOrDirective(SyntaxTrivia trivia)
    {
        return trivia.IsDirective || trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia);
    }

    /// <summary>
    /// Produces a root in which <paramref name="statementToInsert"/> runs immediately before
    /// <paramref name="targetStatement"/>.
    /// </summary>
    /// <param name="root">The syntax root being rewritten.</param>
    /// <param name="targetStatement">The statement the new statement must precede.</param>
    /// <param name="statementToInsert">The statement to insert.</param>
    /// <returns>The rewritten root.</returns>
    /// <remarks>
    /// A statement is only insertable before when it belongs to a statement list, which is to say a
    /// block or a switch section. The embedded statement of an <c>if</c>, an <c>else</c> or a loop
    /// (<c>if (x) await driver.DisposeAsync();</c>) belongs to no list, and asking the list editor to
    /// insert before it throws. Such a statement is replaced by a block holding both statements, which
    /// keeps the inserted one inside the branch it belongs to rather than hoisting it out. A comment above
    /// it moves into the block, ahead of both.
    /// </remarks>
    internal static SyntaxNode InsertStatementBefore(SyntaxNode root, StatementSyntax targetStatement, StatementSyntax statementToInsert)
    {
        if (targetStatement.Parent is BlockSyntax or SwitchSectionSyntax)
        {
            return root.InsertNodesBefore(targetStatement, new[] { statementToInsert });
        }

        // A top-level statement takes a global statement before it; a block would take the locals it declares out of
        // scope for the rest of the program.
        if (targetStatement.Parent is GlobalStatementSyntax globalStatement)
        {
            // Laid out like the statement it precedes; elastic trivia would have the formatter set it apart with blank lines.
            StatementSyntax laidOut = statementToInsert
                .WithLeadingTrivia(targetStatement.GetLeadingTrivia().Where(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)))
                .WithTrailingTrivia(targetStatement.GetTrailingTrivia().Where(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)));
            return root.InsertNodesBefore(globalStatement, new[] { SyntaxFactory.GlobalStatement(laidOut) });
        }

        return root.ReplaceNode(
            targetStatement,
            SyntaxFactory.Block(statementToInsert.WithLeadingTrivia(targetStatement.GetLeadingTrivia()), targetStatement.WithoutLeadingTrivia())
                .WithAdditionalAnnotations(Formatter.Annotation));
    }

    /// <summary>
    /// Gets the identifier at the root of a member access chain: <c>driver</c> for
    /// <c>driver.Session.StartAsync</c>, matching the receiver walk the lifecycle analyzers use.
    /// </summary>
    /// <param name="expression">A member access chain, or the receiver of one.</param>
    /// <returns>The root identifier's name, or <see langword="null"/> when the chain does not root in a simple identifier (a field reached through <c>this</c>, or a call).</returns>
    /// <remarks>
    /// As in the analyzers' own receiver walk (which is internal to the analyzer assembly), the chain is read through
    /// the wrappers a receiver may carry, so <c>driver!.StartAsync</c>, <c>(driver).StartAsync</c>,
    /// <c>((IBiDiDriverLifecycleManager)driver).StartAsync</c> and <c>driver?.StartAsync</c> all root in
    /// <c>driver</c>. A member binding takes its receiver from the nearest enclosing conditional access whose
    /// non-null branch contains it. A module obtained from <c>driver.GetModule&lt;T&gt;(...)</c> roots there too.
    /// </remarks>
    internal static string? GetRootIdentifierName(ExpressionSyntax expression)
    {
        return GetRootIdentifierName(expression, out _);
    }

    /// <summary>
    /// Gets the identifier at the root of a member access chain, and how many member accesses separate it
    /// from the end of the chain.
    /// </summary>
    /// <param name="expression">A member access chain, or the receiver of one.</param>
    /// <param name="memberDepth">
    /// When this method returns, the number of member accesses between the root identifier and the end of the
    /// chain: 1 for <c>driver.StartAsync</c>, 2 for <c>driver.Session.StatusAsync</c>.
    /// </param>
    /// <returns>The root identifier's name, or <see langword="null"/> when the chain does not root in a simple identifier.</returns>
    /// <remarks>
    /// The depth mirrors the one the analyzers' own receiver walk reports, so that a fix can apply the same
    /// "on the driver itself" test the analyzer applied.
    /// </remarks>
    internal static string? GetRootIdentifierName(ExpressionSyntax expression, out int memberDepth)
    {
        memberDepth = 0;
        ExpressionSyntax current = expression;
        while (true)
        {
            switch (current)
            {
                case MemberAccessExpressionSyntax memberAccess:
                    memberDepth++;
                    current = memberAccess.Expression;
                    break;
                case MemberBindingExpressionSyntax memberBinding:
                    memberDepth++;
                    current = memberBinding.Ancestors()
                        .OfType<ConditionalAccessExpressionSyntax>()
                        .First(conditionalAccess => conditionalAccess.WhenNotNull.Span.Contains(memberBinding.Span))
                        .Expression;
                    break;
                case ParenthesizedExpressionSyntax parenthesized:
                    current = parenthesized.Expression;
                    break;
                case CastExpressionSyntax cast:
                    current = cast.Expression;
                    break;
                case PostfixUnaryExpressionSyntax postfix:
                    current = postfix.Operand;
                    break;
                case InvocationExpressionSyntax getModule when getModule.Expression.ChildNodes().LastOrDefault() is GenericNameSyntax { Identifier.ValueText: "GetModule" }:
                    current = getModule.Expression;
                    break;
                default:
                    return (current as IdentifierNameSyntax)?.Identifier.ValueText;
            }
        }
    }

    /// <summary>
    /// Determines whether an invocation calls <c>StartAsync</c> on the named driver, through whatever wrappers its
    /// receiver carries: <c>driver.StartAsync(url)</c>, <c>driver!.StartAsync(url)</c> or <c>driver?.StartAsync(url)</c>.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="driverVariableName">The name of the driver variable.</param>
    /// <returns><see langword="true"/> if the invocation starts the named driver; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The invoked name is the last token of the invocation's expression, for a member access and a member binding
    /// alike. The call must be on the driver itself, not on something reached through it: the lifecycle analyzers
    /// treat only a direct call as starting the driver, because a module can expose a <c>StartAsync</c> of its own
    /// (<c>driver.Tracing.StartAsync()</c>) that is a different lifecycle. A fix that matched the chain's root
    /// alone would take such a call for the start and move code to the wrong statement.
    /// </remarks>
    internal static bool IsStartAsyncOn(InvocationExpressionSyntax invocation, string? driverVariableName)
    {
        return invocation.Expression.GetLastToken().ValueText == "StartAsync"
            && GetRootIdentifierName(invocation.Expression, out int memberDepth) == driverVariableName
            && memberDepth == 1;
    }

    /// <summary>
    /// Registers the fix shared by BIDI001, BIDI002 and BIDI003: move the statement holding a
    /// registration call above the statement that starts the same driver.
    /// </summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The diagnostic being fixed.</param>
    /// <param name="registrationInvocation">The flagged registration call.</param>
    /// <param name="title">The title of the code action.</param>
    /// <param name="equivalenceKey">The equivalence key of the code action.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    /// <remarks>
    /// <para>
    /// The fix rearranges the top-level statements of a block-bodied method. The analyzers also fire in
    /// constructors and top-level programs, where that shape is absent; no fix is offered there.
    /// </para>
    /// <para>
    /// The registration may use locals declared after the start — <c>CustomModule module = new(driver);</c>
    /// between <c>StartAsync</c> and <c>RegisterModule(module)</c> is the documented idiom — so every
    /// local declaration it depends on, transitively, moves with it; moving the registration alone
    /// would put the use before the declaration (CS0841). A dependency or a registration that awaits or
    /// calls something asynchronous cannot be moved before the start (it may need the started driver), and a
    /// registration that is the
    /// embedded statement of an if or a loop cannot be hoisted without making it unconditional, so
    /// no fix is offered in those cases.
    /// </para>
    /// </remarks>
    internal static async Task RegisterMoveBeforeStartAsyncFixAsync(
        CodeFixContext context,
        Diagnostic diagnostic,
        InvocationExpressionSyntax registrationInvocation,
        string title,
        string equivalenceKey)
    {
        MethodDeclarationSyntax? method = registrationInvocation.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method?.Body is null)
        {
            return;
        }

        // The analyzers report only calls whose receiver roots in a tracked local, so the flagged
        // call always yields a name; the StartAsync search is filtered to the same driver, otherwise
        // the fix could move the registration before an unrelated receiver's StartAsync — possibly
        // ahead of the flagged driver's own declaration.
        // A registration is also reported where an IsStarted test proves the driver started, with no StartAsync in
        // the method to move it before.
        string driverVariableName = GetRootIdentifierName(registrationInvocation.Expression)!;
        StatementSyntax? startAsyncStatement = method.Body.Statements.FirstOrDefault(statement => statement.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation => IsStartAsyncOn(invocation, driverVariableName)));
        if (startAsyncStatement is null)
        {
            return;
        }

        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
        StatementSyntax registrationStatement = registrationInvocation.FirstAncestorOrSelf<StatementSyntax>()!;
        List<StatementSyntax>? statementsToMove = CollectStatementsToMove(semanticModel, method, registrationStatement, startAsyncStatement, driverVariableName);
        if (statementsToMove is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title,
                createChangedDocument: cancellationToken => MoveBeforeStartAsync(context.Document, method, statementsToMove, startAsyncStatement, cancellationToken),
                equivalenceKey),
            diagnostic);
    }

    private static List<StatementSyntax>? CollectStatementsToMove(SemanticModel semanticModel, MethodDeclarationSyntax method, StatementSyntax registrationStatement, StatementSyntax startAsyncStatement, string driverVariableName)
    {
        // The fix rearranges the statements of a single block, so it is offered only when the
        // registration is a statement of the very block that holds the start. Anything nested inside an
        // if, a loop or a try is conditional on that statement — hoisting it above the start would make
        // it unconditional — and a braced nested block is no different in that respect from an
        // unbraced embedded statement. Nesting also puts the dependency walk below out of reach of the
        // outer block, where a local the registration uses may be declared.
        if (registrationStatement.Parent is not BlockSyntax block || !ReferenceEquals(block, startAsyncStatement.Parent))
        {
            return null;
        }

        // A registration written in the statement that starts the driver, as an initializer of the same for statement say,
        // has no statement of its own to move.
        if (registrationStatement == startAsyncStatement)
        {
            return null;
        }

        // A statement moved across a preprocessor directive would change which configuration compiles it, and one that
        // sends a command, for an argument of the registration say, needs the started driver.
        if (block.ContainsDirectives || MayNeedStartedDriver(registrationStatement))
        {
            return null;
        }

        List<StatementSyntax> statementsToMove = [registrationStatement];
        List<StatementSyntax> statementsLeft = [];

        // Walk the statements between the start and the registration backwards, pulling in every
        // local declaration that a statement already being moved refers to by name, so that a
        // declaration's own dependencies are found in turn.
        HashSet<string> referencedNames = new(GetReferencedNames(registrationStatement).Select(name => name.ValueText));
        int registrationIndex = block.Statements.IndexOf(registrationStatement);
        for (int index = registrationIndex - 1; index >= 0; index--)
        {
            StatementSyntax candidate = block.Statements[index];
            if (candidate.SpanStart <= startAsyncStatement.SpanStart)
            {
                break;
            }

            if (candidate is LocalDeclarationStatementSyntax declaration
                && declaration.Declaration.Variables.Any(variable => referencedNames.Contains(variable.Identifier.ValueText)))
            {
                if (MayNeedStartedDriver(declaration))
                {
                    return null;
                }

                statementsToMove.Insert(0, declaration);
                referencedNames.UnionWith(GetReferencedNames(declaration).Select(name => name.ValueText));
            }
            else
            {
                statementsLeft.Add(candidate);
            }
        }

        // A statement that stays behind but writes or declares a name the moved statements read — an assignment, an out
        // or ref argument, or an out, pattern or deconstruction variable — would leave the moved code reading the
        // variable before it is assigned (CS0165) or declared (CS0841), or reading a stale value. One that uses an
        // object the moved statements read may change it (resolvers.Add(resolver)), and one that reads a variable the
        // moved statements write would read it too late. Decline rather than produce that. The start is passed over
        // too, and a local it declares cannot move with the registration.
        statementsLeft.Add(startAsyncStatement);
        HashSet<string> writtenNames = new(statementsToMove.SelectMany(GetWrittenNames).Select(name => name.ValueText));
        bool readsLocalOfStart = startAsyncStatement is LocalDeclarationStatementSyntax startDeclaration
            && startDeclaration.Declaration.Variables.Any(variable => referencedNames.Contains(variable.Identifier.ValueText));
        return readsLocalOfStart || statementsLeft.Any(statement => GetWrittenNames(statement).Any(name => referencedNames.Contains(name.ValueText))
            || GetReferencedNames(statement).Any(name => writtenNames.Contains(name.ValueText))
            || statement.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => referencedNames.Contains(name.Identifier.ValueText)
                && MayChangeObject(semanticModel, name, driverVariableName)))
            || new StatementMoveGuard(semanticModel, method, driverVariableName).ChangesProgram(statementsToMove, statementsLeft)
            ? null
            : statementsToMove;
    }

    /// <summary>
    /// Determines whether code that mentions a name may change the object the name holds.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="name">The name, where the code mentions it.</param>
    /// <param name="driverVariableName">The name of the driver variable.</param>
    /// <returns><see langword="true"/> if the object may be changed; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// What is done with the driver does not count: it does not change what a moved statement registers or sends.
    /// Neither does passing an object to an asynchronous method of the driver or its modules, which reads it:
    /// <c>driver.StartAsync(url, source.Token)</c>. A member read from a variable is judged by that variable, so that
    /// <c>other.Session</c> is not taken for <c>driver.Session</c>.
    /// </remarks>
    internal static bool MayChangeObject(SemanticModel semanticModel, IdentifierNameSyntax name, string? driverVariableName)
    {
        bool isMemberOfVariable = name.Parent is MemberBindingExpressionSyntax
            || (name.Parent is MemberAccessExpressionSyntax memberAccess
                && memberAccess.Name == name
                && memberAccess.Expression is not (ThisExpressionSyntax or BaseExpressionSyntax)
                && semanticModel.GetSymbolInfo(memberAccess.Expression).Symbol is not ITypeSymbol);
        return !isMemberOfVariable
            && name.Identifier.ValueText != driverVariableName
            && HoldsChangeableObject(semanticModel, name)
            && !(name.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault() is { } call
                && call.Expression.GetLastToken().ValueText.EndsWith("Async", StringComparison.Ordinal)
                && GetRootIdentifierName(call.Expression) == driverVariableName);
    }

    /// <summary>
    /// Determines whether a name is that of a variable or member that holds an object code using it may change.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> if it holds an instance of a class other than <see cref="string"/>, or of a structure whose members can be written; otherwise, including for the name of a type or a method, <see langword="false"/>.</returns>
    private static bool HoldsChangeableObject(SemanticModel semanticModel, IdentifierNameSyntax name)
    {
        return semanticModel.GetSymbolInfo(name).Symbol is not ITypeSymbol
            && semanticModel.GetTypeInfo(name).Type is { SpecialType: not SpecialType.System_String } type
            && (type.IsReferenceType || type is { TypeKind: TypeKind.Struct, IsReadOnly: false, OriginalDefinition.SpecialType: SpecialType.None });
    }

    /// <summary>
    /// Gets the names of the variables code assigns, increments or decrements, passes by <c>out</c> or <c>ref</c>, or
    /// declares inside an expression: as an <c>out</c> or pattern variable, or in a deconstruction.
    /// </summary>
    /// <param name="scope">The code.</param>
    /// <returns>The names, as they are written. The variables of a local declaration statement are not among them.</returns>
    internal static IEnumerable<SyntaxToken> GetWrittenNames(SyntaxNode scope)
    {
        foreach (SyntaxNode node in scope.DescendantNodes())
        {
            if (node is SingleVariableDesignationSyntax designation)
            {
                yield return designation.Identifier;
            }
            else if (node is IdentifierNameSyntax identifier && IsWritten(identifier))
            {
                yield return identifier.Identifier;
            }
        }
    }

    /// <summary>
    /// Gets every name code mentions.
    /// </summary>
    /// <param name="scope">The code.</param>
    /// <returns>The names, as they are written.</returns>
    internal static IEnumerable<SyntaxToken> GetReferencedNames(SyntaxNode scope)
    {
        return scope.DescendantNodes().OfType<IdentifierNameSyntax>().Select(identifier => identifier.Identifier);
    }

    private static bool IsWritten(IdentifierNameSyntax identifier)
    {
        // A member is written as the access that names it is, this.first = ..., and a target of a deconstruction,
        // (first, second) = ..., as the tuple around it is. Either may be in parentheses.
        SyntaxNode target = identifier;
        while (GetWrittenAs(target) is { } outer)
        {
            target = outer;
        }

        return target.Parent switch
        {
            AssignmentExpressionSyntax assignment => assignment.Left == target,
            ArgumentSyntax argument => argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword),
            PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => target.Parent.Kind() is SyntaxKind.PreIncrementExpression
                or SyntaxKind.PreDecrementExpression
                or SyntaxKind.PostIncrementExpression
                or SyntaxKind.PostDecrementExpression,
            _ => false,
        };
    }

    private static SyntaxNode? GetWrittenAs(SyntaxNode target)
    {
        return target.Parent switch
        {
            MemberAccessExpressionSyntax memberAccess when memberAccess.Name == target => memberAccess,
            ParenthesizedExpressionSyntax parenthesized => parenthesized,
            ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => tuple,
            _ => null,
        };
    }

    private static bool MayNeedStartedDriver(StatementSyntax statement)
    {
        return statement.DescendantNodes().Any(node => node is AwaitExpressionSyntax
            || (node is SimpleNameSyntax name && name.Identifier.ValueText.EndsWith("Async", StringComparison.Ordinal)));
    }

    private static async Task<Document> MoveBeforeStartAsync(
        Document document,
        MethodDeclarationSyntax method,
        List<StatementSyntax> statementsToMove,
        StatementSyntax startAsyncStatement,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;

        // Track every statement involved through the removal so the insertion point survives it.
        MethodDeclarationSyntax trackedMethod = method.TrackNodes(statementsToMove.Append(startAsyncStatement));
        List<StatementSyntax> trackedStatementsToMove = statementsToMove.Select(statement => trackedMethod.GetCurrentNode(statement)!).ToList();
        MethodDeclarationSyntax methodWithoutMoved = trackedMethod.RemoveNodes(trackedStatementsToMove, SyntaxRemoveOptions.KeepNoTrivia)!;
        StatementSyntax currentStartAsyncStatement = methodWithoutMoved.GetCurrentNode(startAsyncStatement)!;

        // Each moved statement keeps its own trivia: the comments above it and any comment on the same line.
        IEnumerable<StatementSyntax> movedCopies = trackedStatementsToMove.Select(statement => statement.WithTrailingTrivia(GetTrailingTriviaForMove(statement)));
        MethodDeclarationSyntax newMethod = methodWithoutMoved.InsertNodesBefore(currentStartAsyncStatement, movedCopies);

        return document.WithSyntaxRoot(root.ReplaceNode(method, newMethod));
    }

    private static bool IsCompletedTask(ExpressionSyntax expression)
    {
        // `Task.CompletedTask` however the Task type is spelled (Task, Tasks.Task,
        // System.Threading.Tasks.Task), and nothing else. A textual "ends with Task.CompletedTask"
        // test would also match a conditional whose *second* arm is Task.CompletedTask — an
        // expression that still yields a task to await — and drop it from the rewritten handler.
        ExpressionSyntax current = expression;
        while (current is ParenthesizedExpressionSyntax parenthesized)
        {
            current = parenthesized.Expression;
        }

        return current is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "CompletedTask" } completedTask
            && completedTask.Expression is SimpleNameSyntax { Identifier.ValueText: "Task" } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Task" };
    }

    private static ExpressionStatementSyntax CreateYieldStatement()
    {
        // Fully qualified so the fix compiles even without 'using System.Threading.Tasks;'; the
        // simplifier annotation lets the host reduce it to 'Task.Yield()' when the using exists.
        ExpressionSyntax taskType = SyntaxFactory.ParseExpression("System.Threading.Tasks.Task").WithAdditionalAnnotations(Simplifier.Annotation);
        return CreateAwaitStatement(
            SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, taskType, SyntaxFactory.IdentifierName("Yield"))));
    }

    // A throw expression cannot be a statement of its own (CS8115).
    private static ThrowStatementSyntax CreateThrowStatement(ThrowExpressionSyntax throwExpression)
    {
        return SyntaxFactory.ThrowStatement(throwExpression.Expression.WithoutTrivia())
            .WithThrowKeyword(SyntaxFactory.Token(SyntaxKind.ThrowKeyword).WithTrailingTrivia(SyntaxFactory.Space));
    }

    private static ExpressionStatementSyntax CreateAwaitStatement(ExpressionSyntax expression)
    {
        // `await` binds tighter than a binary (`??`, `as`), conditional, assignment, cast or switch
        // expression, so such an operand has to be parenthesized: `await cond ? a : b` re-parses as
        // `(await cond) ? a : b`. Those are the operand shapes a Task-typed expression can take;
        // primary expressions — calls, member accesses, names, object creations, and anything
        // already parenthesized — need no parentheses.
        ExpressionSyntax operand = expression.WithoutTrivia();
        if (operand is BinaryExpressionSyntax
            or ConditionalExpressionSyntax
            or AssignmentExpressionSyntax
            or CastExpressionSyntax
            or SwitchExpressionSyntax)
        {
            operand = SyntaxFactory.ParenthesizedExpression(operand);
        }

        return SyntaxFactory.ExpressionStatement(
            SyntaxFactory.AwaitExpression(
                SyntaxFactory.Token(SyntaxKind.AwaitKeyword).WithTrailingTrivia(SyntaxFactory.Space),
                operand));
    }

    /// <summary>
    /// Rewrites the return statements of a Task-returning lambda body for use in an async lambda:
    /// 'return Task.CompletedTask;' becomes 'return;' and 'return <task>;' becomes
    /// '{ await <task>; return; }'. Nested lambdas and local functions are left untouched.
    /// </summary>
    private sealed class ReturnStatementRewriter(SyntaxTrivia endOfLine) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? Visit(SyntaxNode? node)
        {
            return node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax ? node : base.Visit(node);
        }

        public override SyntaxNode? VisitReturnStatement(ReturnStatementSyntax node)
        {
            if (IsCompletedTask(node.Expression!))
            {
                return SyntaxFactory.ReturnStatement().WithTriviaFrom(node);
            }

            string indentation = GetIndentation(node);
            return CreateBlock(
                [CreateAwaitStatement(node.Expression!), SyntaxFactory.ReturnStatement()],
                indentation,
                indentation + "    ",
                endOfLine)
                .WithLeadingTrivia(node.GetLeadingTrivia())
                .WithTrailingTrivia(node.GetTrailingTrivia());
        }
    }
}

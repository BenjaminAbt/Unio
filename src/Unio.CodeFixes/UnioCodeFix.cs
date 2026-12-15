// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Unio.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UnioCodeFix)), Shared]
public sealed class UnioCodeFix : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["UNIO106"];
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        Diagnostic diagnostic = context.Diagnostics[0];
        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;
        InvocationExpressionSyntax call = (InvocationExpressionSyntax)root.FindNode(context.Span, getInnermostNodeForTie: true);
        string name = diagnostic.Properties["state"]!;
        if (call.Expression is not MemberAccessExpressionSyntax { Name: IdentifierNameSyntax }) return;

        var arguments = call.ArgumentList.Arguments;
        SyntaxToken state = SyntaxFactory.ParseToken("@" + name);
        for (int i = 0; i < arguments.Count; i++)
        {
            var lambda = (SimpleLambdaExpressionSyntax)arguments[i].Expression;
            if (string.Equals(lambda.Parameter.Identifier.ValueText, name, StringComparison.Ordinal)) return;
            var parameters = SyntaxFactory.ParameterList(SyntaxFactory.SeparatedList(new[] { SyntaxFactory.Parameter(state), lambda.Parameter }));
            var replacement = SyntaxFactory.ParenthesizedLambdaExpression(parameters, lambda.Body)
                .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.StaticKeyword)))
                .WithTriviaFrom(lambda);
            arguments = arguments.Replace(arguments[i], arguments[i].WithExpression(replacement));
        }

        arguments = arguments.Insert(0, SyntaxFactory.Argument(SyntaxFactory.IdentifierName(state)));
        var updated = call.WithArgumentList(call.ArgumentList.WithArguments(arguments)).WithAdditionalAnnotations(Formatter.Annotation);
        context.RegisterCodeFix(CodeAction.Create("Pass state to static callbacks",
            _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(call, updated))), "Unio.PassState"), diagnostic);
    }
}

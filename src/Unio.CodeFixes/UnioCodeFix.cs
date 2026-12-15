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
    public override ImmutableArray<string> FixableDiagnosticIds => ["UNIO101", "UNIO102", "UNIO103", "UNIO106", "UNIO108"];
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        Diagnostic diagnostic = context.Diagnostics[0];
        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;
        SyntaxNode node = root.FindNode(context.Span, getInnermostNodeForTie: true);
        var token = context.CancellationToken;
        var model = (await context.Document.GetSemanticModelAsync(token).ConfigureAwait(false))!;
        SyntaxNode target = node;
        SyntaxNode replacement;
        string title;

        switch (diagnostic.Id)
        {
            case "UNIO101":
                // Restrict the expansion to stable receivers, preserving the existing failure behavior.
                if (node is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax source, Parent: ReturnStatementSyntax statement } access ||
                    model.GetSymbolInfo(source, token).Symbol is not (ILocalSymbol or IParameterSymbol)) return;
                string suffix = access.Name.Identifier.ValueText.Substring(2);
                target = statement;
                title = $"Handle {suffix} explicitly with TryGet{suffix}";
                replacement = SyntaxFactory.ParseStatement($$"""
                    {
                        if ({{source}}.TryGet{{suffix}}(out var unioValue)) return unioValue;
                        throw new global::System.InvalidOperationException($"Cannot access {{suffix}} when the union holds T{ {{source}}.Index}.");
                    }
                    """);
                break;
            case "UNIO102":
                if (!diagnostic.Properties.TryGetValue("accessor", out string? accessor) ||
                    node is not MemberAccessExpressionSyntax { Parent: CastExpressionSyntax cast } boxed) return;
                title = $"Read {accessor} directly";
                target = cast;
                replacement = boxed.WithName(SyntaxFactory.IdentifierName(accessor!));
                break;
            case "UNIO103":
                if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax method } } map) return;
                string flat = "Flat" + method.Identifier.ValueText;
                replacement = map.ReplaceNode(method, SyntaxFactory.IdentifierName(flat).WithTriviaFrom(method));
                if (model.GetSpeculativeSymbolInfo(map.SpanStart, replacement, SpeculativeBindingOption.BindAsExpression).Symbol
                    is not IMethodSymbol { ContainingAssembly.Name: "Unio.Extensions" }) return;
                title = $"Compose the returning union with {flat}";
                break;
            case "UNIO108":
                var union = (INamedTypeSymbol)model.GetTypeInfo(node, token).ConvertedType!;
                string type = union.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                string first = union.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                bool ambiguous = union.TypeArguments.Skip(1).Contains(union.TypeArguments[0], SymbolEqualityComparer.Default);
                replacement = SyntaxFactory.ParseExpression(ambiguous
                    ? $"{type}.FromT0(default({first})!)"
                    : $"new {type}(default({first})!)");
                title = "Construct slot zero explicitly";
                break;
            default:
                var stateful = WithState((InvocationExpressionSyntax)node, diagnostic.Properties["state"]!);
                if (stateful is null) return;
                replacement = stateful;
                title = "Pass state to static callbacks";
                break;
        }

        var edited = context.Document.WithSyntaxRoot(root.ReplaceNode(target,
            replacement.WithTriviaFrom(target).WithAdditionalAnnotations(Formatter.Annotation)));
        // A changed inferred type or a conflicting identifier can also break a later statement.
        var after = (await edited.GetSemanticModelAsync(token).ConfigureAwait(false))!;
        if (after.GetDiagnostics(cancellationToken: token).Any(static d => d.Severity == DiagnosticSeverity.Error)) return;
        context.RegisterCodeFix(CodeAction.Create(title, _ => Task.FromResult(edited), diagnostic.Id), diagnostic);
    }

    private static InvocationExpressionSyntax? WithState(InvocationExpressionSyntax call, string name)
    {
        if (call.Expression is not MemberAccessExpressionSyntax { Name: IdentifierNameSyntax }) return null;

        var arguments = call.ArgumentList.Arguments;
        SyntaxToken state = SyntaxFactory.ParseToken("@" + name);
        for (int i = 0; i < arguments.Count; i++)
        {
            var lambda = (SimpleLambdaExpressionSyntax)arguments[i].Expression;
            if (string.Equals(lambda.Parameter.Identifier.ValueText, name, StringComparison.Ordinal)) return null;
            var parameters = SyntaxFactory.ParameterList(SyntaxFactory.SeparatedList(new[] { SyntaxFactory.Parameter(state), lambda.Parameter }));
            var replacement = SyntaxFactory.ParenthesizedLambdaExpression(parameters, lambda.Body)
                .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.StaticKeyword)))
                .WithTriviaFrom(lambda);
            arguments = arguments.Replace(arguments[i], arguments[i].WithExpression(replacement));
        }

        arguments = arguments.Insert(0, SyntaxFactory.Argument(SyntaxFactory.IdentifierName(state)));
        return call.WithArgumentList(call.ArgumentList.WithArguments(arguments));
    }
}

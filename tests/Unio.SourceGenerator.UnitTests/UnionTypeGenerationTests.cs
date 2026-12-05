// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Unio.SourceGenerator.UnitTests;

/// <summary>
/// Verifies when the generator marks named unions as C# 15 union types (<c>[Union]</c>): only if the
/// attribute type exists, the language version is C# 15 or later and the user has not applied it already.
/// </summary>
public class UnionTypeGenerationTests
{
    private const string UnionAttribute = "[global::System.Runtime.CompilerServices.Union]";

#if NET11_0_OR_GREATER
    private const string UnionAttributeDefinition = "";
#else
    // .NET 8-10 do not ship [Union]; a source definition exercises the generator's detection on every target framework.
    private const string UnionAttributeDefinition = """
        namespace System.Runtime.CompilerServices
        {
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct)]
            public sealed class UnionAttribute : System.Attribute;
        }

        """;
#endif

    [Fact]
    public void NamedUnion_ComplexCaseTypes_ProduceValidXmlDocumentation()
    {
        const string source = """
            [Unio.GenerateUnio]
            public partial class Documented : Unio.UnioBase<dynamic, System.Collections.Generic.List<int>>;
            """;

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation, documentationMode: DocumentationMode.Diagnose);
        Assert.Empty(result.Diagnostics);
        string generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("<c>dynamic</c>", generated, StringComparison.Ordinal);
        Assert.Contains("<c>List&lt;int&gt;</c>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken),
            static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning && !string.Equals(diagnostic.Id, "CS1591", StringComparison.Ordinal));
    }

    [Fact]
    public void NamedUnion_WithCSharp15_IsMarkedAsUnionType()
    {
        string source = UnionAttributeDefinition + "[Unio.GenerateUnio] public partial class Marked : Unio.UnioBase<int, string>;";

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);

        Assert.Empty(result.Diagnostics);
        Assert.Contains(UnionAttribute, Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_WithCSharp14_IsNotMarkedAsUnionType()
    {
        string source = UnionAttributeDefinition + "[Unio.GenerateUnio] public partial class Unmarked : Unio.UnioBase<int, string>;";

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation, LanguageVersion.CSharp14);

        Assert.Empty(result.Diagnostics);
        Assert.DoesNotContain(UnionAttribute, Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_WithExplicitUnionAttribute_IsNotMarkedTwice()
    {
        string source = UnionAttributeDefinition + """
            [Unio.GenerateUnio]
            [System.Runtime.CompilerServices.Union]
            public partial class AlreadyMarked : Unio.UnioBase<int, string>;
            """;

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);

        Assert.Empty(result.Diagnostics);
        Assert.DoesNotContain(UnionAttribute, Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_Constructors_UseUnioConstructor()
    {
        const string source = "[Unio.GenerateUnio] public partial class WithCtor : Unio.UnioBase<int, string>;";

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);

        string generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("public @WithCtor(int value) : base(new global::Unio.Unio<int, string>(value)) { }", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_WithUnioWithoutConstructors_ConvertsImplicitly()
    {
        // Unio before 3.0 had no public single-value constructors; the generated constructors then convert implicitly.
        const string source = """
            namespace Unio
            {
                public struct Unio<T0, T1>
                {
                    public static implicit operator Unio<T0, T1>(T0 value) => default;
                    public static implicit operator Unio<T0, T1>(T1 value) => default;
                }

                public abstract class UnioBase<T0, T1>(Unio<T0, T1> union)
                {
                    protected readonly Unio<T0, T1> _union = union;
                    public object? Value => null;
                }
            }

            [Unio.GenerateUnio] public partial class Legacy : Unio.UnioBase<int, string>;
            """;

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);

        string generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("public @Legacy(int value) : base((global::Unio.Unio<int, string>)value) { }", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_InterfaceObjectAndDynamicCases_OmitImplicitOperators()
    {
        const string source = """
            public interface IFoo;
            [Unio.GenerateUnio] public partial class Restricted : Unio.UnioBase<IFoo, object, int>;
            [Unio.GenerateUnio] public partial class Dynamic : Unio.UnioBase<dynamic, int>;
            """;

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);

        Assert.Empty(result.Diagnostics);
        string generated = string.Concat(result.GeneratedTrees.Select(static tree => tree.ToString()));
        Assert.DoesNotContain("implicit operator @Restricted(global::IFoo value)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("implicit operator @Restricted(object value)", generated, StringComparison.Ordinal);
        Assert.Contains("implicit operator @Restricted(int value)", generated, StringComparison.Ordinal);
        Assert.Contains("public @Restricted(global::IFoo value)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("implicit operator @Dynamic(dynamic value)", generated, StringComparison.Ordinal);
        Assert.Contains("implicit operator @Dynamic(int value)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_SelfAsCaseType_OmitsImplicitOperator()
    {
        const string source = "[Unio.GenerateUnio] public partial class Recursive : Unio.UnioBase<Recursive, int>;";

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);

        string generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.DoesNotContain("implicit operator @Recursive(global::Recursive value)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

#if !NET11_0_OR_GREATER
    [Fact]
    public void NamedUnion_WithoutUnionAttributeType_IsNotMarkedAsUnionType()
    {
        const string source = "[Unio.GenerateUnio] public partial class NoRuntimeSupport : Unio.UnioBase<int, string>;";

        GeneratorDriverRunResult result = TestCompilation.Run(source, out _);

        Assert.Empty(result.Diagnostics);
        Assert.DoesNotContain(UnionAttribute, Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
    }
#endif

#if NET11_0_OR_GREATER
    [Fact]
    public void NamedUnion_WithOlderBase_UsesValueForPatternMatching()
    {
        const string source = """
            namespace Unio
            {
                public struct Unio<T0, T1>
                {
                    public static implicit operator Unio<T0, T1>(T0 value) => default;
                    public static implicit operator Unio<T0, T1>(T1 value) => default;
                }

                public abstract class UnioBase<T0, T1>(Unio<T0, T1> union)
                {
                    protected readonly Unio<T0, T1> _union = union;
                    public object? Value => null;
                }
            }

            [Unio.GenerateUnio] public partial class Outcome : Unio.UnioBase<int, string>;
            public static class Use
            {
                public static int Evaluate(Outcome outcome) => outcome switch { int i => i, string s => s.Length, null => 0 };
            }
            """;

        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);
        Assert.Empty(result.Diagnostics);
        string generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("IUnionMembers.Value", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("TryGetValue", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedUnion_SwitchMissingCase_ReportsNonExhaustiveWarning()
    {
        const string source = """
            [Unio.GenerateUnio] public partial class Outcome : Unio.UnioBase<int, string, bool>;
            public static class Use
            {
                public static int Evaluate(Outcome outcome) => outcome switch { int i => i, string s => s.Length };
            }
            """;

        Diagnostic warning = Assert.Single(CompileDiagnostics(source), static d => string.Equals(d.Id, "CS8509", StringComparison.Ordinal));

        Assert.Contains("'bool'", warning.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void NamedUnion_SwitchAllCases_ReportsNoDiagnostics()
    {
        const string source = """
            [Unio.GenerateUnio] public partial class Outcome : Unio.UnioBase<int, string, bool>;
            public static class Use
            {
                public static int Evaluate(Outcome outcome) => outcome switch { int i => i, string s => s.Length, bool b => b ? 1 : 0 };
            }
            """;

        Assert.Empty(CompileDiagnostics(source));
    }

    [Fact]
    public void NamedUnion_PublicHelperConstructor_DoesNotIntroduceACaseType()
    {
        const string source = """
            [Unio.GenerateUnio]
            public partial class Outcome : Unio.UnioBase<int, string>
            {
                public Outcome(bool flag) : base(flag ? 1 : 0) { }
            }

            public static class Use
            {
                public static int Evaluate() => new Outcome(true) switch { int i => i, string s => s.Length };
                public static Outcome Convert(bool value) => value;
            }
            """;

        Diagnostic diagnostic = Assert.Single(CompileDiagnostics(source));
        Assert.Equal("CS0029", diagnostic.Id);
    }

    [Fact]
    public void TryGetValue_FalseBranch_ReportsPossibleNullForStructAndNamedUnion()
    {
        const string source = """
            [Unio.GenerateUnio] public partial class Outcome : Unio.UnioBase<int, string>;
            public static class Use
            {
                public static int Evaluate(Outcome named, Unio.Unio<int, string> generic)
                {
                    if (!named.TryGetValue(out string? fromNamed)) return fromNamed.Length;
                    if (!generic.TryGetValue(out string? fromGeneric)) return fromGeneric.Length;
                    return fromNamed.Length + fromGeneric.Length;
                }
            }
            """;

        Diagnostic[] diagnostics = CompileDiagnostics(source);
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, static diagnostic => Assert.Equal("CS8602", diagnostic.Id));
    }

    [Fact]
    public void GenericUnio_SwitchMissingCase_ReportsNonExhaustiveWarning()
    {
        const string source = """
            public static class Use
            {
                public static int Evaluate(Unio.Unio<int, string> union) => union switch { int i => i };
            }
            """;

        Diagnostic warning = Assert.Single(CompileDiagnostics(source), static d => string.Equals(d.Id, "CS8509", StringComparison.Ordinal));

        Assert.Contains("'string'", warning.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void GenericUnio_SwitchAllCases_ReportsNoDiagnostics()
    {
        const string source = """
            public static class Use
            {
                public static int Evaluate(Unio.Unio<int, string> union) => union switch { int i => i, string s => s.Length };
            }
            """;

        Assert.Empty(CompileDiagnostics(source));
    }

    [Fact]
    public void GenericUnio_PatternForNonCaseType_IsCompileError()
    {
        const string source = """
            public static class Use
            {
                public static bool IsLong(Unio.Unio<int, string> union) => union is long;
            }
            """;

        Assert.Contains(CompileDiagnostics(source), static d => string.Equals(d.Id, "CS8121", StringComparison.Ordinal) && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void GenericUnio_WithCSharp14_TypePatternReportsCS9327()
    {
        const string source = """
            public static class Use
            {
                public static bool IsFormattable(Unio.Unio<int, string> union) => union is System.IFormattable;
            }
            """;

        TestCompilation.Run(source, out Compilation compilation, LanguageVersion.CSharp14);

        Assert.Contains(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => string.Equals(d.Id, "CS9327", StringComparison.Ordinal));
    }

    [Fact]
    public void GenericUnio_WithCSharp14_PropertyPatternStillCompiles()
    {
        const string source = """
            public static class Use
            {
                public static bool IsFirst(Unio.Unio<int, string> union) => union is { IsT0: true };
            }
            """;

        TestCompilation.Run(source, out Compilation compilation, LanguageVersion.CSharp14);

        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void GenericUnio_PatternForOwnEquatableInterface_IsCompileError()
    {
        const string source = """
            public static class Use
            {
                public static bool IsEquatable(Unio.Unio<int, string> union) => union is System.IEquatable<Unio.Unio<int, string>>;
            }
            """;

        Assert.Contains(CompileDiagnostics(source), static d => string.Equals(d.Id, "CS8121", StringComparison.Ordinal) && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void GenericUnio_PatternForOwnFormattableInterface_CompilesWithoutDiagnostics()
    {
        // Compiles because a case type (int) implements IFormattable; at runtime it tests the stored value.
        const string source = """
            public static class Use
            {
                public static bool IsFormattable(Unio.Unio<int, string> union) => union is System.IFormattable;
            }
            """;

        Assert.Empty(CompileDiagnostics(source));
    }

    [Fact]
    public void GenericUnio_InterfaceCaseType_UnionConversionCompiles()
    {
        const string source = """
            public interface IFoo;
            public static class Use
            {
                public static Unio.Unio<IFoo, int> Convert(IFoo foo) => foo;
            }
            """;

        Assert.Empty(CompileDiagnostics(source));
    }

    /// <summary>Returns compiler diagnostics of at least warning severity for <paramref name="source"/> including generated code.</summary>
    private static Diagnostic[] CompileDiagnostics(string source)
    {
        GeneratorDriverRunResult result = TestCompilation.Run(source, out Compilation compilation);
        Assert.Empty(result.Diagnostics);

        return compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .ToArray();
    }
#endif
}

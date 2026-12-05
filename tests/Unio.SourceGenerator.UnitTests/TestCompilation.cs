// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Unio.SourceGenerator.UnitTests;

/// <summary>
/// Creates in-memory compilations against the current runtime and the Unio assembly and runs the
/// <see cref="UnioGenerator"/> on them.
/// </summary>
internal static class TestCompilation
{
    /// <summary>Compiles <paramref name="source"/>, runs the generator and returns its run result.</summary>
    /// <param name="source">The C# source to compile.</param>
    /// <param name="output">The compilation including the generated sources.</param>
    /// <param name="languageVersion">The C# language version to parse with.</param>
    /// <param name="documentationMode">The validation mode for XML documentation comments.</param>
    public static GeneratorDriverRunResult Run(string source, out Compilation output, LanguageVersion languageVersion = LanguageVersion.Preview,
        DocumentationMode documentationMode = DocumentationMode.Parse)
    {
        string[] assemblyPaths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        IEnumerable<MetadataReference> references = assemblyPaths.Select(static path => MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(GenerateUnioAttribute).Assembly.Location));
        CSharpParseOptions parseOptions = new(languageVersion, documentationMode);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratorTest",
            [CSharpSyntaxTree.ParseText(source, parseOptions, cancellationToken: TestContext.Current.CancellationToken)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new UnioGenerator().AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out output, out _, TestContext.Current.CancellationToken);
        return driver.GetRunResult();
    }
}

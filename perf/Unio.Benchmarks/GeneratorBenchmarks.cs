// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using BenchmarkDotNet.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Unio.SourceGenerator;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class GeneratorBenchmarks
{
    private CSharpCompilation _input = null!;
    private CSharpCompilation _edited = null!;
    private GeneratorDriver _warm = null!;

    [Params(10, 100, 1000)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
        var trees = Enumerable.Range(0, Count).Select(static n =>
            CSharpSyntaxTree.ParseText($"[Unio.GenerateUnio] public partial class U{n} : Unio.UnioBase<int,string>;"));
        _input = CSharpCompilation.Create("GeneratorBench", trees, references);
        _edited = _input.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class Other;"));
        _warm = Cold();
    }

    [Benchmark] public GeneratorDriver Cold() => CSharpGeneratorDriver.Create(new UnioGenerator()).RunGenerators(_input);
    [Benchmark] public GeneratorDriver UnrelatedEdit() => _warm.RunGenerators(_edited);
}

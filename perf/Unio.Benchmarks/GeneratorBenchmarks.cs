// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using BenchmarkDotNet.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Unio.SourceGenerator;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class GeneratorBenchmarks : GeneratorBenchmarkBase
{
    [Params(10, 100, 1000)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup() => Prepare(Count, static n => $"[Unio.GenerateUnio] public partial class U{n} : Unio.UnioBase<int,string>;");
}

[MemoryDiagnoser]
[ShortRunJob]
public class StructGeneratorBenchmarks : GeneratorBenchmarkBase
{
    [GlobalSetup]
    public void Setup() => Prepare(100, static n => $"[Unio.GenerateUnio(typeof(int),typeof(string))] public readonly partial struct U{n};");
}

public abstract class GeneratorBenchmarkBase
{
    private CSharpCompilation _input = null!;
    private CSharpCompilation _edited = null!;
    private GeneratorDriver _warm = null!;

    protected void Prepare(int count, Func<int, string> source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
        var trees = Enumerable.Range(0, count).Select(n => CSharpSyntaxTree.ParseText(source(n)));
        _input = CSharpCompilation.Create("GeneratorBench", trees, references);
        _edited = _input.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class Other;"));
        _warm = Cold();
        var result = _warm.GetRunResult();
        if (result.GeneratedTrees.Length != count || !result.Diagnostics.IsEmpty)
            throw new InvalidOperationException("The generator must emit one source per declaration without diagnostics.");
    }

    [Benchmark] public GeneratorDriver Cold() => CSharpGeneratorDriver.Create(new UnioGenerator()).RunGenerators(_input);
    [Benchmark] public GeneratorDriver UnrelatedEdit() => _warm.RunGenerators(_edited);
}

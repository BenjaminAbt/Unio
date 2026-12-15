// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved
// BenchmarkDotNet entry point – discovers and runs all benchmark classes in this assembly.

using BenchmarkDotNet.Running;

if (args.Contains("--verify-allocations", StringComparer.Ordinal))
{
    new Unio.Benchmarks.PipelineBenchmarks().VerifyAllocations();
    return;
}

if (args.Contains("--verify-jit", StringComparer.Ordinal))
{
    new Unio.Benchmarks.WideUnionBenchmarks().Verify();
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);

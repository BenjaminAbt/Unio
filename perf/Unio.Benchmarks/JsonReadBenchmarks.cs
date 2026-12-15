// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using BenchmarkDotNet.Attributes;
using Unio.SystemTextJson;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class JsonReadBenchmarks
{
    private readonly byte[] _input = """{"type":"number","value":42}"""u8.ToArray();
    private readonly JsonTypeInfo<Unio<int, string>> _info =
        new UnioJsonConverter<int, string>(BenchPayloads.Default, "number", "text").CreateTypeInfo();

    [Benchmark(Baseline = true)]
    public int Document()
    {
        using JsonDocument document = JsonDocument.Parse(_input);
        var root = document.RootElement;
        return root.GetProperty("type").ValueEquals("number")
            ? root.GetProperty("value").Deserialize(BenchPayloads.Default.Int32)
            : throw new JsonException();
    }

    [Benchmark]
    public int Reader() => JsonSerializer.Deserialize(_input, _info).AsT0;
}

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(string))]
internal partial class BenchPayloads : JsonSerializerContext;

// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Unio.AspNetCore.MinimalApi;
using Unio.Types;

namespace Unio.AspNetCore.UnitTests.MinimalApi;

[GenerateUnio]
internal partial class NamedResponse : UnioBase<ResponseBody, NotFound>;

public class ExtendedHttpTests
{
    private static int? Status(IResult result) => Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode;

    [Fact]
    public void OriginalConventionsAndRuntimeMarkersArePreserved()
    {
        Assert.Equal(404, Status(new Unio<object, string>((object)new NotFound()).ToHttpResult()));
        Assert.Equal(200, Status(new Unio<object, string>((object)42).ToHttpResult()));
        Assert.Equal(200, Status(new Unio<Created<int>, string>(new Created<int>(7)).ToHttpResult()));
        Assert.Equal(200, Status(new Unio<string?, int>((string?)null).ToHttpResult()));
        Assert.Equal(404, Status(new NamedResponse(new NotFound()).ToHttpResult()));
    }

    [Fact]
    public void CachedConventionRespectsPolicyChangesAndKeepsErrorsSeparate()
    {
        UnioHttpOptions options = new();
        Unio<int, NotFound> missing = new NotFound();
        var problem = missing.ToMappedHttpResult(options);
        Assert.Equal(404, Status(problem));
        Assert.NotSame(problem, missing.ToMappedHttpResult(options));
        options.UseProblemDetails = false;
        Assert.False(missing.ToMappedHttpResult(options) is IValueHttpResult);
        options.UseProblemDetails = true;
        options.Map<NotFound>(410);
        Assert.Equal(410, Status(missing.ToMappedHttpResult(options)));
        Assert.Equal(404, Status(missing.ToMappedHttpResult()));
        Unio<object, int> exception = (object)new IOException();
        Assert.Equal(500, Status(exception.ToMappedHttpResult()));
    }

    [Fact]
    public void ExtendedRulesMapPayloadsAndErrors()
    {
        static IResult Map<T>(T value, UnioHttpOptions? options = null)
            => new Unio<T, string>(value).ToMappedHttpResult(options);
        Assert.Equal(201, Status(Map(new Created<int>(7))));
        Assert.Equal(7, Assert.IsAssignableFrom<IValueHttpResult>(Map(new Created<int>(7))).Value);
        Assert.Equal(404, Status(Map(new NotFound<int>(7))));
        Assert.Equal(400, Status(Map(new ValidationError("bad"))));
        Assert.Equal(400, Status(Map(new ValidationError<string>("bad"))));
        Assert.Equal(429, Status(Map(new RateLimited())));
        Assert.Equal(500, Status(Map(new Error<string>("private"))));
        Assert.Equal("private", ((IUnioPayload)new Error<string>("private")).Payload);
        Assert.Equal(204, Status(Map(new NoContent())));
        Assert.Equal(200, Status(Map(42)));
        Assert.Equal(200, Status(Map(new Updated<int>(42))));
        Assert.Equal(200, Status(Map(new Success<int>(42))));
        Assert.Equal(200, Status(Map(new Result<int>(42))));
        UnioHttpOptions plain = new() { UseProblemDetails = false };
        Assert.Equal(400, Status(Map(new ValidationError("bad"), plain)));
        Assert.Equal(400, Status(Map(new ValidationError<int>(3), plain)));
        Assert.Equal(200, Status(Map(new List<int>())));
        Assert.Equal(404, Status(Map(new NotFound<int>(7), plain)));
        Assert.Equal(500, Status(Map(new Error<string>("private"), plain)));
        Assert.Equal(403, Status(Map(new Forbidden(), plain)));
        using ServiceProvider services = new ServiceCollection().AddUnio(static options =>
        {
            options.Map<NotFound>(410);
            options.Map<int>(202, typeof(int), static n => Results.Accepted(value: n));
        }).BuildServiceProvider();
        var configured = services.GetRequiredService<UnioHttpOptions>();
        Assert.Equal(410, Status(Map(new NotFound(), configured)));
        Assert.Equal(202, Status(Map(7, configured)));
    }

    [Fact]
    public async Task CreatedUsesPayloadMetadataAndOpenApiAgrees()
    {
        Unio<Created<ResponseBody>, ValidationError> union = new Created<ResponseBody>(new ResponseBody(7));
        await using WebApplication app = WebApplication.CreateBuilder().Build();
        UnioHttpOptions options = new();
        app.MapGet("/item", () => union.ToMappedHttpResult(options, ResponseJsonContext.Default))
            .ProducesUnio<Created<ResponseBody>, ValidationError>(options);
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints));
        var responses = endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>();
        Assert.Contains(responses, static m => m.StatusCode == 201 && m.Type == typeof(ResponseBody));
        Assert.Contains(responses, static m => m.StatusCode == 400 && m.Type == typeof(Microsoft.AspNetCore.Mvc.ProblemDetails));
        DefaultHttpContext context = new() { RequestServices = app.Services };
        using MemoryStream stream = new();
        context.Response.Body = stream;
        await union.ToMappedHttpResult(options, ResponseJsonContext.Default).ExecuteAsync(context);
        Assert.Equal(201, context.Response.StatusCode);
        Assert.Equal("""{"value":7}""", System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Fact]
    public async Task AllGeneratedOverloadsUseTheLastCase()
    {
        await using WebApplication app = WebApplication.CreateBuilder().Build();
        RouteHandlerBuilder builder = app.MapGet("/", static () => Results.Ok());
        Type[] types = [typeof(int), typeof(string), typeof(bool), typeof(byte), typeof(decimal), typeof(long), typeof(float),
            typeof(double), typeof(short), typeof(uint), typeof(ulong), typeof(char), typeof(sbyte), typeof(ushort), typeof(Guid),
            typeof(TimeSpan), typeof(DateTime), typeof(DateTimeOffset), typeof(Uri), typeof(NotFound)];
        foreach (MethodInfo method in typeof(UnioResultExtensions).GetMethods(BindingFlags.Static | BindingFlags.Public)
            .Where(static m => m.IsGenericMethodDefinition))
        {
            int n = method.GetGenericArguments().Length;
            Type[] args = [.. types.Take(n - 1), typeof(NotFound)];
            MethodInfo closed = method.MakeGenericMethod(args);
            if (method.Name is "ProducesUnio")
            {
                Assert.Same(builder, closed.Invoke(null, [builder, null]));
                continue;
            }

            Type receiver = closed.GetParameters()[0].ParameterType;
            if (receiver.IsByRef) receiver = receiver.GetElementType()!;
            object value = receiver.IsAbstract
                ? Activator.CreateInstance(typeof(ExtendedHttpTests).GetNestedType($"Response{n}", BindingFlags.NonPublic)!)!
                : Activator.CreateInstance(receiver, new NotFound())!;
            object?[] parameters = closed.GetParameters().Length switch
            {
                1 => [value],
                2 => [value, ResponseJsonContext.Default],
                _ => [value, null, null]
            };
            Assert.Equal(404, Status((IResult)closed.Invoke(null, parameters)!));
            if (parameters.Length == 3)
            {
                parameters[1] = new UnioHttpOptions { UseProblemDetails = false };
                Assert.Equal(404, Status((IResult)closed.Invoke(null, parameters)!));
            }
        }
    }

    private sealed class Response2() : UnioBase<int, NotFound>(new NotFound());
    private sealed class Response3() : UnioBase<int, string, NotFound>(new NotFound());
    private sealed class Response4() : UnioBase<int, string, bool, NotFound>(new NotFound());
    private sealed class Response5() : UnioBase<int, string, bool, byte, NotFound>(new NotFound());
    private sealed class Response6() : UnioBase<int, string, bool, byte, decimal, NotFound>(new NotFound());
    private sealed class Response7() : UnioBase<int, string, bool, byte, decimal, long, NotFound>(new NotFound());
    private sealed class Response8() : UnioBase<int, string, bool, byte, decimal, long, float, NotFound>(new NotFound());
    private sealed class Response9() : UnioBase<int, string, bool, byte, decimal, long, float, double, NotFound>(new NotFound());
    private sealed class Response10() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, NotFound>(new NotFound());
    private sealed class Response11() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, NotFound>(new NotFound());
    private sealed class Response12() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, NotFound>(new NotFound());
    private sealed class Response13() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, NotFound>(new NotFound());
    private sealed class Response14() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, NotFound>(new NotFound());
    private sealed class Response15() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, ushort, NotFound>(new NotFound());
    private sealed class Response16() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, ushort, Guid, NotFound>(new NotFound());
    private sealed class Response17() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, ushort, Guid, TimeSpan, NotFound>(new NotFound());
    private sealed class Response18() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, ushort, Guid, TimeSpan, DateTime, NotFound>(new NotFound());
    private sealed class Response19() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, ushort, Guid, TimeSpan, DateTime, DateTimeOffset, NotFound>(new NotFound());
    private sealed class Response20() : UnioBase<int, string, bool, byte, decimal, long, float, double, short, uint, ulong, char, sbyte, ushort, Guid, TimeSpan, DateTime, DateTimeOffset, Uri, NotFound>(new NotFound());
}

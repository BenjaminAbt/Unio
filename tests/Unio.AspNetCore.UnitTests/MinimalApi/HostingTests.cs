// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Unio.AspNetCore.MinimalApi;
using Unio.Types;

namespace Unio.AspNetCore.UnitTests.MinimalApi;

[GenerateUnio(typeof(int), typeof(NotFound))]
internal readonly partial struct StatusResult;

public class HostingTests
{
    [Fact]
    public async Task HostsShareOnePolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddUnio(static options => options.Map<NotFound>(410));
        await using var app = builder.Build();
        var options = app.Services.GetRequiredService<UnioHttpOptions>();
        NamedResponse response = new NotFound();
        static IResult Map(NamedResponse value, UnioHttpOptions policy) => value.ToMappedHttpResult(policy);
        var route = app.MapGet("/a", () => response).MapUnioResults<NamedResponse>(Map).ProducesNamedUnio<NamedResponse>(options);
        app.MapGet("/b", static () => Results.Ok()).ProducesNamedUnio<StatusResult>(options);
        Assert.Throws<InvalidOperationException>(() => route.ProducesNamedUnio<int>(options));
        foreach (var endpoint in ((IEndpointRouteBuilder)app).DataSources.SelectMany(static s => s.Endpoints))
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>(), static m => m.StatusCode == 410);

        var filter = new UnioEndpointFilter<NamedResponse>(Map);
        DefaultHttpContext http = new() { RequestServices = app.Services };
        var invocation = EndpointFilterInvocationContext.Create(http);
        Assert.Equal(42, await filter.InvokeAsync(invocation, static _ => new((object)42)));
        var result = Assert.IsAssignableFrom<IResult>(await filter.InvokeAsync(invocation, _ => new((object)response)));
        await result.AsActionResult().ExecuteResultAsync(new ActionContext { HttpContext = http });
        Assert.Equal(410, http.Response.StatusCode);
    }

    [Fact]
    public async Task BroadSlotsNeverExposeExceptionsAsSuccessBodies()
    {
        await using var app = WebApplication.CreateBuilder().Build();
        UnioHttpOptions policy = new();
        var error = new FileNotFoundException("secret");
        Unio<int, IOException> broad = error;
        Unio<int, object> boxed = error;
        Assert.Equal(500, Assert.IsAssignableFrom<IStatusCodeHttpResult>(broad.ToHttpResult()).StatusCode);
        Assert.Equal(500, Assert.IsAssignableFrom<IStatusCodeHttpResult>(new Unio<int, IOException?>((IOException?)null).ToHttpResult()).StatusCode);
        Assert.Equal(500, Assert.IsAssignableFrom<IStatusCodeHttpResult>(boxed.ToMappedHttpResult(policy)).StatusCode);
        policy.Map<IOException>(200);
        Assert.Equal(500, Assert.IsAssignableFrom<IStatusCodeHttpResult>(broad.ToMappedHttpResult(policy)).StatusCode);
        policy.Map<FileNotFoundException>(404);
        policy.Map<ArgumentException>(422);
        policy.Map<int>(201);
        app.MapGet("/file", static () => Results.Ok()).ProducesUnio<int, IOException>(policy);
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(static s => s.Endpoints));
        var responses = endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>();
        Assert.Contains(responses, static m => m.StatusCode == 404 && m.Type == typeof(ProblemDetails));
        Assert.Contains(responses, static m => m.StatusCode == 500);
        Assert.DoesNotContain(responses, static m => m.StatusCode == 422);

        foreach (bool useHandler in new[] { false, true })
        {
            DefaultHttpContext http = new() { RequestServices = app.Services };
            using MemoryStream stream = new();
            http.Response.Body = stream;
            if (useHandler)
                Assert.True(await new UnioExceptionHandler(policy).TryHandleAsync(http, error, TestContext.Current.CancellationToken));
            else
                await broad.ToMappedHttpResult(policy).ExecuteAsync(http);
            Assert.Equal(404, http.Response.StatusCode);
            var body = System.Text.Encoding.UTF8.GetString(stream.ToArray());
            Assert.Contains("404", body, StringComparison.Ordinal);
            Assert.DoesNotContain("secret", body, StringComparison.Ordinal);
            Assert.DoesNotContain("stackTrace", body, StringComparison.Ordinal);
        }
        policy.Map<IOException>(400);
        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(broad.ToMappedHttpResult(policy)).StatusCode);
    }

    [Fact]
    public async Task OnlyConfiguredExceptionsAreHandled()
    {
        await using var app = WebApplication.CreateBuilder().Build();
        UnioHttpOptions policy = new();
        var handler = new UnioExceptionHandler(policy);
        var token = TestContext.Current.CancellationToken;
        DefaultHttpContext Context() => new() { RequestServices = app.Services };
        Assert.False(await handler.TryHandleAsync(Context(), new OperationCanceledException(), token));
        Assert.False(await handler.TryHandleAsync(Context(), new Exception(), token));
        policy.Map<IOException>(200);
        Assert.False(await handler.TryHandleAsync(Context(), new IOException(), token));
        policy.Map<IOException>(400);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(
            new Unio<int, FileNotFoundException>(new FileNotFoundException()).ToMappedHttpResult(policy)).StatusCode);
        var http = Context();
        using MemoryStream stream = new();
        http.Response.Body = stream;
        Assert.True(await handler.TryHandleAsync(http, new FileNotFoundException("secret"), token));
        Assert.Equal(400, http.Response.StatusCode);
        Assert.DoesNotContain("secret", System.Text.Encoding.UTF8.GetString(stream.ToArray()), StringComparison.Ordinal);
        policy.UseProblemDetails = false;
        Assert.True(await handler.TryHandleAsync(Context(), new IOException(), token));
        policy.Map<FileNotFoundException>(422, null, static _ => Results.StatusCode(422));
        var exact = Context();
        Assert.True(await handler.TryHandleAsync(exact, new FileNotFoundException(), token));
        Assert.Equal(422, exact.Response.StatusCode);
    }
}

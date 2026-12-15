// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Unio.AspNetCore.MinimalApi;

/// <summary>Adapts the registered Unio policy to ASP.NET Core hosting APIs.</summary>
public static class UnioHosting
{
    /// <summary>Returns an MVC action result backed by the same HTTP response.</summary>
    public static IActionResult AsActionResult(this IResult result) => new Adapter(result);

    private sealed class Adapter(IResult result) : IActionResult
    {
        public Task ExecuteResultAsync(ActionContext context) => result.ExecuteAsync(context.HttpContext);
    }

    /// <summary>Maps a typed endpoint result using the application's registered Unio options.</summary>
    public static RouteHandlerBuilder MapUnioResults<T>(this RouteHandlerBuilder builder, Func<T, UnioHttpOptions, IResult> map)
        => builder.AddEndpointFilter(new UnioEndpointFilter<T>(map));

    /// <summary>Describes a generated class or struct from its declared cases.</summary>
    public static RouteHandlerBuilder ProducesNamedUnio<T>(this RouteHandlerBuilder builder, UnioHttpOptions options)
    {
        var attribute = typeof(T).GetCustomAttribute<GenerateUnioAttribute>()
            ?? throw new InvalidOperationException("Expected a named union.");
        Type[] types = attribute.Cases.Length == 0 ? typeof(T).BaseType!.GetGenericArguments() : attribute.Cases;
        return UnioResultExtensions.Describe(builder, options, types);
    }
}

/// <summary>Maps only results of the configured type and preserves other filter results.</summary>
public sealed class UnioEndpointFilter<T>(Func<T, UnioHttpOptions, IResult> map) : IEndpointFilter
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        object? response = await next(context).ConfigureAwait(false);
        return response is T value ? map(value, context.HttpContext.RequestServices.GetRequiredService<UnioHttpOptions>()) : response;
    }
}

/// <summary>Opt-in exception handling for explicit error mappings only.</summary>
public sealed class UnioExceptionHandler(UnioHttpOptions options) : IExceptionHandler
{
    /// <inheritdoc/>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException || !options.TryRule(exception.GetType(), out var rule) || rule.Status < 400)
            return false;
        cancellationToken.ThrowIfCancellationRequested();
        IResult result = rule.Handler?.Invoke(exception) ?? (options.UseProblemDetails
            ? Results.Problem(statusCode: rule.Status)
            : Results.StatusCode(rule.Status));
        await result.ExecuteAsync(httpContext).ConfigureAwait(false);
        return true;
    }
}

// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Unio.Types;

namespace Unio.AspNetCore.MinimalApi;

/// <summary>Extended HTTP conventions. Configure once before handling requests.</summary>
public sealed class UnioHttpOptions
{
    internal static readonly UnioHttpOptions Default = new();
    internal readonly Dictionary<Type, (int Status, Type? Body, Func<object?, IResult>? Handler)> Rules = [];

    internal bool TryRule(Type type, out (int Status, Type? Body, Func<object?, IResult>? Handler) rule)
    {
        if (Rules.Count != 0)
        {
            for (Type? current = type; current is not null; current = current.BaseType)
            {
                if (Rules.TryGetValue(current, out rule)) return true;
            }
        }

        rule = default;
        return false;
    }

    /// <summary>Returns ProblemDetails for error responses unless a custom handler is supplied.</summary>
    public bool UseProblemDetails { get; set; } = true;

    /// <summary>Maps a case to an empty status response or a problem response for errors.</summary>
    public void Map<T>(int statusCode) => Rules[typeof(T)] = (statusCode, null, null);

    /// <summary>Supplies a custom result factory and describes its response for OpenAPI.</summary>
    public void Map<T>(int statusCode, Type? bodyType, Func<T, IResult> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Rules[typeof(T)] = (statusCode, bodyType, value => handler((T)value!));
    }
}

public static partial class UnioResultExtensions
{
    /// <summary>Registers a singleton configuration for injection into Minimal API handlers.</summary>
    public static IServiceCollection AddUnio(this IServiceCollection services, Action<UnioHttpOptions> configure)
    {
        UnioHttpOptions options = new();
        configure(options);
        return services.AddSingleton(options);
    }

    private readonly record struct Mapping(UnioHttpOptions? Options, JsonSerializerContext? Context)
    {
        internal static Mapping WithContext(JsonSerializerContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            return new(null, context);
        }
    }

    private static class Marker<T>
    {
        internal static readonly IResult? Result = GetMarker(typeof(T));
    }

    private static IResult? GetMarker(Type type)
    {
        if (type == typeof(BadRequest)) return Results.BadRequest();
        if (type == typeof(Unauthorized)) return Results.StatusCode(401);
        if (type == typeof(Forbidden)) return Results.StatusCode(403);
        if (type == typeof(NotFound)) return Results.NotFound();
        if (type == typeof(Conflict)) return Results.Conflict();
        if (type == typeof(Created)) return Results.StatusCode(201);
        if (type == typeof(Accepted)) return Results.Accepted();
        if (type == typeof(NoContent)) return Results.NoContent();
        return null;
    }

    // Cache only the convention. ProblemDetails and custom handlers are request-specific.
    private static class Convention<T>
    {
        internal static readonly Rule Rule = Resolve(typeof(T), UnioHttpOptions.Default);
    }

    private static IResult Map<T>(Mapping mapping, T value)
    {
        if (mapping.Options is null)
        {
            if (value is Exception || typeof(Exception).IsAssignableFrom(typeof(T))) return Results.StatusCode(500);
            if (Marker<T>.Result is { } result) return result;
            // Keep runtime marker detection for object, interface and nullable slots.
            if (value is not null && value.GetType() != typeof(T) && GetMarker(value.GetType()) is { } boxed) return boxed;
            return Body(value, 200, mapping.Context);
        }

        // Exceptions follow the same most-specific policy as the exception handler.
        Rule rule = mapping.Options.Rules.Count == 0 && mapping.Options.UseProblemDetails && value is not Exception
            ? Convention<T>.Rule
            : Resolve(value is Exception exception ? exception.GetType() : typeof(T), mapping.Options);
        if (rule.Handler is not null) return rule.Handler(value);
        if (rule.Problem)
        {
            return Results.Problem(statusCode: rule.Status, detail: value is ValidationError error ? error.Message : null);
        }

        if (rule.Body is null) return Results.StatusCode(rule.Status);
        return Body(value is IUnioPayload payload ? payload.Payload : value, rule.Status, mapping.Context);
    }

    private static IResult Body<T>(T value, int status, JsonSerializerContext? context)
    {
        if (value is null) return Results.StatusCode(status);
        if (context is null)
        {
            return status switch
            {
                201 => Results.Created((string?)null, value),
                400 => Results.BadRequest(value),
                404 => Results.NotFound(value),
                _ => Results.Ok(value)
            };
        }
        JsonTypeInfo info = context.GetTypeInfo(value.GetType())
            ?? throw new NotSupportedException($"No JSON metadata for '{value.GetType()}'. Add the response body type to the source-generated JsonSerializerContext.");
        return Results.Json(value, info, statusCode: status);
    }

    private readonly record struct Rule(int Status, Type? Body, bool Problem = false, Func<object?, IResult>? Handler = null);

    private static Rule Resolve(Type type, UnioHttpOptions? options)
    {
        int status = 200;
        Type? body = type;
        bool exception = typeof(Exception).IsAssignableFrom(type);
        if (options is not null && options.TryRule(type, out var custom) && (!exception || custom.Status >= 400))
        {
            if (custom.Handler is not null) return new(custom.Status, custom.Body, Handler: custom.Handler);
            status = custom.Status;
            body = null;
        }
        else if (exception)
        {
            status = 500;
            body = null;
        }
        else if (GetMarker(type) is IStatusCodeHttpResult marker)
        {
            status = marker.StatusCode!.Value;
            body = null;
        }
        else if (options is not null)
        {
            if (type == typeof(RateLimited))
            {
                status = 429;
                body = null;
            }
            else if (type == typeof(ValidationError))
            {
                status = 400;
            }
            else if (type.IsGenericType && typeof(IUnioPayload).IsAssignableFrom(type))
            {
                Type definition = type.GetGenericTypeDefinition();
                body = type.GetGenericArguments()[0];
                if (definition == typeof(Created<>)) status = 201;
                if (definition == typeof(NotFound<>)) status = 404;
                if (definition == typeof(ValidationError<>)) status = 400;
                if (definition == typeof(Error<>))
                {
                    status = 500;
                    body = null;
                }
            }
        }

        return status >= 400 && options?.UseProblemDetails == true
            ? new(status, typeof(ProblemDetails), Problem: true)
            : new(status, body);
    }

    internal static RouteHandlerBuilder Describe(RouteHandlerBuilder builder, UnioHttpOptions? options, Type[] cases)
    {
        foreach (Type type in cases)
        {
            Add(Resolve(type, options));
            if (options is null) continue;
            foreach (Type candidate in options.Rules.Keys)
            {
                if (candidate != type && typeof(Exception).IsAssignableFrom(candidate) && type.IsAssignableFrom(candidate))
                    Add(Resolve(candidate, options));
            }
        }

        return builder;

        void Add(Rule rule)
        {
            if (rule.Problem) builder.ProducesProblem(rule.Status);
            else builder.Produces(rule.Status, rule.Body);
        }
    }
}

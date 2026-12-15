# Unio.AspNetCore

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

ASP.NET Core integration for Unio discriminated unions.

Targets .NET 8, .NET 9, .NET 10 and .NET 11. Supports generic unions and named classes with 2–20 branches. For generated structs, call `AsUnion()` before invoking these extensions.

## Native AOT

The package enables `IsAotCompatible`. For response bodies, pass a source-generated JSON context:

```csharp
using System.Text.Json.Serialization;
using Unio;
using Unio.AspNetCore.MinimalApi;
using Unio.Types;

var builder = WebApplication.CreateSlimBuilder(args);
var app = builder.Build();
app.MapGet("/users/{id:int}", (int id) =>
{
    Unio<User, NotFound> result = id == 1 ? new User(1, "Ada") : new NotFound();
    return result.ToHttpResult(ApiJsonContext.Default);
});
app.Run();

public sealed record User(int Id, string Name);

[JsonSerializable(typeof(User))]
internal partial class ApiJsonContext : JsonSerializerContext;
```

Enable `<PublishAot>true</PublishAot>` in the application project and publish for a concrete runtime identifier. The context must contain every possible response body type, including concrete derived types. Marker responses and null values do not require JSON metadata; null produces an empty 200 response. Missing metadata throws `NotSupportedException` rather than falling back to reflection.

Alternatively, register the context through `ConfigureHttpJsonOptions` and use the existing parameterless `ToHttpResult()` overload. AOT applications must provide JSON metadata through one of these paths.

`VerifyReferenceAotCompatibility` is disabled only for this extension because `Microsoft.AspNetCore.App` references framework assemblies that lack AOT metadata. AOT/trim analyzers remain enabled. The [runnable example](https://github.com/BenjaminAbt/Unio/tree/main/samples/Unio.AspNetCore.NativeAot) validates native JSON execution in CI.

## Minimal API Integration

Automatically maps `Unio<...>` types containing known marker types to HTTP status codes:

```csharp
using Unio.AspNetCore.MinimalApi;

app.MapGet("/users/{id}", (int id, IUserService svc) =>
{
    Unio<User, NotFound, Forbidden> result = svc.GetUser(id);
    return result.ToHttpResult(); // User→200, NotFound→404, Forbidden→403
});
```

### Convention Mapping

| Marker Type    | HTTP Status |
|----------------|-------------|
| `BadRequest`   | 400         |
| `Unauthorized` | 401         |
| `Forbidden`    | 403         |
| `NotFound`     | 404         |
| `Conflict`     | 409         |
| `Created`      | 201         |
| `Accepted`     | 202         |
| `NoContent`    | 204         |
| `Exception` | 500 with no body |
| *(other)*      | 200 OK      |

## Extended mapping and OpenAPI

Existing `ToHttpResult()` calls retain the table above, including the 200 response for payload wrappers. Opt in with `ToMappedHttpResult()`. It selects the declared slot, unwraps the built-in result wrappers, and maps errors to ProblemDetails. Custom rules take precedence.

| Case | Default extended result |
| --- | --- |
| `Created<T>` | 201 with the wrapped value |
| `Success<T>`, `Updated<T>`, `Result<T>` | 200 with the wrapped value |
| `NotFound<T>` | 404 |
| `ValidationError`, `ValidationError<T>` | 400 |
| `RateLimited` | 429 |
| `Error<T>` | 500 with private details omitted |

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddUnio(options =>
{
    options.Map<NotFound>(410);
    options.Map<Conflict>(409, typeof(string), static _ => Results.Conflict("Already exists"));
});

var app = builder.Build();
var options = app.Services.GetRequiredService<UnioHttpOptions>();
app.MapGet("/users/{id:int}", (int id) =>
{
    Unio<User, NotFound, Conflict> user = FindUser(id);
    return user.ToMappedHttpResult(options);
}).ProducesUnio<User, NotFound, Conflict>(options);
```

Pass the same options instance to the endpoint and metadata builder. For the original conventions, omit options on `ProducesUnio`. A parameterless `ToMappedHttpResult()` uses the built-in extended rules. Pass `new UnioHttpOptions()` to describe those rules. The optional JSON context covers the unwrapped response types. Custom handlers supply their own serialization and must match the declared status and body type.

Set `UseProblemDetails = false` for empty marker errors and raw validation or missing-key payloads. Treat the plain `ValidationError.Message` as client-visible text. Configure options during startup before processing requests.

## Shared HTTP policy

Register `services.AddUnio(o => o.Map<DomainError>(422))`. The nearest configured base class of the declared case supplies the fallback policy. Exact rules take precedence. Exception values use the runtime exception type and its nearest configured base class, just like the exception handler. Unmapped exceptions and mappings below 400 fall back to an empty 500 or ProblemDetails. Custom error handlers control their own bodies. Declared exception slots include configured derived exception responses in endpoint metadata. The original conventions return an empty 500 for exceptions.

### MVC and endpoint filters

In MVC, return `value.ToMappedHttpResult(options).AsActionResult()`. For a generated class use `route.MapUnioResults<Lookup>((value, policy) => value.ToMappedHttpResult(policy)).ProducesNamedUnio<Lookup>(options)`. The metadata helper also supports generated structs.

### Exceptions thrown by an endpoint

Register the handler before building the app. Place the middleware before the endpoints it should protect.

```csharp
using Unio.AspNetCore.MinimalApi;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddUnio(options => options.Map<KeyNotFoundException>(404));
builder.Services.AddExceptionHandler<UnioExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();
app.Run();
```

The handler accepts only exceptions with a configured status of 400 or higher. It leaves cancellation and unmapped exceptions to the remaining middleware. Default ProblemDetails omit exception text.

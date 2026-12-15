# Unio.Web.OpenApi

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install the package with `dotnet add package Unio.Web.OpenApi` and import `Unio.OpenApi` in your C# code.

Use `schemas.RegisterNamed<Amount>(ResolveSchema)` on the `components.schemas` JsonObject of an OpenAPI 3 document. The resolver supplies each payload schema. For generic unions use `schemas.RegisterUnion("Amount", cases)` with the exact discriminator names as keys. The returned reference can be passed to `responses.AddUnionResponses((200, "Amount", reference))` on the operation’s responses object. Group bodies with the same status in one call. Identical bodies share a schema. Distinct JSON kinds use `oneOf` and potentially overlapping schemas use `anyOf`. Tagged union components retain their exclusive discriminator branches. Existing entries are protected. Configure nullability in each payload schema.

## Describe two numeric cases

Attach `schemas` to `components.schemas` and `responses` to the operation. The discriminator distinguishes the two integer payloads even when the value fits both ranges.

```csharp
using System.Text.Json.Nodes;
using Unio.OpenApi;

var schemas = new JsonObject();
var responses = new JsonObject();
var amount = schemas.RegisterUnion("Amount", new Dictionary<string, JsonObject>
{
    ["small"] = new() { ["type"] = "integer", ["format"] = "int32" },
    ["large"] = new() { ["type"] = "integer", ["format"] = "int64" }
});
responses.AddUnionResponses((200, "Amount", amount));
```

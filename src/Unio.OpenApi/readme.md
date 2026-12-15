# Unio.OpenApi

Use `schemas.RegisterNamed<Amount>(ResolveSchema)` on the `components.schemas` JsonObject of an OpenAPI 3 document. The resolver supplies each payload schema. For generic unions use `schemas.RegisterUnion("Amount", cases)` with the exact discriminator names as keys. The returned reference can be passed to `responses.AddUnionResponses((200, "Amount", reference))` on the operation’s responses object. Group disjoint bodies with the same status in one call. Existing entries are protected. Configure nullability in each payload schema.

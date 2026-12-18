---
paths:
  - "src/backend/**/*.cs"
  - "tests/backend/**/*.cs"
  - "src/backend/**/*.csproj"
  - "tests/backend/**/*.csproj"
---
# .NET 11 Backend Standards
- Target `net11.0` with nullable reference types enabled (`<Nullable>enable</Nullable>`).
- Use Minimal APIs or Vertical Slice endpoints returning `TypedResults` with OpenAPI metadata.
- Return RFC 9457 `ProblemDetails` for all 4xx and 5xx error responses; never leak raw exception stack traces.
- Use `AsNoTracking()` on all read-only EF Core 11 queries and pass `CancellationToken` through every async method.
- Every new endpoint requires an xUnit integration test using `WebApplicationFactory` covering happy path, validation failure, and unauthorized access.

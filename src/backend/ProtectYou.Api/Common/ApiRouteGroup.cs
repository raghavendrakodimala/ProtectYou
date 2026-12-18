using ProtectYou.Api.Common.Limits;

namespace ProtectYou.Api.Common;

/// <summary>
/// The one <c>/api</c> route group (LLD-H54 H54-4 "<c>/api</c> route group", R8-11, R8-12): every <c>/api</c> endpoint, the
/// fallback included, is mapped inside it, so each carries the <c>default</c> request timeout and the 429 and 504
/// <c>application/problem+json</c> responses in the OpenAPI document. Module groups nest inside it
/// (<c>api.MapGroup("/claims")</c>); an endpoint's own timeout metadata (<c>uploads</c>, <c>download</c>) wins over the
/// group's. Each endpoint still names exactly one rate-limit policy.
/// </summary>
public static class ApiRouteGroup
{
    /// <summary>The path prefix of every API endpoint.</summary>
    public const string Prefix = "/api";

    /// <summary>Creates the group with its three conventions.</summary>
    /// <param name="endpoints">The application's route builder.</param>
    /// <returns>The group builder to map every <c>/api</c> endpoint on.</returns>
    public static RouteGroupBuilder Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup(Prefix);
        group.WithRequestTimeout(RequestTimeoutPolicies.Default);
        group.ProducesProblem(StatusCodes.Status429TooManyRequests);
        group.ProducesProblem(StatusCodes.Status504GatewayTimeout);
        return group;
    }
}

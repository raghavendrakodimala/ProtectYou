namespace ProtectYou.Api.Common;

/// <summary>
/// Route parameter templates with their constraints (Security "Route constraint", SEC-11). Every <c>{claimNumber}</c>
/// route uses <see cref="ClaimNumber"/>; a value that fails it matches no endpoint and falls through to the
/// <c>/api</c> fallback (<see cref="ApiFallback"/>), which answers 404 <c>CLAIM_NOT_FOUND</c> with the fixed detail and
/// never echoes the value.
/// </summary>
public static class RouteConstraints
{
    /// <summary>
    /// The claim-number route parameter: at most 20 characters of letters, digits, spaces and hyphens
    /// (<c>{claimNumber:maxlength(20):regex(^[A-Za-z0-9 -]+$)}</c>).
    /// </summary>
    public const string ClaimNumber = "{claimNumber:maxlength(20):regex(^[A-Za-z0-9 -]+$)}";
}

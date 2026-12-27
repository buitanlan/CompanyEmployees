using System.Security.Claims;
using CompanyEmployees.IDP.Entities;
using CompanyEmployees.IDP.Helpers;
using CompanyEmployees.IDP.Services;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace CompanyEmployees.IDP.Endpoints;

/// <summary>The OpenID Connect endpoints that do not render a page.</summary>
public static class ConnectEndpoints
{
    public static IEndpointRouteBuilder MapConnectEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/connect/token", ExchangeAsync);

        app.MapMethods("/connect/userinfo", [HttpMethods.Get, HttpMethods.Post], UserinfoAsync)
            .RequireAuthorization(new AuthorizeAttribute
            {
                AuthenticationSchemes = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme
            });

        return app;
    }

    private static async Task<IResult> ExchangeAsync(HttpContext context, UserManager<User> userManager,
        SignInManager<User> signInManager, UserClaimsPopulator claims)
    {
        var request = context.GetOpenIddictServerRequest() ??
                      throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
            throw new InvalidOperationException("The specified grant type is not supported.");

        var result = await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        var user = await userManager.FindByIdAsync(result.Principal!.GetClaim(Claims.Subject)!);
        if (user is null || !await signInManager.CanSignInAsync(user))
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "The user is no longer allowed to sign in."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var identity = new ClaimsIdentity(result.Principal!.Claims,
            authenticationType: TokenValidationParameters.DefaultAuthenticationType,
            nameType: Claims.Name,
            roleType: Claims.Role);

        await claims.PopulateAsync(identity, user);
        identity.SetDestinations(AuthorizationHelpers.GetDestinations);

        return Results.SignIn(new ClaimsPrincipal(identity),
            authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> UserinfoAsync(ClaimsPrincipal principal, UserManager<User> userManager)
    {
        var user = await userManager.FindByIdAsync(principal.GetClaim(Claims.Subject)!);
        if (user is null)
        {
            return Results.Challenge(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidToken,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "The specified access token is bound to an account that no longer exists."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Claims.Subject] = await userManager.GetUserIdAsync(user)
        };

        if (principal.HasScope(Scopes.Profile))
        {
            claims[Claims.Name] = user.UserName!;
            claims[Claims.PreferredUsername] = user.UserName!;
            claims[Claims.GivenName] = user.FirstName;
            claims[Claims.FamilyName] = user.LastName;
        }

        if (principal.HasScope(Scopes.Email))
            claims[Claims.Email] = user.Email!;

        if (principal.HasScope(Scopes.Roles))
            claims[Claims.Role] = await userManager.GetRolesAsync(user);

        if (principal.HasScope(Scopes.Address))
            claims[Claims.Address] = user.Address;

        if (principal.HasScope("country"))
            claims["country"] = user.Country;

        return TypedResults.Ok(claims);
    }
}

using System.Security.Claims;
using System.Text.Json;
using CompanyEmployees.IDP.Entities;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace CompanyEmployees.IDP.Services;

/// <summary>Copies the user's current profile and roles into an identity.</summary>
public sealed class UserClaimsPopulator(UserManager<User> userManager)
{
    public async Task PopulateAsync(ClaimsIdentity identity, User user)
    {
        identity.SetClaim(Claims.Subject, await userManager.GetUserIdAsync(user))
            .SetClaim(Claims.Email, user.Email)
            .SetClaim(Claims.Name, user.UserName)
            .SetClaim(Claims.PreferredUsername, user.UserName)
            .SetClaim(Claims.GivenName, user.FirstName)
            .SetClaim(Claims.FamilyName, user.LastName)
            // OpenID Connect defines "address" as a JSON object.
            .SetClaim(Claims.Address, JsonSerializer.SerializeToElement(new { formatted = user.Address }))
            .SetClaim("country", user.Country)
            .SetClaims(Claims.Role, [.. await userManager.GetRolesAsync(user)]);
    }
}

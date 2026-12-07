using System.Security.Claims;
using RecipeShare.Application.Authorization;
using RecipeShare.Domain.Exceptions;

namespace RecipeShare.Api.Authorization;

public static class CurrentActorExtensions
{
    public static CurrentActor ToActor(this ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst("sub")?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (principal.Identity?.IsAuthenticated != true ||
            !int.TryParse(subject, out var id) ||
            id <= 0)
        {
            throw new InvalidCredentialsException();
        }

        return new CurrentActor(
            id,
            principal.FindAll("authority").Select(claim => claim.Value).ToArray());
    }
}

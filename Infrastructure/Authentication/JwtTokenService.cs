using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RecipeShare.Application.Authorization;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Models;

namespace RecipeShare.Infrastructure.Authentication;

public sealed class JwtTokenService(IOptions<JwtOptions> options) : IJwtTokenService
{
    public AccessTokenResult GenerateAccessToken(User user)
    {
        var settings = options.Value;
        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(
                JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(now).ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64)
        };

        claims.AddRange(
            user.Roles
                .Select(assignment => assignment.Role)
                .Distinct()
                .Select(role => new Claim("role", role.ToString())));

        claims.AddRange(
            user.Roles
                .SelectMany(assignment => RoleAuthorities.ForRole(assignment.Role))
                .Distinct()
                .Select(authority => new Claim("authority", authority.ToString())));

        var key = CreateSigningKey(settings.Secret);
        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(settings.ExpiryMinutes),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new AccessTokenResult(
            new JwtSecurityTokenHandler().WriteToken(token),
            settings.ExpiryMinutes * 60);
    }

    public static SymmetricSecurityKey CreateSigningKey(string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        var key = new SymmetricSecurityKey(bytes)
        {
            KeyId = Convert.ToHexString(SHA256.HashData(bytes))[..16]
        };
        return key;
    }
}

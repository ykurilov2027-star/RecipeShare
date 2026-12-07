using RecipeShare.Application.DTOs;
using RecipeShare.Models;

namespace RecipeShare.Application.Interfaces;

public interface IJwtTokenService
{
    AccessTokenResult GenerateAccessToken(User user);
}

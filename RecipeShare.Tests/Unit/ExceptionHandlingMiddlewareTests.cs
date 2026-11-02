using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using RecipeShare.Api.Middleware;
using RecipeShare.Domain.Exceptions;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task ValidationException_Returns422ProblemDetailsWithTraceId()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/recipes";
        context.Response.Body = new MemoryStream();
        RequestDelegate next = _ => throw new ValidationException("Invalid recipe.");
        var middleware = new ExceptionHandlingMiddleware(
            next,
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(422, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(
            context.TraceIdentifier,
            document.RootElement.GetProperty("traceId").GetString());
    }
}

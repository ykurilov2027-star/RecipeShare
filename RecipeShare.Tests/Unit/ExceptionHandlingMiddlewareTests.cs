using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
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

    [Theory]
    [InlineData(StatusCodes.Status401Unauthorized, "Invalid credentials")]
    [InlineData(StatusCodes.Status403Forbidden, "Forbidden")]
    [InlineData(StatusCodes.Status404NotFound, "Resource not found")]
    [InlineData(StatusCodes.Status409Conflict, "Conflict")]
    [InlineData(StatusCodes.Status400BadRequest, "Invalid request")]
    [InlineData(StatusCodes.Status500InternalServerError, "An unexpected error occurred")]
    public async Task KnownExceptions_ReturnProblemDetails(int expectedStatus, string expectedTitle)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/recipes";
        context.Response.Body = new MemoryStream();
        Exception exception = expectedStatus switch
        {
            StatusCodes.Status401Unauthorized => new InvalidCredentialsException(),
            StatusCodes.Status403Forbidden => new ForbiddenException("Access denied."),
            StatusCodes.Status404NotFound => new NotFoundException("Recipe missing."),
            StatusCodes.Status409Conflict => new ConflictException("Duplicate recipe."),
            StatusCodes.Status400BadRequest => new ArgumentException("Invalid input."),
            _ => new InvalidOperationException("Sensitive internal detail.")
        };
        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(exception),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(expectedStatus, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(expectedTitle, document.RootElement.GetProperty("title").GetString());
        Assert.Equal(
            context.TraceIdentifier,
            document.RootElement.GetProperty("traceId").GetString());
        if (expectedStatus == StatusCodes.Status500InternalServerError)
        {
            Assert.DoesNotContain("Sensitive internal detail", document.RootElement.GetRawText());
        }
    }

    [Fact]
    public async Task InvalidRefreshTokenException_Returns401InvalidRefreshTokenProblemDetails()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/auth/refresh";
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(new InvalidRefreshTokenException()),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("Invalid refresh token", document.RootElement.GetProperty("title").GetString());
        Assert.Equal(
            "Invalid or expired refresh token.",
            document.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ValidationException_IncludesFieldErrors()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var exception = new ValidationException(
            "Invalid recipe.",
            new Dictionary<string, string[]> { ["Title"] = ["Title is required."] });
        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(exception),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(
            "Title is required.",
            document.RootElement.GetProperty("errors").GetProperty("Title")[0].GetString());
    }

    [Fact]
    public async Task RequestCancellation_DoesNotWriteAnErrorResponse()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(new OperationCanceledException()),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task ExceptionAfterResponseStarted_DoesNotReplaceResponse()
    {
        var context = new DefaultHttpContext();
        var responseFeature = new Moq.Mock<IHttpResponseFeature>();
        responseFeature.SetupGet(response => response.HasStarted).Returns(true);
        responseFeature.SetupGet(response => response.StatusCode).Returns(StatusCodes.Status200OK);
        context.Features.Set(responseFeature.Object);
        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(new InvalidOperationException("Response already started.")),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.True(context.Response.HasStarted);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }
}

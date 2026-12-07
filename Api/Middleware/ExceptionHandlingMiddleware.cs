using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Domain.Exceptions;

namespace RecipeShare.Api.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    private static readonly JsonSerializerOptions ProblemJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (context.Response.HasStarted)
            {
                logger.LogError(exception, "An exception occurred after the response started.");
                return;
            }

            var (status, title, detail) = exception switch
            {
                NotFoundException => (StatusCodes.Status404NotFound, "Resource not found", exception.Message),
                ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden", exception.Message),
                ConflictException => (StatusCodes.Status409Conflict, "Conflict", exception.Message),
                InvalidCredentialsException => (StatusCodes.Status401Unauthorized, "Invalid credentials", exception.Message),
                InvalidRefreshTokenException => (StatusCodes.Status401Unauthorized, "Invalid refresh token", exception.Message),
                ValidationException => (StatusCodes.Status422UnprocessableEntity, "Validation failed", exception.Message),
                ArgumentException or InvalidDataException =>
                    (StatusCodes.Status400BadRequest, "Invalid request", exception.Message),
                _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred", "An unexpected error occurred.")
            };

            if (status >= StatusCodes.Status500InternalServerError)
            {
                logger.LogError(exception, "Unhandled exception while processing {Path}.", context.Request.Path);
            }
            else
            {
                logger.LogWarning(exception, "Request failed with status {StatusCode}.", status);
            }

            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = context.TraceIdentifier;

            if (exception is ValidationException validationException && validationException.Errors.Count > 0)
            {
                problem.Extensions["errors"] = validationException.Errors;
            }

            await JsonSerializer.SerializeAsync(
                context.Response.Body,
                problem,
                ProblemJsonOptions,
                context.RequestAborted);
        }
    }
}

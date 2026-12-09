using RecipeShare.Domain.Exceptions;

namespace RecipeShare.Api.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{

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
                BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
                    (StatusCodes.Status413PayloadTooLarge, "Payload too large", "Request body exceeds the maximum allowed size."),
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
            var errors = exception is ValidationException validationException && validationException.Errors.Count > 0
                ? validationException.Errors
                : null;

            await ProblemDetailsWriter.WriteAsync(
                context,
                status,
                title,
                detail,
                errors,
                context.RequestAborted);
        }
    }
}

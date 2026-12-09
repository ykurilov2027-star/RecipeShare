using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using RecipeShare.Options;

namespace RecipeShare.Api.Middleware;

public sealed class RequestBodySizeMiddleware(
    RequestDelegate next,
    IOptions<RequestLimitsOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!request.HasFormContentType)
        {
            var limit = options.Value.MaxJsonBodyBytes;
            if (request.ContentLength is > 0 && request.ContentLength.Value > limit)
            {
                await ProblemDetailsWriter.WriteAsync(
                    context,
                    StatusCodes.Status413PayloadTooLarge,
                    "Payload too large",
                    $"Request body size exceeds the allowed limit of {limit} bytes.",
                    cancellationToken: context.RequestAborted);
                return;
            }

            var sizeFeature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (sizeFeature is { IsReadOnly: false })
            {
                sizeFeature.MaxRequestBodySize = limit;
            }
        }

        await next(context);
    }
}

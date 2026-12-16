using ResultBoxes;

// Keep the HTTP error mapping at the transport boundary when DCB 11 throws.
internal static class DcbHttp
{
    // Endpoints without an outer handler must distinguish reads from uncertain commits.
    public static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>>
        HandleTimeout(bool commit) => async (context, next) =>
    {
        try
        {
            return await next(context);
        }
        catch (TimeoutException error)
        {
            return Results.Json(
                new { error = error.Message, code = commit ? "unknown_outcome" : "timeout" },
                statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (OperationCanceledException)
        {
            return Results.StatusCode(499);
        }
    };

    public static async Task<ResultBox<T>> CaptureAsync<T>(Func<Task<T>> operation) where T : notnull
    {
        try
        {
            return ResultBox.FromValue(await operation());
        }
        catch (Exception error) when (error is not OperationCanceledException and not TimeoutException)
        {
            return ResultBox.Error<T>(error);
        }
    }
}

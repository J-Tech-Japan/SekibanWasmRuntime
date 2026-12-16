using ResultBoxes;

// Keep the HTTP error mapping at the transport boundary when DCB 11 throws.
internal static class DcbHttp
{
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

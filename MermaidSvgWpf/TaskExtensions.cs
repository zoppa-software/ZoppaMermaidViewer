namespace MermaidSvgWpf;

internal static class TaskExtensions
{
    public static async Task<T> WaitAsync<T>(this Task<T> task, TimeSpan timeout)
    {
        using var timeoutCancellation = new CancellationTokenSource();
        var delay = Task.Delay(timeout, timeoutCancellation.Token);
        if (await Task.WhenAny(task, delay) != task)
            throw new TimeoutException();

        timeoutCancellation.Cancel();
        return await task;
    }
}

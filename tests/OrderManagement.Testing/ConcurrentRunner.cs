namespace OrderManagement.Testing;

public static class ConcurrentRunner
{
    /// <summary>
    /// Runs <paramref name="action"/> <paramref name="count"/> times at once. Every task waits at a gate first,
    /// so the calls genuinely overlap instead of finishing one after another.
    /// </summary>
    public static Task<T[]> RunAsync<T>(int count, Func<int, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, count).Select(i => Task.Run(async () =>
        {
            await gate.Task;
            return await action(i);
        })).ToArray();
        gate.SetResult();
        return Task.WhenAll(tasks);
    }
}

namespace realtime.Host.Tests;

// Tests changing process-wide environment must be NonParallelizable.
internal sealed class TestEnvironment : IDisposable
{
    private readonly Dictionary<string, string?> previous = new();

    public TestEnvironment(Dictionary<string, string?> values)
    {
        foreach (var (name, value) in values)
        {
            previous[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    public void Dispose()
    {
        foreach (var (name, value) in previous)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }
}

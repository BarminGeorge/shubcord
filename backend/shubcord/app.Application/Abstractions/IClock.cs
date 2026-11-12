namespace app.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

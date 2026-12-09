namespace NBack.Core.Session;

/// <summary>
/// Abstracción de reloj para permitir pruebas deterministas en milisegundos sin Task.Delay.
/// </summary>
public interface IGameClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemGameClock : IGameClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

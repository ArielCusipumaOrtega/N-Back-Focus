namespace NBack.Presentation.Services;

/// <summary>
/// Bus ligero de teclado físico (Windows / MacCatalyst / pruebas unitarias).
/// </summary>
public sealed class KeyboardInputService
{
    public event Action<string>? KeyPressed;

    public void DispatchKey(string normalizedKey)
    {
        if (!string.IsNullOrWhiteSpace(normalizedKey))
        {
            KeyPressed?.Invoke(normalizedKey);
        }
    }
}

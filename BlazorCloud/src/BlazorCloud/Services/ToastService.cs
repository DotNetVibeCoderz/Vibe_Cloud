namespace BlazorCloud.Services;

public record Toast(string Message, bool Success, DateTime At);

public class ToastService
{
    public event Action? Changed;
    public List<Toast> Toasts { get; } = [];

    public void Show(string message, bool success = true)
    {
        Toasts.Add(new Toast(message, success, DateTime.UtcNow));
        Changed?.Invoke();
        _ = RemoveLaterAsync();
    }

    private async Task RemoveLaterAsync()
    {
        await Task.Delay(4500);
        if (Toasts.Count > 0) Toasts.RemoveAt(0);
        Changed?.Invoke();
    }
}

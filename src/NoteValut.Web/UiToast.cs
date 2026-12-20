using Microsoft.JSInterop;

namespace NoteValut.Web;

public static class UiToast
{
    public static Task Success(IJSRuntime js, string message, string? detail = null) =>
        Show(js, "success", message, detail);

    public static Task Error(IJSRuntime js, string message, string? detail = null) =>
        Show(js, "error", message, detail);

    public static Task Info(IJSRuntime js, string message, string? detail = null) =>
        Show(js, "info", message, detail);

    public static Task Warning(IJSRuntime js, string message, string? detail = null) =>
        Show(js, "warning", message, detail);

    public static Task Dismiss(IJSRuntime js) => Invoke(js, "noteValutToast.dismiss");

    private static Task Show(IJSRuntime js, string kind, string message, string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return Invoke(js, "noteValutToast.show", kind, message);
        }

        return Invoke(js, "noteValutToast.show", new
        {
            kind,
            message,
            detail
        });
    }

    private static async Task Invoke(IJSRuntime js, string method, params object?[] args)
    {
        try
        {
            await js.InvokeVoidAsync(method, args);
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}

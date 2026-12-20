using Microsoft.JSInterop;

namespace NoteValut.Web;

public static class UiToast
{
    public static Task Success(IJSRuntime js, string message) => Show(js, "success", message);

    public static Task Error(IJSRuntime js, string message) => Show(js, "error", message);

    public static Task Info(IJSRuntime js, string message) => Show(js, "info", message);

    private static async Task Show(IJSRuntime js, string kind, string message)
    {
        try
        {
            await js.InvokeVoidAsync("noteValutToast.show", kind, message);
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

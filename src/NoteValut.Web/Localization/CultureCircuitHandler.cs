using System.Globalization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace NoteValut.Web.Localization;

public sealed class CultureCircuitHandler(IHttpContextAccessor http) : CircuitHandler
{
    private string? lang;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Apply();
        return Task.CompletedTask;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next)
    {
        return async context =>
        {
            Apply();
            await next(context);
        };
    }

    private void Apply()
    {
        lang ??= LocaleCookie.Read(http.HttpContext);
        var culture = LocaleCookie.Culture(lang);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}

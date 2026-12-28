using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace NoteValut.Logs;

public sealed class AppLogProvider(IAppLogStore store, IHttpContextAccessor http) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new AppLogger(categoryName, store, http);

    public void Dispose()
    {
    }

    private sealed class AppLogger(string category, IAppLogStore store, IHttpContextAccessor http) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel) || category.StartsWith("NoteValut.Logs", StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                var context = http.HttpContext;
                store.Write(new AppLogEntry(
                    0,
                    DateTimeOffset.UtcNow,
                    logLevel.ToString(),
                    category,
                    formatter(state, exception),
                    exception?.ToString(),
                    context?.User.FindFirstValue(ClaimTypes.NameIdentifier)
                        ?? context?.User.FindFirstValue("sub"),
                    context?.Request.Path.Value,
                    context?.Response.HasStarted == true ? context.Response.StatusCode : null,
                    null,
                    context?.Request.Method,
                    context?.Request.QueryString.HasValue == true ? context.Request.QueryString.Value : null,
                    eventId.Id == 0 ? null : eventId.Id));
            }
            catch
            {
            }
        }
    }
}

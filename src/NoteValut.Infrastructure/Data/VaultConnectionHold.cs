using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace NoteValut.Infrastructure.Data;

/// <summary>
/// Keeps the scoped PostgreSQL connection open until the DbContext is disposed.
/// Overlapping Blazor queries otherwise close the connection under each other.
/// </summary>
public sealed class VaultConnectionHold : DbConnectionInterceptor
{
    public override InterceptionResult ConnectionClosing(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result) => InterceptionResult.Suppress();

    public override ValueTask<InterceptionResult> ConnectionClosingAsync(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result) => ValueTask.FromResult(InterceptionResult.Suppress());
}

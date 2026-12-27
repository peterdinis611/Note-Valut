using NoteValut.Application.Abstractions;

namespace NoteValut.Admin.Auth;

public sealed class AdminAlertRecipientSource(IServiceScopeFactory scopes) : IAlertRecipientSource
{
    public async Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<AdminDirectory>();
        var operators = await directory.ListAsync();
        return operators
            .Select(item => item.Email)
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .ToList();
    }
}

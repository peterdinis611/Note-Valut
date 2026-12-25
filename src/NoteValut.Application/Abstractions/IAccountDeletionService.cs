namespace NoteValut.Application.Abstractions;

public interface IAccountDeletionService
{
    Task<IReadOnlyList<string>> DeleteAsync(string userId, string? password, string? confirmEmail, CancellationToken ct = default);
    Task<IReadOnlyList<string>> DeleteByAdminAsync(string actorId, string targetUserId, CancellationToken ct = default);
    Task<IReadOnlyList<string>> DeleteFromConsoleAsync(string targetUserId, bool operatorIsSuper, CancellationToken ct = default);
}

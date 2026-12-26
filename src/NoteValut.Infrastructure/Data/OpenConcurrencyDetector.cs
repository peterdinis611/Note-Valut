using Microsoft.EntityFrameworkCore.Infrastructure;

namespace NoteValut.Infrastructure.Data;

/// <summary>
/// Lets overlapping Blazor queries reach the command gate instead of failing the request.
/// Database commands themselves still run one at a time.
/// </summary>
public sealed class OpenConcurrencyDetector : IConcurrencyDetector
{
    public ConcurrencyDetectorCriticalSectionDisposer EnterCriticalSection() => new(this);

    public void ExitCriticalSection()
    {
    }
}

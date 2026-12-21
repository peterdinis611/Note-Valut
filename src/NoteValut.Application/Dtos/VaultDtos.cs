namespace NoteValut.Application.Dtos;

public sealed record VaultSummaryDto(
    int Notes,
    int Tasks,
    int OpenTasks,
    int Events,
    int Folders,
    int Tags,
    int Habits,
    int Files,
    int Diagrams
);

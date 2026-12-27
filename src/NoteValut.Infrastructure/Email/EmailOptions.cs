namespace NoteValut.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string From { get; set; } = "Note-Valut <noreply@localhost>";
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool UseStartTls { get; set; } = true;
    public string PickupDirectory { get; set; } = "App_Data/mail";
    public string PublicBaseUrl { get; set; } = string.Empty;
    public string AlertTo { get; set; } = string.Empty;
    public bool AlertEnabled { get; set; } = true;
    public int AlertCooldownMinutes { get; set; } = 10;
}

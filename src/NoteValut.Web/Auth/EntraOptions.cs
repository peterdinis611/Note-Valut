namespace NoteValut.Web.Auth;

public sealed class EntraOptions
{
    public const string SectionName = "Entra";

    public string Instance { get; set; } = "https://login.microsoftonline.com/";
    public string TenantId { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(TenantId)
        && !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret);

    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId.Trim()}/v2.0";
}

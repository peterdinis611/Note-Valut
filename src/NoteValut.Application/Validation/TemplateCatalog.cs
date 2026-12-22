using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Application.Validation;

public static class TemplateCatalog
{
    public static readonly IReadOnlyList<string> Categories = ["work", "personal", "study"];

    public static IReadOnlyList<TemplatePreset> All(string? language)
    {
        var sk = IsSlovak(language);
        return
        [
            Meeting(sk),
            Weekly(sk),
            Daily(sk),
            Project(sk),
            OneOnOne(sk),
            Research(sk),
            Decision(sk),
            Bug(sk),
            Travel(sk),
            Reading(sk)
        ];
    }

    public static TemplatePreset? Find(string? key, string? language = null)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return All(language).FirstOrDefault(item =>
            string.Equals(item.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static TemplateDto ToDto(TemplatePreset preset) =>
        new(preset.Id, preset.Title, preset.Summary, preset.Category, preset.Content, DateTimeOffset.UnixEpoch, true, preset.Key);

    public static TemplateListItemDto ToListItem(TemplatePreset preset) =>
        new(preset.Id, preset.Title, preset.Summary, preset.Category, NoteHtml.Preview(preset.Content), true, preset.Key, DateTimeOffset.UnixEpoch);

    public static bool IsSlovak(string? language) =>
        string.Equals(language, "sk", StringComparison.OrdinalIgnoreCase);

    public static string NormalizeCategory(string? category)
    {
        var value = category?.Trim().ToLowerInvariant();
        return value is "work" or "personal" or "study" ? value : "custom";
    }

    private static TemplatePreset Meeting(bool sk) => new(
        Key: "meeting",
        Title: sk ? "Zápis zo stretnutia" : "Meeting notes",
        Summary: sk ? "Cieľ, ľudia, rozhodnutia a ďalšie kroky." : "Goal, people, decisions, and next steps.",
        Category: "work",
        Content: sk
            ? """
              <h2>Stretnutie</h2>
              <p>Dátum · Miesto · Zapisovateľ</p>
              <h3>Cieľ</h3>
              <p>Čo má toto stretnutie uzavrieť?</p>
              <h3>Ľudia</h3>
              <ul><li><p></p></li></ul>
              <h3>Poznámky</h3>
              <p></p>
              <h3>Rozhodnutia</h3>
              <ul><li><p></p></li></ul>
              <h3>Ďalšie kroky</h3>
              """ + Todos("Kto", "Čo", "Do kedy")
            : """
              <h2>Meeting</h2>
              <p>Date · Place · Note-taker</p>
              <h3>Goal</h3>
              <p>What should this meeting close?</p>
              <h3>People</h3>
              <ul><li><p></p></li></ul>
              <h3>Notes</h3>
              <p></p>
              <h3>Decisions</h3>
              <ul><li><p></p></li></ul>
              <h3>Next steps</h3>
              """ + Todos("Who", "What", "By when"));

    private static TemplatePreset Weekly(bool sk) => new(
        Key: "weekly",
        Title: sk ? "Týždenný prehľad" : "Weekly review",
        Summary: sk ? "Čo sa podarilo, čo ostalo a čo ide ďalej." : "What landed, what slipped, and what comes next.",
        Category: "work",
        Content: sk
            ? """
              <h2>Týždeň</h2>
              <h3>Hotovo</h3>
              <ul><li><p></p></li></ul>
              <h3>Otvorené</h3>
              """ + Todos("Presunúť ďalej", "Zrušiť alebo zmenšiť") + """
              <h3>Čo som sa naučil</h3>
              <blockquote><p></p></blockquote>
              <h3>Zameranie na ďalší týždeň</h3>
              <ol><li><p></p></li><li><p></p></li><li><p></p></li></ol>
              """
            : """
              <h2>Week</h2>
              <h3>Done</h3>
              <ul><li><p></p></li></ul>
              <h3>Still open</h3>
              """ + Todos("Carry forward", "Drop or shrink") + """
              <h3>What I learned</h3>
              <blockquote><p></p></blockquote>
              <h3>Focus for next week</h3>
              <ol><li><p></p></li><li><p></p></li><li><p></p></li></ol>
              """);

    private static TemplatePreset Daily(bool sk) => new(
        Key: "daily",
        Title: sk ? "Denník" : "Daily journal",
        Summary: sk ? "Ráno, deň a krátky večerný zápis." : "Morning intent, the day, and a short evening note.",
        Category: "personal",
        Content: sk
            ? """
              <h2>Dnes</h2>
              <p>Dátum</p>
              <h3>Zámer</h3>
              """ + Todos("Jedna dôležitá vec", "Dve menšie veci") + """
              <h3>Deň</h3>
              <p></p>
              <h3>Večer</h3>
              <p>Čo ostalo v hlave?</p>
              """
            : """
              <h2>Today</h2>
              <p>Date</p>
              <h3>Intent</h3>
              """ + Todos("One important thing", "Two smaller things") + """
              <h3>The day</h3>
              <p></p>
              <h3>Evening</h3>
              <p>What stayed in mind?</p>
              """);

    private static TemplatePreset Project(bool sk) => new(
        Key: "project",
        Title: sk ? "Projektový brief" : "Project brief",
        Summary: sk ? "Problém, rozsah, riziká a prvá etapa." : "Problem, scope, risks, and the first slice.",
        Category: "work",
        Content: sk
            ? """
              <h2>Projekt</h2>
              <h3>Problém</h3>
              <p></p>
              <h3>Pre koho</h3>
              <p></p>
              <h3>Rozsah</h3>
              <ul><li><p>Áno</p></li><li><p>Nie</p></li></ul>
              <h3>Riziká</h3>
              <table><tbody><tr><th><p>Riziko</p></th><th><p>Dopad</p></th><th><p>Odpoveď</p></th></tr><tr><td><p></p></td><td><p></p></td><td><p></p></td></tr></tbody></table>
              <h3>Prvá etapa</h3>
              """ + Todos("Najmenší použiteľný rez")
            : """
              <h2>Project</h2>
              <h3>Problem</h3>
              <p></p>
              <h3>For whom</h3>
              <p></p>
              <h3>Scope</h3>
              <ul><li><p>In</p></li><li><p>Out</p></li></ul>
              <h3>Risks</h3>
              <table><tbody><tr><th><p>Risk</p></th><th><p>Impact</p></th><th><p>Response</p></th></tr><tr><td><p></p></td><td><p></p></td><td><p></p></td></tr></tbody></table>
              <h3>First slice</h3>
              """ + Todos("Smallest useful cut"));

    private static TemplatePreset OneOnOne(bool sk) => new(
        Key: "one-on-one",
        Title: sk ? "1:1 poznámky" : "1:1 notes",
        Summary: sk ? "Témy, spätná väzba a dohody." : "Topics, feedback, and agreements.",
        Category: "work",
        Content: sk
            ? """
              <h2>1:1</h2>
              <p>S kým · Dátum</p>
              <h3>Témy</h3>
              <ul><li><p></p></li></ul>
              <h3>Spätná väzba</h3>
              <p></p>
              <h3>Dohody</h3>
              """ + Todos("Ja", "Oni") + """
              <h3>Nabudúce</h3>
              <p></p>
              """
            : """
              <h2>1:1</h2>
              <p>With · Date</p>
              <h3>Topics</h3>
              <ul><li><p></p></li></ul>
              <h3>Feedback</h3>
              <p></p>
              <h3>Agreements</h3>
              """ + Todos("Me", "Them") + """
              <h3>Next time</h3>
              <p></p>
              """);

    private static TemplatePreset Research(bool sk) => new(
        Key: "research",
        Title: sk ? "Výskumné poznámky" : "Research notes",
        Summary: sk ? "Otázka, zdroje a čo z toho platí." : "Question, sources, and what holds.",
        Category: "study",
        Content: sk
            ? """
              <h2>Otázka</h2>
              <p></p>
              <h3>Zdroje</h3>
              <ul><li><p></p></li></ul>
              <h3>Poznámky</h3>
              <p></p>
              <h3>Čo platí</h3>
              <blockquote><p></p></blockquote>
              <h3>Otvorené</h3>
              """ + Todos("Overiť")
            : """
              <h2>Question</h2>
              <p></p>
              <h3>Sources</h3>
              <ul><li><p></p></li></ul>
              <h3>Notes</h3>
              <p></p>
              <h3>What holds</h3>
              <blockquote><p></p></blockquote>
              <h3>Open</h3>
              """ + Todos("Verify"));

    private static TemplatePreset Decision(bool sk) => new(
        Key: "decision",
        Title: sk ? "Rozhodovací záznam" : "Decision log",
        Summary: sk ? "Možnosti, voľba a dôvod." : "Options, the choice, and why.",
        Category: "work",
        Content: sk
            ? """
              <h2>Rozhodnutie</h2>
              <h3>Kontext</h3>
              <p></p>
              <h3>Možnosti</h3>
              <ol><li><p></p></li><li><p></p></li></ol>
              <h3>Voľba</h3>
              <p></p>
              <h3>Prečo</h3>
              <p></p>
              <h3>Kedy to prehodnotiť</h3>
              <p></p>
              """
            : """
              <h2>Decision</h2>
              <h3>Context</h3>
              <p></p>
              <h3>Options</h3>
              <ol><li><p></p></li><li><p></p></li></ol>
              <h3>Choice</h3>
              <p></p>
              <h3>Why</h3>
              <p></p>
              <h3>When to revisit</h3>
              <p></p>
              """);

    private static TemplatePreset Bug(bool sk) => new(
        Key: "bug",
        Title: sk ? "Hlásenie chyby" : "Bug report",
        Summary: sk ? "Kroky, očakávanie a skutočnosť." : "Steps, expected, and actual.",
        Category: "work",
        Content: sk
            ? """
              <h2>Chyba</h2>
              <h3>Kde</h3>
              <p></p>
              <h3>Kroky</h3>
              <ol><li><p></p></li></ol>
              <h3>Očakávané</h3>
              <p></p>
              <h3>Skutočné</h3>
              <p></p>
              <h3>Dôkaz</h3>
              <pre><code></code></pre>
              """
            : """
              <h2>Bug</h2>
              <h3>Where</h3>
              <p></p>
              <h3>Steps</h3>
              <ol><li><p></p></li></ol>
              <h3>Expected</h3>
              <p></p>
              <h3>Actual</h3>
              <p></p>
              <h3>Evidence</h3>
              <pre><code></code></pre>
              """);

    private static TemplatePreset Travel(bool sk) => new(
        Key: "travel",
        Title: sk ? "Cestovný plán" : "Travel plan",
        Summary: sk ? "Cesta, ubytovanie a zoznam pred odchodom." : "Route, stay, and a list before leaving.",
        Category: "personal",
        Content: sk
            ? """
              <h2>Cesta</h2>
              <p>Kam · Kedy</p>
              <h3>Doprava</h3>
              <p></p>
              <h3>Ubytovanie</h3>
              <p></p>
              <h3>Pred odchodom</h3>
              """ + Todos("Doklady", "Lístky", "Nabíjačky") + """
              <h3>Na mieste</h3>
              <ul><li><p></p></li></ul>
              """
            : """
              <h2>Trip</h2>
              <p>Where · When</p>
              <h3>Travel</h3>
              <p></p>
              <h3>Stay</h3>
              <p></p>
              <h3>Before leaving</h3>
              """ + Todos("Documents", "Tickets", "Chargers") + """
              <h3>On site</h3>
              <ul><li><p></p></li></ul>
              """);

    private static TemplatePreset Reading(bool sk) => new(
        Key: "reading",
        Title: sk ? "Čitateľské poznámky" : "Reading notes",
        Summary: sk ? "Kniha, pasáže a čo si zobrať so sebou." : "The book, passages, and what to keep.",
        Category: "study",
        Content: sk
            ? """
              <h2>Kniha</h2>
              <p>Autor · Rok</p>
              <h3>Prečo čítam</h3>
              <p></p>
              <h3>Pasáže</h3>
              <blockquote><p></p></blockquote>
              <h3>Myšlienky</h3>
              <p></p>
              <h3>Čo si beriem so sebou</h3>
              <ul><li><p></p></li></ul>
              """
            : """
              <h2>Book</h2>
              <p>Author · Year</p>
              <h3>Why I am reading this</h3>
              <p></p>
              <h3>Passages</h3>
              <blockquote><p></p></blockquote>
              <h3>Ideas</h3>
              <p></p>
              <h3>What I keep</h3>
              <ul><li><p></p></li></ul>
              """);

    private static string Todos(params string[] items)
    {
        var html = "<ul data-type=\"taskList\">";
        foreach (var item in items)
        {
            html += "<li data-checked=\"false\" data-type=\"taskItem\"><label><input type=\"checkbox\"><span></span></label><div><p>"
                    + System.Net.WebUtility.HtmlEncode(item)
                    + "</p></div></li>";
        }

        return html + "</ul>";
    }
}

public sealed record TemplatePreset(
    string Key,
    string Title,
    string Summary,
    string Category,
    string Content)
{
    public Guid Id { get; } = TemplateIds.ForPreset(Key);
}

public static class TemplateIds
{
    public static Guid ForPreset(string key)
    {
        var bytes = System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes("note-valut-template:" + key.Trim().ToLowerInvariant()));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}

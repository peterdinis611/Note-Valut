using FluentValidation;
using System.Net.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Email;
using NoteValut.Infrastructure.Identity;
using NoteValut.Infrastructure.Services;
using NoteValut.Infrastructure.Validation;
using NoteValut.Logs;

namespace NoteValut.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config, bool runWorkers = true)
    {
        var connection = DatabaseProvider.VaultConnection(config);

        services.AddDbContext<NoteValutDbContext>(options =>
        {
            if (DatabaseProvider.IsPostgres(config["Database:Provider"]))
            {
                options.UseNpgsql(connection);
                options.ReplaceService<IMigrationsSqlGenerator, SqliteToNpgsqlMigrationsSqlGenerator>();
                // The migration snapshot was scaffolded with SQLite store types.
                options.ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
            }
            else
            {
                options.UseSqlite(connection);
            }

            options.ReplaceService<IConcurrencyDetector, OpenConcurrencyDetector>();
            options.AddInterceptors(new VaultCommandGate(), new VaultConnectionHold());
        });

        services.AddIdentity<ApplicationUser, Microsoft.AspNetCore.Identity.IdentityRole>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<NoteValutDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<EmailOptions>(config.GetSection(EmailOptions.SectionName));
        services.AddSingleton<IAppEmailSender, SmtpEmailSender>();
        services.AddSingleton<IAlertRecipientSource, VaultAlertRecipientSource>();
        services.AddSingleton<AppAlertSink>();
        services.AddSingleton<IAppAlertSink>(sp => sp.GetRequiredService<AppAlertSink>());
        services.AddValidatorsFromAssemblyContaining<CreateTaskRequestValidator>();
        services.AddScoped<RequestGuard>();

        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<INoteService, NoteService>();
        services.AddScoped<ITrashService, TrashService>();
        services.AddScoped<IReminderService, ReminderService>();
        if (runWorkers)
        {
            services.AddHostedService<ReminderWorker>();
        }
        services.AddScoped<INoteTemplateService, NoteTemplateService>();
        services.AddScoped<IDiagramService, DiagramService>();
        services.AddScoped<ICustomWidgetService, CustomWidgetService>();
        services.AddScoped<INoteFileService, NoteFileService>();
        services.AddScoped<INoteShareService, NoteShareService>();
        services.AddScoped<IFolderService, FolderService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<IHabitService, HabitService>();
        services.AddScoped<ITripService, TripService>();
        services.AddScoped<IDatabaseService, DatabaseService>();
        services.AddScoped<IInboxService, InboxService>();
        services.AddScoped<ISupportTicketService, SupportTicketService>();
        services.AddSingleton<IPresenceService, PresenceService>();
        services.AddScoped<IVaultFileService, VaultFileService>();
        services.AddScoped<ILinkPreviewService, LinkPreviewService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<ICaptureService, CaptureService>();
        services.AddScoped<IVaultService, VaultService>();
        services.AddScoped<IPageAccessService, PageAccessService>();
        services.AddScoped<IContentShareService, ContentShareService>();
        services.AddScoped<IAccountInviteService, AccountInviteService>();
        services.AddScoped<IAccountDeletionService, AccountDeletionService>();
        services.AddScoped<IVaultBackupService, VaultBackupService>();
        services.AddMemoryCache();
        services.AddHttpClient("LinkPreview", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(6);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        });
        services.AddHttpClient("HackerNews", client =>
        {
            client.BaseAddress = new Uri("https://hacker-news.firebaseio.com/v0/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("HackerNewsSearch", client =>
        {
            client.BaseAddress = new Uri("https://hn.algolia.com/api/v1/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("Lobsters", client =>
        {
            client.BaseAddress = new Uri("https://lobste.rs/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("Dev", client =>
        {
            client.BaseAddress = new Uri("https://dev.to/api/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("Osv", client =>
        {
            client.BaseAddress = new Uri("https://api.osv.dev/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("LoremIpsum", client =>
        {
            client.BaseAddress = new Uri("https://www.loremly.com/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("Picsum", client =>
        {
            client.BaseAddress = new Uri("https://picsum.photos/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("GoogleCalendar", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        });
        services.AddHttpClient("Jira", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient("Ai", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(45);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient("BbcWorld", client =>
        {
            client.BaseAddress = new Uri("https://feeds.bbci.co.uk/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/rss+xml, application/xml, text/xml");
        });
        services.AddHttpClient("WeatherGeocode", client =>
        {
            client.BaseAddress = new Uri("https://geocoding-api.open-meteo.com/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
        services.AddHttpClient("Weather", client =>
        {
            client.BaseAddress = new Uri("https://api.open-meteo.com/");
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Note-Valut/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
        services.AddScoped<IHackerNewsService, HackerNewsService>();
        services.AddScoped<ILobstersService, LobstersService>();
        services.AddScoped<IDevService, DevService>();
        services.AddScoped<IOsvService, OsvService>();
        services.AddScoped<ILoremIpsumService, LoremIpsumService>();
        services.AddScoped<IPicsumService, PicsumService>();
        services.AddScoped<IBbcWorldService, BbcWorldService>();
        services.AddScoped<IWeatherService, WeatherService>();
        services.AddScoped<IGoogleCalendarService, GoogleCalendarService>();
        services.AddScoped<IJiraService, JiraService>();
        services.AddScoped<IClockifyService, ClockifyService>();
        services.AddScoped<IAiService, AiService>();
        return services;
    }
}

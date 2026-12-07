using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Configuration;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Exports;
using UbbEvents.Application.Images;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Programme;
using UbbEvents.Infrastructure.Accounts;
using UbbEvents.Infrastructure.Audit;
using UbbEvents.Infrastructure.Configuration;
using UbbEvents.Infrastructure.Dictionaries;
using UbbEvents.Infrastructure.Editions;
using UbbEvents.Infrastructure.Exports;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Images;
using UbbEvents.Infrastructure.Locations;
using UbbEvents.Infrastructure.Notifications;
using UbbEvents.Infrastructure.Offers;
using UbbEvents.Infrastructure.Paths;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Privacy;
using UbbEvents.Infrastructure.Reservations;
using UbbEvents.Infrastructure.Schedule;
using UbbEvents.Infrastructure.Security;
using UbbEvents.Infrastructure.Time;
using UbbEvents.Infrastructure.Programme;

namespace UbbEvents.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Brak connection stringa 'DefaultConnection'.");
        services.AddSingleton<AuditInterceptor>();
        services.AddSingleton<ICommentSignals, CommentSignals>();
        services.AddSingleton<PlacesChanges>();
        services.AddSingleton<IPlacesChanges>(provider => provider.GetRequiredService<PlacesChanges>());
        services.AddSingleton<PlacesInterceptor>();
        services.AddDbContextFactory<AppDbContext>((provider, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<AuditInterceptor>(), provider.GetRequiredService<PlacesInterceptor>()));
        services.AddSingleton<IUnitOfWorkFactory, UnitOfWorkFactory>();
        services.AddSingleton<IDictionaryQueries, DictionaryQueries>();
        services.AddSingleton<ILocationQueries, LocationQueries>();
        services.AddSingleton<IEditionQueries, EditionQueries>();
        services.AddSingleton<IAppSettingsQueries, AppSettingsQueries>();
        services.AddSingleton<ICoordinatorScopeQueries, CoordinatorScopeQueries>();
        services.AddSingleton<IAuditQueries, AuditQueries>();
        services.AddSingleton<IOfferQueries, OfferQueries>();
        services.AddSingleton<IOfferReviewQueries, OfferReviewQueries>();
        services.AddSingleton<IScheduleQueries, ScheduleQueries>();
        services.AddSingleton<IScheduleExportQueries, ScheduleQueries>();
        services.AddSingleton<IProgramQueries, ProgramQueries>();
        services.AddSingleton<IReservationQueries, ReservationQueries>();
        services.AddSingleton<IReservationExportQueries, ReservationQueries>();
        services.AddSingleton<IEmailTemplateQueries, EmailTemplateQueries>();
        services.AddSingleton<IWorkbookWriter, XlsxWorkbookWriter>();
        services.AddSingleton<IPathQueries, PathQueries>();
        services.AddSingleton<IImageQueries, ImageQueries>();
        services.AddSingleton<IPrivacyClauses, PrivacyClauses>();
        services.AddSingleton<IPrivacyRetention, PrivacyRetention>();
        services.AddSingleton<IInactiveAccounts, InactiveAccounts>();
        services.AddSingleton<ICurrentActor, CurrentActor>();
        services.AddSingleton<TimeProvider>(UniversityTime.Create(configuration["App:TimeZone"]));
        services.AddSingleton<IRoleAccessProvider, RoleAccessCache>();
        services.AddSingleton<IAccessChanges, AccessChanges>();
        services.AddScoped<IAccountDirectory, AccountDirectory>();
        services.AddSingleton<IAccountIdentity, AccountIdentity>();

        services.AddKeyProtection(configuration);
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database").AddCheck<ImageFolderCheck>("images");

        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .Validate(o => o.IsValid(), "Nieprawidłowe ustawienia w sekcji Email (port, Security, liczby dodatnie).")
            .ValidateOnStart();
        services.AddScoped<IEmailTransport, SmtpEmailTransport>();
        services.AddHostedService<EmailOutboxWorker>();

        services.Configure<ImageOptions>(configuration.GetSection(ImageOptions.SectionName));
        services.AddSingleton(provider => new ImageUploadSettings(
            provider.GetRequiredService<IOptions<ImageOptions>>().Value.UploadsPerHour));
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<IImageFiles, ImageFiles>();
        services.AddHostedService<ImageCleanupWorker>();
        services.AddHostedService<OfferCompletionWorker>();
        services.AddSingleton<WaitlistSignal>();
        services.AddSingleton<IWaitlistSignal>(provider => provider.GetRequiredService<WaitlistSignal>());
        services.AddHostedService<WaitlistWorker>();
        services.AddOptions<ReminderOptions>()
            .Bind(configuration.GetSection(ReminderOptions.SectionName))
            .Validate(o => o.IsValid(), "Nieprawidłowe ustawienia w sekcji Reminders (godziny 0–24, liczby dodatnie).")
            .ValidateOnStart();
        services.AddHostedService<ReminderWorker>();
        services.AddOptions<PrivacyOptions>()
            .Bind(configuration.GetSection(PrivacyOptions.SectionName))
            .Validate(o => o.IsValid(), "Nieprawidłowe ustawienia w sekcji Privacy (IntervalMinutes dodatnie).")
            .ValidateOnStart();
        services.AddHostedService<PrivacyWorker>();
        return services;
    }
}
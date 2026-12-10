using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShuttleVNBackend.Application.Interfaces.Repositories;
using ShuttleVNBackend.Application.Interfaces.Repositories.Bookings;
using ShuttleVNBackend.Application.Interfaces.Repositories.Courts;
using ShuttleVNBackend.Application.Interfaces.Repositories.System;
using ShuttleVNBackend.Application.Interfaces.Repositories.Users;
using ShuttleVNBackend.Application.Interfaces.Users;
using ShuttleVNBackend.Application.UseCases.Authentication.Services;
using ShuttleVNBackend.Application.UseCases.Bookings.Services;
using ShuttleVNBackend.Application.UseCases.Courts.Services;
using ShuttleVNBackend.Application.UseCases.Statistics.Services;
using ShuttleVNBackend.Application.UseCases.System;
using ShuttleVNBackend.Application.UseCases.Users.Services;
using ShuttleVNBackend.Infrastructure.Assistant;
using ShuttleVNBackend.Infrastructure.Email.AccountSetup;
using ShuttleVNBackend.Infrastructure.Email.Notifications;
using ShuttleVNBackend.Infrastructure.Email.Providers;
using ShuttleVNBackend.Infrastructure.Persistence.Interceptors;
using ShuttleVNBackend.Infrastructure.Persistence.Repositories.Bookings;
using ShuttleVNBackend.Infrastructure.Persistence.Repositories.Courts;
using ShuttleVNBackend.Infrastructure.Persistence.Repositories.System;
using ShuttleVNBackend.Infrastructure.Persistence.Repositories.Users;
using ShuttleVNBackend.Infrastructure.Users;

namespace ShuttleVNBackend.Infrastructure.Persistence;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        services.AddDbContext<ShuttleVnDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString);
            options.AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
            options.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        });

        // Key ring lives in PostgreSQL because the API runs on hosts with an
        // ephemeral filesystem (Render); a container-local ring breaks cookies
        // and antiforgery tokens on every restart or deploy.
        services.AddDbContext<DataProtectionDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable(DataProtectionDbContext.MigrationsHistoryTable)));

        services.AddSingleton(TimeProvider.System);
        services.AddEmailService(configuration);
        services.AddAccountSetup(configuration);
        services.AddAssistant(configuration);
        services.AddHostedService<BookingNotificationWorker>();
        services.AddDataProtection()
            .SetApplicationName("ShuttleVNBackend")
            .PersistKeysToDbContext<DataProtectionDbContext>();
        services.AddHttpContextAccessor();
        services.AddScoped<IBookingIdempotency, BookingIdempotency>();

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ShuttleVnDbContext>());

        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<ICourtRepository, CourtRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IInvoiceCodeGenerator, InvoiceCodeGenerator>();
        services.AddScoped<IStatisticsRepository, StatisticsRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IPricingRuleRepository, PricingRuleRepository>();
        services.AddScoped<IVerificationCodeRepository, VerificationCodeRepository>();
        services.AddScoped<ICurrentUser, CurrentUser>();

        services.AddScoped<AppAuthService>();
        services.AddScoped<PasswordSetupService>();
        services.AddScoped<AccountService>();
        services.AddScoped<AvatarService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<CourtService>();
        services.AddScoped<CourtScheduleService>();
        services.AddScoped<PricingRuleService>();
        services.AddScoped<AuditService>();
        services.AddScoped<StatisticsService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<BookingService>();
        services.AddScoped<BookingLifecycle>();
        services.AddScoped<BookingRescheduleService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<BookingRequestService>();
        services.AddScoped<AdminBookingService>();
        services.AddScoped<QuickLookupService>();

        services.AddScoped<AuditInterceptor>();

        return services;
    }
}

using Identity.Application.Administration;
using Identity.Application.Confirmation;
using Identity.Application.Registration;
using Identity.Domain.Accounts;
using Identity.Infrastructure.Administration;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Confirmation;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Registration;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Hosting;

public static class AccountServiceCollectionExtensions
{
    public static IServiceCollection AddAccountServices(this IServiceCollection services, bool development)
    {
        ConfigureAccountOptions(services, development);
        services.AddScoped<IRegistrationStore, RegistrationStore>();
        services.AddScoped<ConfirmationRequestFactory>();
        services.AddScoped<IResendConfirmationStore, ResendConfirmationStore>();
        services.AddScoped<IEmailConfirmationStore, EmailConfirmationStore>();
        services.AddScoped<IAdministratorAssignmentStore, AdministratorAssignmentStore>();
        services.AddScoped<IAdminAccountReader, AdminAccountReader>();
        services.AddScoped<IAccountBlockingStore, AccountBlockingStore>();

        services.AddIdentityCore<IdentityUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.User.AllowedUserNameCharacters = string.Empty; // The login is an email, validated by the registration use case.
            options.SignIn.RequireConfirmedEmail = true;
        })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<IdentityDatabase>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        services.AddOptions<LockoutOptions>()
            .BindConfiguration("Identity:Lockout", binder => binder.ErrorOnUnknownConfiguration = true)
            .Validate(lockout => lockout.AllowedForNewUsers && lockout.MaxFailedAccessAttempts > 0 &&
                lockout.DefaultLockoutTimeSpan > TimeSpan.Zero, "Identity account lockout must be enabled with positive limits.")
            .ValidateOnStart();
        services.AddOptions<IdentityOptions>()
            .Configure<IOptions<LockoutOptions>>((options, lockout) => options.Lockout = lockout.Value);
        services.AddOptions<DataProtectionTokenProviderOptions>()
            .Configure<IOptions<ConfirmationOptions>>((tokenOptions, confirmationOptions) =>
                tokenOptions.TokenLifespan = confirmationOptions.Value.Lifetime);

        if (development)
        {
            services.TryAddSingleton<IConfirmationMailbox>(sp =>
            {
                string? configured = sp.GetRequiredService<IOptions<DevelopmentMailboxOptions>>().Value.Directory;
                string directory = string.IsNullOrWhiteSpace(configured)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "microservices", "identity-mailbox")
                    : configured;
                return new DevelopmentMailbox(Path.GetFullPath(directory));
            });
            services.AddHostedService<ConfirmationDispatcher>();
        }

        return services;
    }

    private static void ConfigureAccountOptions(IServiceCollection services, bool development)
    {
        services.AddOptions<RegistrationOptions>()
            .BindConfiguration(RegistrationOptions.SectionName)
            .ValidateOnStart();
        services.AddOptions<ConfirmationOptions>()
            .BindConfiguration(ConfirmationOptions.SectionName)
            .Validate(options => ConfirmationOptions.IsGatewayOrigin(options.GatewayOrigin, development),
                "Confirmation:GatewayOrigin must be an absolute Gateway origin (HTTPS outside Development).")
            .Validate(options => options.Lifetime > TimeSpan.Zero, "Confirmation:Lifetime must be positive.")
            .Validate(options => options.ResendPause >= TimeSpan.Zero, "Confirmation:ResendPause must not be negative.")
            .ValidateOnStart();
        services.AddOptions<DevelopmentMailboxOptions>()
            .BindConfiguration(DevelopmentMailboxOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton(sp => new RegistrationPolicy(
            sp.GetRequiredService<IOptions<RegistrationOptions>>().Value.Enabled));
        services.AddSingleton(sp =>
        {
            ConfirmationOptions options = sp.GetRequiredService<IOptions<ConfirmationOptions>>().Value;
            string origin = options.GatewayOrigin
                ?? throw new InvalidOperationException("Confirmation:GatewayOrigin is required.");
            return new ConfirmationSettings(new Uri(origin), options.Lifetime, options.ResendPause);
        });
    }
}

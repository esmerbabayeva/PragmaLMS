using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;

namespace Pragma.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment? environment = null)
    {
        // 1. Verilənlər Bazası konfiqurasiyası
        if (configuration.GetValue<bool>("UseInMemoryDatabase"))
        {
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(configuration["InMemoryDbName"] ?? "PragmaLMS_TestDb"));
        }
        else
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection") 
                ?? "Server=(localdb)\\mssqllocaldb;Database=PragmaLMS_Db;Trusted_Connection=True;MultipleActiveResultSets=true";

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(connectionString, sqlOptions =>
                {
                    sqlOptions.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                    sqlOptions.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
                }));
        }

        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        // 2. ASP.NET Identity (Guid əsaslı) - Vahid PasswordPolicy siyasəti
        services.AddIdentity<ApplicationUser, ApplicationRole>(options =>
        {
            options.Password.RequireDigit = PasswordPolicy.RequireDigit;
            options.Password.RequireLowercase = PasswordPolicy.RequireLowercase;
            options.Password.RequireUppercase = PasswordPolicy.RequireUppercase;
            options.Password.RequireNonAlphanumeric = PasswordPolicy.RequireNonAlphanumeric;
            options.Password.RequiredLength = PasswordPolicy.RequiredLength;
            options.Password.RequiredUniqueChars = 1;
            options.User.RequireUniqueEmail = true;
        })
        .AddEntityFrameworkStores<AppDbContext>()
        .AddDefaultTokenProviders();

        services.AddOptions<IdentityOptions>().Configure<IConfiguration>((options, config) =>
            LockoutSettings.Apply(options.Lockout, config.GetSection(LockoutSettings.SectionName).Get<LockoutSettings>() ?? new LockoutSettings()));
        services.AddScoped<PasswordAttemptGuard>();

        // 3. JWT Autentifikasiyası
        var envName = environment?.EnvironmentName ?? "Production";
        var secretKey = JwtKeyValidator.ValidateAndGetKey(configuration["Jwt:SecretKey"], envName);
        var issuer = configuration["Jwt:Issuer"] ?? "PragmaAPI";
        var audience = configuration["Jwt:Audience"] ?? "PragmaClient";

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
                ValidateIssuer = true,
                ValidIssuer = issuer,
                ValidateAudience = true,
                ValidAudience = audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var path = context.HttpContext.Request.Path;
                    if (path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase))
                    {
                        var accessToken = context.Request.Query["access_token"].FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(accessToken))
                        {
                            context.Token = accessToken;
                        }
                    }

                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var stampClaim = context.Principal?.FindFirst("security_stamp")?.Value;
                    var userIdStr = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                    if (stampClaim != null && Guid.TryParse(userIdStr, out var userId))
                    {
                        var db = context.HttpContext.RequestServices.GetService<AppDbContext>();
                        if (db != null)
                        {
                            try
                            {
                                var userState = await db.Users
                                    .AsNoTracking()
                                    .Where(u => u.Id == userId)
                                    .Select(u => new { u.IsActive, u.IsDeleted, u.LockoutEnd, u.SecurityStamp })
                                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                                var isLocked = userState?.LockoutEnd.HasValue == true && userState.LockoutEnd.Value > DateTimeOffset.UtcNow;
                                if (userState == null || userState.IsDeleted || !userState.IsActive || isLocked ||
                                    !string.Equals(userState.SecurityStamp ?? string.Empty, stampClaim, StringComparison.Ordinal))
                                {
                                    context.Fail("Token invalidated by security stamp or account status change.");
                                }
                            }
                            catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
                            {
                                // Request aborted by client; fail validation silently without throwing 500.
                                context.Fail("Request aborted.");
                            }
                            catch (Exception ex)
                            {
                                var logger = context.HttpContext.RequestServices
                                    .GetService<ILoggerFactory>()?
                                    .CreateLogger("Pragma.Auth.JwtBearer");
                                logger?.LogWarning(ex, "OnTokenValidated database check failed for user {UserId}.", userId);
                                context.Fail("Token validation could not be completed.");
                            }
                        }
                    }
                }
            };
        });

        // 4. HybridCache (L1 Memory + Stampede Qoruması)
        #pragma warning disable EXTEXP0018
        services.AddHybridCache();
        #pragma warning restore EXTEXP0018

        // 5. İnfrastruktur servisləri
        services.AddHttpContextAccessor();
        services.AddScoped<IGoogleAuthService, GoogleAuthService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IUserLookupService, UserLookupService>();
        services.AddScoped<IExcelExporter, ClosedXMLExcelExporter>();
        services.AddScoped<ICertificateGenerator, QuestPdfCertificateGenerator>();
        services.AddScoped<ICertificatePublicSettings, CertificatePublicSettings>();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IAvatarStorageService, LocalAvatarStorageService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddHttpClient<IGoogleTokenValidator, GoogleTokenValidator>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<ISubscriptionService, SubscriptionService>();
        services.AddScoped<IProRenewalService, ProRenewalService>();
        services.AddScoped<IPaymentGateway, Pragma.Infrastructure.Payments.SandboxPaymentGateway>();
        services.AddScoped<IProCheckoutService, ProCheckoutService>();
        services.AddSingleton<IReceiptPdfGenerator, QuestPdfReceiptGenerator>();
        services.AddScoped<IProExpiryReminder, ProExpiryReminder>();
        services.AddScoped<IAccountService, AccountService>();

        var enableRenewalBg = configuration.GetValue<bool?>("Subscription:EnableRenewalBackgroundService")
            ?? !(environment?.IsEnvironment("Testing") ?? false);
        if (enableRenewalBg)
        {
            services.AddHostedService<ProRenewalHostedService>();
        }

        services.AddScoped<JitsiLiveRoomProvider>();
        services.AddHttpClient<DailyLiveRoomProvider>(client =>
        {
            client.BaseAddress = new Uri("https://api.daily.co/v1/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        var liveProvider = configuration["LiveSessions:Provider"]?.Trim().ToLowerInvariant();
        var dailyApiKey = configuration["Daily:ApiKey"] ?? Environment.GetEnvironmentVariable("DAILY_API_KEY");

        if (liveProvider == "daily" || (liveProvider != "jitsi" && !string.IsNullOrWhiteSpace(dailyApiKey)))
        {
            services.AddHttpClient<ILiveRoomProvider, DailyLiveRoomProvider>(client =>
            {
                client.BaseAddress = new Uri("https://api.daily.co/v1/");
                client.Timeout = TimeSpan.FromSeconds(30);
            });
        }
        else
        {
            services.AddScoped<ILiveRoomProvider, JitsiLiveRoomProvider>();
        }

        services.AddHttpClient("AiMentor", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddSingleton(sp =>
        {
            var cfg = sp.GetRequiredService<IConfiguration>();
            var freeDailyAiLimit = int.TryParse(cfg["Ai:FreeDailyLimit"], out var parsedAiLimit) && parsedAiLimit > 0
                ? parsedAiLimit
                : 10;

            var rateLimitPerMinute = int.TryParse(cfg["AiMentor:RateLimitPerMinute"], out var parsedRateLimit) && parsedRateLimit > 0
                ? parsedRateLimit
                : 15;

            var geminiApiKey = cfg["AiMentor:ApiKey"];
            if (string.IsNullOrWhiteSpace(geminiApiKey))
                geminiApiKey = cfg["Gemini:ApiKey"] ?? cfg["Ai:GeminiApiKey"];

            var geminiModel = !string.IsNullOrWhiteSpace(cfg["AiMentor:Model"])
                ? cfg["AiMentor:Model"]!.Trim()
                : (!string.IsNullOrWhiteSpace(cfg["Ai:GeminiModel"]) ? cfg["Ai:GeminiModel"]!.Trim() : AiSettings.DefaultGeminiModel);

            return new AiSettings
            {
                Provider = cfg["Ai:Provider"] ?? "Gemini",
                GeminiApiKey = geminiApiKey,
                GeminiModel = geminiModel,
                Local7BEndpoint = cfg["Ai:Local7BEndpoint"] ?? "http://localhost:11434/api/generate",
                Local7BModel = cfg["Ai:Local7BModel"] ?? "llama3:8b",
                FreeDailyLimit = freeDailyAiLimit,
                RateLimitPerMinute = rateLimitPerMinute
            };
        });

        var freeMaxActive = int.TryParse(configuration["Enrollment:FreeMaxActiveCourses"], out var parsedMaxCourses) && parsedMaxCourses >= 0
            ? parsedMaxCourses
            : 2;
        services.AddSingleton(new EnrollmentSettings { FreeMaxActiveCourses = freeMaxActive });
        services.AddScoped<IAiQuotaService, AiQuotaService>();

        return services;
    }
}

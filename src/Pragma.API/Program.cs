using System.Security.Claims;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Pragma.API.Authorization;
using Pragma.API.Configuration;
using Pragma.API.Filters;
using Pragma.API.Middlewares;
using Pragma.Application;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Scalar.AspNetCore;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/pragma-api-.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog();

// Təhlükəsizlik: Jwt:SecretKey ilkin yoxlanışı (boş olduqda aydın xəta mesajı ilə dayanır)
try
{
    JwtKeyValidator.EnsureConfigured(builder.Configuration["Jwt:SecretKey"], builder.Environment.EnvironmentName);
}
catch (InvalidOperationException ex)
{
    Log.Fatal("XƏTA: {ErrorMessage}", ex.Message);
    Console.ForegroundColor = ConsoleColor.Red;
    Console.Error.WriteLine($"\n[BAŞLANĞIC XƏTASI] {ex.Message}\n");
    Console.ResetColor();
    Environment.ExitCode = 1;
    return;
}

builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration, builder.Environment);
builder.Services.AddMemoryCache();

builder.Services.AddRouting(options => options.LowercaseUrls = true);

builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
    options.ApiVersionReader = ApiVersionReader.Combine(
        new UrlSegmentApiVersionReader(),
        new QueryStringApiVersionReader("api-version"),
        new HeaderApiVersionReader("X-Version"));
}).AddMvc().AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV";
    options.SubstituteApiVersionInUrl = true;
});

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problemDetails = new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Validation Error",
            Detail = LocalizedModelBindingMessages.ValidationDetail,
            Instance = context.HttpContext.Request.Path
        };
        problemDetails.Extensions["code"] = LocalizedModelBindingMessages.ValidationCode;
        problemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        return new BadRequestObjectResult(problemDetails);
    };
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (context, ct) => new ValueTask(RateLimitProblemWriter.WriteAsync(context.HttpContext, context.Lease, ct));
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Environment.IsEnvironment("Testing") ? 10_000 : 10,
                Window = TimeSpan.FromMinutes(1)
            }));
    options.AddPolicy(SessionRateLimitPolicy.Name, httpContext =>
        SessionRateLimitPolicy.Create(httpContext, builder.Environment.IsEnvironment("Testing")));
    options.AddPolicy("ai", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1)
            }));
    options.AddPolicy("verify", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Environment.IsEnvironment("Testing") ? 10_000 : 20,
                Window = TimeSpan.FromMinutes(1)
            }));
    options.AddPolicy("payments", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Environment.IsEnvironment("Testing") ? 10_000 : 20,
                Window = TimeSpan.FromMinutes(1)
            }));
});

var forwardedHeadersEnabled = builder.Configuration.GetValue<bool>("ForwardedHeaders:Enabled");
if (forwardedHeadersEnabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
        var knownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>();
        foreach (var proxy in knownProxies)
        {
            if (System.Net.IPAddress.TryParse(proxy, out var ip))
            {
                options.KnownProxies.Add(ip);
            }
        }
        var knownNetworks = builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? Array.Empty<string>();
        foreach (var net in knownNetworks)
        {
            var parts = net.Split('/');
            if (parts.Length == 2 && System.Net.IPAddress.TryParse(parts[0], out var prefixIp) && int.TryParse(parts[1], out var prefixLength))
            {
                options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefixIp, prefixLength));
            }
        }
    });
}

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidationFilter>();
    LocalizedModelBindingMessages.Apply(options);
});

builder.Services.AddAuthorization(options =>
{
    // 1. Admin Policies
    options.AddPolicy(AuthorizationPolicies.RequireAdmin, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.CanManageUsers, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.CanManageRoles, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.CanAccessAdminPanel, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.CanAdjustGrades, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.CanViewSystemStatistics, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.CanViewAuditLogs, policy =>
        policy.RequireRole(UserRoles.Admin));

    // 2. Instructor & Content Management Policies
    options.AddPolicy(AuthorizationPolicies.CanManageCourses, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Instructor, UserRoles.Moderator)
              .AddRequirements(new InstructorApprovedRequirement()));

    options.AddPolicy(AuthorizationPolicies.CanManageEnrollments, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Instructor, UserRoles.Moderator)
              .AddRequirements(new InstructorApprovedRequirement()));

    options.AddPolicy(AuthorizationPolicies.CanManageCohorts, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Instructor, UserRoles.Moderator)
              .AddRequirements(new InstructorApprovedRequirement()));

    options.AddPolicy(AuthorizationPolicies.CanManageQuiz, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Instructor, UserRoles.Teacher)
              .AddRequirements(new InstructorApprovedRequirement()));

    options.AddPolicy(AuthorizationPolicies.CanViewGroups, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Moderator, UserRoles.Instructor, UserRoles.Teacher));

    options.AddPolicy(AuthorizationPolicies.CanGradeStudents, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Instructor, UserRoles.Teacher)
              .AddRequirements(new InstructorApprovedRequirement()));

    options.AddPolicy(AuthorizationPolicies.CanPostAnnouncements, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Teacher, UserRoles.Instructor)
              .AddRequirements(new InstructorApprovedRequirement()));

    options.AddPolicy(AuthorizationPolicies.CanViewResults, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Moderator, UserRoles.Instructor, UserRoles.Teacher));

    options.AddPolicy(AuthorizationPolicies.CanViewAssignedCourseContent, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Moderator, UserRoles.Instructor, UserRoles.Teacher, UserRoles.Student));

    // 3. Student Policies (Yalnız Student rolu üçündür)
    options.AddPolicy(AuthorizationPolicies.RequireStudent, policy =>
        policy.RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.CanViewOwnCourses, policy =>
        policy.RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.CanTrackProgress, policy =>
        policy.RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.CanTakeQuiz, policy =>
        policy.RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.CanViewOwnGrades, policy =>
        policy.RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.CanManageProfile, policy =>
        policy.RequireAuthenticatedUser());
});
builder.Services.AddScoped<IAuthorizationHandler, InstructorApprovedHandler>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

var corsSectionOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
var rootAllowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
var allowedOrigins = corsSectionOrigins.Length > 0 ? corsSectionOrigins : rootAllowedOrigins;
if (allowedOrigins.Length == 0 && (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")))
{
    allowedOrigins = ["http://localhost:5089", "http://localhost:5000", "http://localhost:5298", "https://localhost:5001"];
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.DisallowCredentials();
        }
    });
});

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Info = new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "Pragma LMS RESTful API",
            Version = "v1",
            Description = "Code Academy Final Layihəsi #20 · .NET 10 Onion Architecture LMS RESTful API.\n\n" +
                          "Əsas funksionallıqlar:\n" +
                          "• Kohort əsaslı akademik tədris axını və cədvəl idarəetməsi\n" +
                          "• 30/30/40 akademik qiymətləndirmə (Kviz ortalaması 30%, Mini layihələr 30%, Final layihə 40%)\n" +
                          "• 7 günlük server-tərəfli davamiyyət qaydası (3 gecikmə = 1 qayıb, limit 6 qayıb)\n" +
                          "• QuestPDF ilə 2 növ vektorlu sertifikat (Diplom və Dərsdə iştirak) və QR kod doğrulaması\n" +
                          "• ClosedXML ilə 3 vərəqli Excel dərəcə jurnalı ixracı (Qiymətlər, Davamiyyət, Xülasə)\n" +
                          "• Google Gemini və Local 7B AI mentoru (Sokratik tədris, fallback dəstəyi)\n" +
                          "• Pro abunəlik və ödənişli kursların məzmun qoruması\n" +
                          "• Daily.co və Jitsi Meet ilə canlı video dərslər (10 dəqiqəlik giriş pəncərəsi qaydası)\n" +
                          "• JWT Bearer access + refresh token rotation və Google Sign-In dəstəyi",
            Contact = new Microsoft.OpenApi.Models.OpenApiContact
            {
                Name = "Pragma LMS Dəstək Xidməti",
                Email = "support@pragma.edu.az"
            }
        };

        document.Components ??= new Microsoft.OpenApi.Models.OpenApiComponents();
        document.Components.SecuritySchemes["Bearer"] = new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = Microsoft.OpenApi.Models.ParameterLocation.Header,
            Description = "JWT Bearer access token daxil edin. Nümunə: Bearer {token}"
        };

        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, cancellationToken) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var hasAuthorize = metadata.OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Any();
        var allowAnonymous = metadata.OfType<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Any();

        if (hasAuthorize && !allowAnonymous)
        {
            operation.Security ??= new List<Microsoft.OpenApi.Models.OpenApiSecurityRequirement>();
            operation.Security.Add(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
            {
                [new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Reference = new Microsoft.OpenApi.Models.OpenApiReference
                    {
                        Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                }] = Array.Empty<string>()
            });

            operation.Responses.TryAdd("401", new Microsoft.OpenApi.Models.OpenApiResponse
            {
                Description = "Autentifikasiya tələb olunur (Token daxil edilməyib, etibarsızdır və ya vaxtı bitib)."
            });

            operation.Responses.TryAdd("403", new Microsoft.OpenApi.Models.OpenApiResponse
            {
                Description = "Giriş qadağandır (İstifadəçinin tələb olunan rolu və ya resurs mülkiyyəti hüququ çatmır)."
            });
        }

        return Task.CompletedTask;
    });
});

var app = builder.Build();

if (builder.Configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.MapHealthChecks("/health");

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("Pragma LMS API Documentation - Scalar OpenAPI")
               .WithTheme(ScalarTheme.DeepSpace)
               .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);

        options.OperationTitleSource = OperationTitleSource.Path;
    });

    app.MapGet("/scalar", () => Results.Redirect("/scalar/v1"));
    app.MapGet("/docs", () => Results.Redirect("/scalar/v1"));
}

if (GoogleClientId.Get(app.Configuration) is null)
{
    app.Logger.LogWarning(
        "Google:ClientId is not configured; Google sign-in is disabled. Set it with 'dotnet user-secrets set \"Google:ClientId\" <id>' (Development) or the Google__ClientId environment variable.");
}

app.MapGet("/api/config", (IConfiguration configuration, IWebHostEnvironment environment) =>
{
    var adminUrl = configuration["AdminPanel:Url"] ?? "http://localhost:5089";
    var isDev = environment.IsDevelopment();
    var allowDemoUpgrade = SandboxPayments.IsEnabled(configuration, environment);
    var googleClientId = GoogleClientId.Get(configuration);

    return Results.Ok(new
    {
        adminPanelUrl = adminUrl,
        isDevelopment = isDev,
        allowDemoUpgrade,
        googleClientId
    });
}).AllowAnonymous();

app.UseDefaultFiles();
app.UseStaticFiles();

var avatarStorage = app.Services.GetRequiredService<IAvatarStorageService>();
Directory.CreateDirectory(avatarStorage.RootPath);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(avatarStorage.RootPath),
    RequestPath = "/media/avatars",
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=86400";
    }
});

app.MapGet("/", () => Results.Redirect("/portal/index.html"));
app.MapGet("/portal", () => Results.Redirect("/portal/index.html"));
app.MapGet("/app", () => Results.Redirect("/portal/index.html"));
app.MapGet("/login", () => Results.Redirect("/portal/login.html"));
app.MapGet("/register", () => Results.Redirect("/portal/register.html"));
app.MapGet("/auth/callback", () => Results.Redirect("/portal/callback.html"));
app.MapGet("/verify/{code}", (string code) => Results.Redirect($"/portal/verify.html?code={Uri.EscapeDataString(code)}")).AllowAnonymous();
app.MapGet("/verify", () => Results.Redirect("/portal/verify.html")).AllowAnonymous();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors("AllowAll");

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    var context = services.GetRequiredService<AppDbContext>();
    var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
    var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();

    if (context.Database.IsInMemory())
    {
        await context.Database.EnsureCreatedAsync();
    }
    else if (context.Database.IsRelational())
    {
        const int maxRetries = 30;
        for (int retry = 1; retry <= maxRetries; retry++)
        {
            try
            {
                logger.LogInformation("Verilənlər bazası miqrasiyası tətbiq olunur (Cəhd {Retry}/{MaxRetries})...", retry, maxRetries);
                await context.Database.MigrateAsync();
                logger.LogInformation("Verilənlər bazası miqrasiyası uğurla tamamlandı.");
                break;
            }
            catch (Exception ex)
            {
                if (retry < maxRetries)
                {
                    logger.LogWarning(ex, "Verilənlər bazasına qoşulmaq mümkün olmadı. 5 saniyə sonra yenidən cəhd ediləcək ({Retry}/{MaxRetries}).", retry, maxRetries);
                    await Task.Delay(TimeSpan.FromSeconds(5));
                }
                else
                {
                    logger.LogCritical(ex, "FATAL: {MaxRetries} cəhddən sonra verilənlər bazasına qoşulmaq və miqrasiyanı tətbiq etmək mümkün olmadı.", maxRetries);
                    throw new InvalidOperationException($"FATAL: Database migration failed after {maxRetries} attempts.", ex);
                }
            }
        }
    }

    await PragmaDbSeeder.SeedAsync(context, userManager, roleManager, logger, app.Configuration, app.Environment);
}

app.Run();

public partial class Program { }

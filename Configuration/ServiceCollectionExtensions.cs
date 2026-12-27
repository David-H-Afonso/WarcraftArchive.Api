using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Threading.RateLimiting;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Infrastructure.ExternalServices;

namespace WarcraftArchive.Api.Configuration;

public static class ServiceCollectionExtensions
{
    // ── .env file loading (local development) ────────────────────────────────

    public static WebApplicationBuilder LoadEnvironmentFile(this WebApplicationBuilder builder)
    {
        var envFilePath = Path.Combine(Directory.GetCurrentDirectory(), ".env");
        if (File.Exists(envFilePath))
        {
            foreach (var line in File.ReadAllLines(envFilePath))
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
                var parts = line.Split('=', 2);
                if (parts.Length == 2)
                    Environment.SetEnvironmentVariable(parts[0].Trim(), parts[1].Trim());
            }
        }
        return builder;
    }

    // ── Environment variable overrides (12-factor) ───────────────────────────

    public static WebApplicationBuilder ApplyEnvironmentOverrides(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;

        ApplyEnvOverride(config, "DatabaseSettings:DatabasePath", "DATABASE_PATH");
        ApplyEnvOverride(config, "JwtSettings:SecretKey", "JWT_SECRET_KEY");
        ApplyEnvOverride(config, "JwtSettings:Issuer", "JWT_ISSUER");
        ApplyEnvOverride(config, "JwtSettings:Audience", "JWT_AUDIENCE");
        ApplyEnvOverrideInt(config, "JwtSettings:AccessTokenMinutes", "JWT_ACCESS_TOKEN_MINUTES");
        ApplyEnvOverrideInt(config, "JwtSettings:RefreshTokenDays", "JWT_REFRESH_TOKEN_DAYS");
        ApplyEnvOverrideInt(config, "Sync:MaxAttempts", "SYNC_MAX_ATTEMPTS");
        ApplyEnvOverrideInt(config, "Sync:BaseRetryDelayMilliseconds", "SYNC_BASE_RETRY_DELAY_MS");
        ApplyEnvOverrideInt(config, "Sync:LeaseMinutes", "SYNC_LEASE_MINUTES");
        ApplyEnvOverrideInt(config, "Sync:RetentionDays", "SYNC_RETENTION_DAYS");
        ApplyEnvOverrideInt(config, "Sync:RevalidationIntervalMinutes", "SYNC_REVALIDATION_INTERVAL_MINUTES");
        ApplyEnvOverrideInt(config, "Sync:WorkerPollMilliseconds", "SYNC_WORKER_POLL_MS");
        ApplyEnvOverrideInt(config, "Sync:MaintenanceIntervalMinutes", "SYNC_MAINTENANCE_INTERVAL_MINUTES");
        ApplyEnvOverrideInt(config, "Sync:MaxDueCursorsPerPass", "SYNC_MAX_DUE_CURSORS");
        ApplyEnvOverrideInt(config, "Sync:MediaMaxBytes", "SYNC_MEDIA_MAX_BYTES");
        ApplyEnvOverrideInt(config, "Sync:ExportRetentionDays", "SYNC_EXPORT_RETENTION_DAYS");
        ApplyEnvOverrideInt(config, "ProviderHttp:TimeoutSeconds", "PROVIDER_HTTP_TIMEOUT_SECONDS");
        ApplyEnvOverrideInt(config, "ProviderHttp:MaxAttempts", "PROVIDER_HTTP_MAX_ATTEMPTS");
        ApplyEnvOverrideInt(config, "ProviderHttp:BaseRetryDelayMilliseconds", "PROVIDER_HTTP_BASE_RETRY_DELAY_MS");
        ApplyEnvOverrideInt(config, "ProviderHttp:MaxInlineRetryDelaySeconds", "PROVIDER_HTTP_MAX_INLINE_RETRY_DELAY_SECONDS");
        ApplyEnvOverrideInt(config, "ProviderHttp:MaxResponseBytes", "PROVIDER_HTTP_MAX_RESPONSE_BYTES");
        ApplyEnvOverride(config, "MediaStorage:RootPath", "MEDIA_STORAGE_ROOT");
        ApplyEnvOverrideInt(config, "MediaStorage:MaxBytes", "MEDIA_STORAGE_MAX_BYTES");
        ApplyEnvOverride(config, "BattleNet:ClientId", "BATTLENET_CLIENT_ID");
        ApplyEnvOverride(config, "BattleNet:ClientSecret", "BATTLENET_CLIENT_SECRET");
        ApplyEnvOverride(config, "BattleNet:RedirectUri", "BATTLENET_REDIRECT_URI");
        ApplyEnvOverrideList(config, "BattleNet:RedirectUris", "BATTLENET_REDIRECT_URIS");
        ApplyEnvOverride(config, "BattleNet:ProbeRedirectUri", "BATTLENET_PROBE_REDIRECT_URI");
        ApplyEnvOverride(config, "BattleNet:Region", "BATTLENET_PROFILE_REGION");
        ApplyEnvOverride(config, "BattleNet:Locale", "BATTLENET_LOCALE");
        ApplyEnvOverrideInt(config, "BattleNet:StateLifetimeMinutes", "BATTLENET_STATE_LIFETIME_MINUTES");
        ApplyEnvOverride(config, "BattleNet:DataProtectionKeyPath", "BATTLENET_DATA_PROTECTION_KEY_PATH");
        ApplyEnvOverride(config, "BattleNet:FrontendUrl", "FRONTEND_URL");
        ApplyEnvOverride(config, "GameData:Region", "GAME_DATA_REGION");
        ApplyEnvOverride(config, "GameData:PrimaryLocale", "GAME_DATA_PRIMARY_LOCALE");
        ApplyEnvOverride(config, "GameData:FallbackLocale", "GAME_DATA_FALLBACK_LOCALE");
        ApplyEnvOverrideInt(config, "GameData:ClientTokenSkewSeconds", "GAME_DATA_TOKEN_SKEW_SECONDS");
        ApplyEnvOverrideInt(config, "GameData:MaxPagesPerSync", "GAME_DATA_MAX_PAGES_PER_SYNC");
        ApplyEnvOverrideInt(config, "GameData:PageSize", "GAME_DATA_PAGE_SIZE");
        ApplyEnvOverrideInt(config, "GameData:RetentionDays", "GAME_DATA_RETENTION_DAYS");
        ApplyEnvOverrideInt(config, "GameData:MaxResponseBytes", "GAME_DATA_MAX_RESPONSE_BYTES");
        ApplyEnvOverride(config, "Operations:BackupDirectory", "OPERATIONS_BACKUP_DIRECTORY");
        ApplyEnvOverrideInt(config, "Operations:BackupRetentionCount", "OPERATIONS_BACKUP_RETENTION_COUNT");
        ApplyEnvOverrideInt(config, "Operations:BackupIntervalHours", "OPERATIONS_BACKUP_INTERVAL_HOURS");
        ApplyEnvOverrideInt(config, "Addon:MaxPayloadBytes", "ADDON_MAX_PAYLOAD_BYTES");
        ApplyEnvOverrideInt(config, "Addon:MaxObservations", "ADDON_MAX_OBSERVATIONS");
        ApplyEnvOverrideInt(config, "Addon:MaxGameBuild", "ADDON_MAX_GAME_BUILD");
        ApplyEnvOverride(config, "HouseholdIntegration:ClientId", "HOUSEHOLD_CLIENT_ID");
        ApplyEnvOverrideInt(config, "HouseholdIntegration:AccessTokenMinutes", "HOUSEHOLD_ACCESS_TOKEN_MINUTES");
        ApplyEnvOverrideInt(config, "HouseholdIntegration:RefreshTokenDays", "HOUSEHOLD_REFRESH_TOKEN_DAYS");
        ApplyEnvOverrideInt(config, "HouseholdIntegration:AuthorizationCodeMinutes", "HOUSEHOLD_AUTHORIZATION_CODE_MINUTES");
        ApplyEnvOverrideList(config, "HouseholdIntegration:RedirectUris", "HOUSEHOLD_REDIRECT_URIS");
        ApplyEnvOverride(config, "SeedSettings:AdminEmail", "SEED_ADMIN_EMAIL");
        ApplyEnvOverride(config, "SeedSettings:AdminUsername", "SEED_ADMIN_USERNAME");
        ApplyEnvOverride(config, "SeedSettings:AdminPassword", "SEED_ADMIN_PASSWORD");
        ApplyEnvOverrideBool(config, "SeedSettings:AdminEnabled", "SEED_ADMIN_ENABLED");
        ApplyEnvOverrideBool(config, "SeedSettings:DemoImportEnabled", "DEMO_IMPORT_ENABLED");
        ApplyEnvOverride(config, "SeedSettings:CsvDataPath", "CSV_DATA_PATH");

        var corsOriginEnv =
            Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS") ??
            Environment.GetEnvironmentVariable("FRONTEND_URL");
        if (!string.IsNullOrWhiteSpace(corsOriginEnv))
        {
            var origins = corsOriginEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (var i = 0; i < origins.Length; i++)
                config[$"CorsSettings:AllowedOrigins:{i}"] = origins[i];
        }

        return builder;
    }

    // ── Configuration binding ────────────────────────────────────────────────

    public static IServiceCollection BindConfigurationSections(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseSettings>(configuration.GetSection(DatabaseSettings.SectionName));
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<CorsSettings>(configuration.GetSection(CorsSettings.SectionName));
        services.Configure<SeedSettings>(configuration.GetSection(SeedSettings.SectionName));
        services.Configure<HouseholdIntegrationSettings>(configuration.GetSection(HouseholdIntegrationSettings.SectionName));
        services.Configure<BattleNetSettings>(configuration.GetSection(BattleNetSettings.SectionName));
        services.Configure<GameDataSettings>(configuration.GetSection(GameDataSettings.SectionName));
        services.Configure<AddonSettings>(configuration.GetSection(AddonSettings.SectionName));
        services.Configure<OperationsSettings>(configuration.GetSection(OperationsSettings.SectionName));
        services.Configure<SyncSettings>(configuration.GetSection(SyncSettings.SectionName));
        services.Configure<ProviderHttpSettings>(configuration.GetSection(ProviderHttpSettings.SectionName));
        services.Configure<MediaStorageSettings>(configuration.GetSection(MediaStorageSettings.SectionName));
        return services;
    }

    // ── Database ─────────────────────────────────────────────────────────────

    public static IServiceCollection AddWarcraftArchiveDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var dbSettings = configuration.GetSection(DatabaseSettings.SectionName).Get<DatabaseSettings>() ?? new();
        var dbPath = dbSettings.DatabasePath;
        if (!Path.IsPathRooted(dbPath))
            dbPath = Path.GetFullPath(dbPath);
        var dbDir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dbDir))
            Directory.CreateDirectory(dbDir);

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseSqlite($"Data Source={dbPath}");
            if (dbSettings.EnableSensitiveDataLogging)
                options.EnableSensitiveDataLogging();
        });

        return services;
    }

    // ── Authentication & Authorization ───────────────────────────────────────

    public static IServiceCollection AddWarcraftArchiveAuth(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        var jwtSettings = configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new();
        if (string.IsNullOrWhiteSpace(jwtSettings.SecretKey))
            throw new InvalidOperationException(
                "JWT SecretKey is not configured. Set JWT_SECRET_KEY environment variable.");

        if (environment.IsProduction())
        {
            var insecureDefaults = new[] { "CHANGE_THIS_TO_A_SECURE_KEY_IN_PRODUCTION", "DevOnlySecretKeyThatIsAtLeast32CharactersLong!" };
            if (insecureDefaults.Contains(jwtSettings.SecretKey, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "JWT SecretKey is using a known default value in Production. Set a secure JWT_SECRET_KEY environment variable.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidAudience = jwtSettings.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = ctx =>
                    {
                        var authorization = ctx.Request.Headers.Authorization.ToString();
                        if (authorization.StartsWith("Bearer wai_", StringComparison.OrdinalIgnoreCase))
                            ctx.NoResult();
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async ctx =>
                    {
                        // A token issued before sessions carried an identifier is refused too: the web
                        // exchanges its refresh token for one that has it, without asking to sign in again.
                        var auth = ctx.HttpContext.RequestServices.GetRequiredService<IAuthService>();
                        if (!Guid.TryParse(ctx.Principal?.FindFirst(AuthService.SessionClaim)?.Value, out var sessionId)
                            || !Guid.TryParse(ctx.Principal!.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId)
                            || !await auth.IsSessionActiveAsync(userId, sessionId))
                            ctx.Fail("The session was closed.");
                    },
                    OnAuthenticationFailed = ctx =>
                    {
                        var logger = ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                        if (ctx.Exception.Message.Contains("expired"))
                            logger.LogWarning("JWT token expired");
                        else
                            logger.LogError(ctx.Exception, "JWT authentication failed");
                        return Task.CompletedTask;
                    },
                };
            });

        services.AddAuthorization();

        return services;
    }

    // ── CORS ─────────────────────────────────────────────────────────────────

    public static IServiceCollection AddWarcraftArchiveCors(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        var corsSettings = configuration.GetSection(CorsSettings.SectionName).Get<CorsSettings>() ?? new();
        if (corsSettings.AllowedOrigins.Count == 0 && !environment.IsDevelopment())
            throw new InvalidOperationException(
                "CORS: no AllowedOrigins configured for production. Set CORS_ALLOWED_ORIGINS env var.");

        services.AddCors(options =>
        {
            options.AddPolicy("AllowSpecificOrigins", policy =>
            {
                if (corsSettings.AllowedOrigins.Count > 0)
                    policy.WithOrigins(corsSettings.AllowedOrigins.ToArray()).AllowAnyHeader().AllowAnyMethod();
                else
                    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
            });
            options.AddPolicy("AllowAll", policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
        });

        return services;
    }

    // ── Swagger ──────────────────────────────────────────────────────────────

    public static IServiceCollection AddWarcraftArchiveSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new()
            {
                Title = "WarcraftArchive API",
                Version = "v1",
                Description = "Backend para trackear farmeos de World of Warcraft: personajes, contenido e instancias.",
            });
            c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Description = "JWT Bearer. Formato: Bearer {token}",
                Name = "Authorization",
                In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
            });
            c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
            {
                {
                    new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                    {
                        Reference = new Microsoft.OpenApi.Models.OpenApiReference
                        {
                            Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                            Id   = "Bearer",
                        },
                    },
                    Array.Empty<string>()
                },
            });
        });

        return services;
    }

    // ── Services ─────────────────────────────────────────────────────────────

    public static IServiceCollection AddWarcraftArchiveServices(this IServiceCollection services)
    {
        services.AddSingleton<LoginThrottle>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICharacterService, CharacterService>();
        services.AddScoped<IContentService, ContentService>();
        services.AddScoped<ITrackingService, TrackingService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IWarbandService, WarbandService>();
        services.AddScoped<IUserMotiveService, UserMotiveService>();
        services.AddScoped<IDataService, DataService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IResetService, ResetService>();
        services.AddScoped<IHouseholdIntegrationService, HouseholdIntegrationService>();
        services.AddScoped<IBattleNetService, BattleNetService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IMountService, MountService>();
        services.AddScoped<IReputationService, ReputationService>();
        services.AddScoped<IHubService, HubService>();
        services.AddScoped<IOperationsService, OperationsService>();
        services.AddScoped<IAddonImportService, AddonImportService>();
        services.AddScoped<IAppearanceService, AppearanceService>();
        services.AddScoped<ISyncService, SyncService>();
        services.AddScoped<ISyncMaintenanceService, SyncMaintenanceService>();
        services.AddScoped<IMediaService, MediaService>();
        services.AddScoped<IUserDataExportService, UserDataExportService>();
        services.AddSingleton<IMediaStorage, Infrastructure.Storage.FileSystemMediaStorage>();
        services.AddSingleton(TimeProvider.System);
        services.AddHttpClient("provider", client =>
        {
            client.Timeout = Timeout.InfiniteTimeSpan;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("WarcraftArchive-ProviderClient/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
        });
        services.AddSingleton<IProviderHttpClient, ProviderHttpClient>();
        services.AddHostedService<Infrastructure.Sync.SyncBackgroundService>();
        services.AddHostedService<Infrastructure.Operations.OperationsBackgroundService>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress.Of(context) ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy("household-authorize", context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
            options.AddPolicy("household-token", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                 }));
            options.AddPolicy("battlenet-connect", context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });
        services.AddHttpContextAccessor();
        return services;
    }

    public static IServiceCollection AddBattleNetProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(BattleNetSettings.SectionName).Get<BattleNetSettings>() ?? new();
        var keyPath = Path.GetFullPath(settings.DataProtectionKeyPath);
        Directory.CreateDirectory(keyPath);
        services.AddDataProtection()
            .SetApplicationName("WarcraftArchive")
            .PersistKeysToFileSystem(new DirectoryInfo(keyPath));
        services.AddHttpClient("battlenet", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("WarcraftArchive-BattleNet/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
        });
        services.AddSingleton<IBlizzardGameDataClient, BlizzardGameDataClient>();
        return services;
    }

    public static IServiceCollection AddBattleNetDevelopmentProbe(this IServiceCollection services)
    {
        services.AddSingleton<BattleNetProbeStateStore>();
        services.AddHttpClient<IBattleNetProbeService, BattleNetProbeService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("WarcraftArchive-Development-Probe/1.0");
        });
        return services;
    }

    public static IServiceCollection AddSyncDevelopmentProvider(this IServiceCollection services)
    {
        services.AddSingleton<ISyncProvider, FixtureSyncProvider>();
        return services;
    }

    // ── Private env override helpers ─────────────────────────────────────────

    private static void ApplyEnvOverride(IConfigurationRoot config, string key, string envVar)
    {
        var value = Environment.GetEnvironmentVariable(envVar);
        if (!string.IsNullOrWhiteSpace(value)) config[key] = value;
    }

    private static void ApplyEnvOverrideInt(IConfigurationRoot config, string key, string envVar)
    {
        var value = Environment.GetEnvironmentVariable(envVar);
        if (int.TryParse(value, out _)) config[key] = value!;
    }

    private static void ApplyEnvOverrideBool(IConfigurationRoot config, string key, string envVar)
    {
        var value = Environment.GetEnvironmentVariable(envVar);
        if (!string.IsNullOrWhiteSpace(value)) config[key] = value;
    }

    private static void ApplyEnvOverrideList(IConfigurationRoot config, string key, string envVar)
    {
        var value = Environment.GetEnvironmentVariable(envVar);
        if (string.IsNullOrWhiteSpace(value)) return;

        var entries = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var index = 0; index < entries.Length; index++)
            config[$"{key}:{index}"] = entries[index];
    }
}

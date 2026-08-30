using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Endpoints;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
    builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
}
builder.LoadEnvironmentFile();
builder.ApplyEnvironmentOverrides();
builder.Services.BindConfigurationSections(builder.Configuration);
builder.Services.AddBattleNetProtection(builder.Configuration);
builder.Services.AddWarcraftArchiveDatabase(builder.Configuration);
builder.Services.AddWarcraftArchiveAuth(builder.Configuration, builder.Environment);
builder.Services.AddWarcraftArchiveCors(builder.Configuration, builder.Environment);
builder.Services.AddWarcraftArchiveSwagger();
builder.Services.AddWarcraftArchiveServices();
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddBattleNetDevelopmentProbe();
}

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var helper = new DatabaseStartupHelper(
        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
        scope.ServiceProvider.GetRequiredService<ILogger<DatabaseStartupHelper>>());

    await helper.ApplyMigrationsAsync();

    var seedCfg = scope.ServiceProvider.GetRequiredService<IConfiguration>()
        .GetSection(SeedSettings.SectionName).Get<SeedSettings>() ?? new();

    var adminUser = await helper.SeedAdminAsync(seedCfg);

    if (seedCfg.DemoImportEnabled)
    {
        var importUser = adminUser ?? await helper.GetFirstAdminAsync();
        if (importUser != null)
            await CsvImportHelper.ImportAsync(helper.Context, seedCfg.CsvDataPath, importUser,
                scope.ServiceProvider.GetRequiredService<ILogger<DatabaseStartupHelper>>());
        else
            scope.ServiceProvider.GetRequiredService<ILogger<DatabaseStartupHelper>>()
                .LogWarning("CsvImport: no admin user found — skipping CSV import.");
    }

    var goalService = scope.ServiceProvider.GetRequiredService<WarcraftArchive.Api.Application.Interfaces.IGoalService>();
    var activeUserIds = await helper.Context.Users.AsNoTracking()
        .Where(user => user.IsActive)
        .Select(user => user.Id)
        .ToListAsync();
    foreach (var userId in activeUserIds)
        await goalService.GetTodayAsync(userId);

}

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "WarcraftArchive API v1");
    c.RoutePrefix = "swagger";
});
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseRouting();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
if (app.Environment.IsDevelopment())
    app.UseCors("AllowAll");
else
    app.UseCors("AllowSpecificOrigins");
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health", async (AppDbContext db, ILogger<Program> logger) =>
{
    var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    string dbStatus;
    try
    {
        await db.Database.ExecuteSqlRawAsync("SELECT 1");
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        dbStatus = pending.Count == 0 ? "ok" : $"ok ({pending.Count} pending migration(s))";
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Health check: DB connectivity failed");
        dbStatus = "error";
    }
    var overall = dbStatus.StartsWith("error") ? "degraded" : "healthy";
    var payload = new { status = overall, version, db = dbStatus, timestamp = DateTime.UtcNow };
    return overall == "healthy" ? Results.Ok(payload) : Results.Json(payload, statusCode: 503);
}).AllowAnonymous().WithTags("System");

app.MapAuthEndpoints();
app.MapAdminEndpoints();
app.MapCharacterEndpoints();
app.MapContentEndpoints();
app.MapTrackingEndpoints();
app.MapDashboardEndpoints();
app.MapWarbandEndpoints();
app.MapUserMotiveEndpoints();
app.MapDataEndpoints();
app.MapResetEndpoints();
app.MapHouseholdIntegrationEndpoints();
app.MapBattleNetEndpoints();
app.MapSyncEndpoints();
app.MapMediaEndpoints();
app.MapOwnerDataEndpoints();
app.MapCatalogEndpoints();
app.MapGoalEndpoints();
app.MapMountEndpoints();
app.MapReputationEndpoints();
app.MapAddonEndpoints();
app.MapAppearanceEndpoints();
app.MapHubEndpoints();
app.MapOperationsEndpoints();
if (app.Environment.IsDevelopment())
    app.MapBattleNetProbeEndpoints();

app.Run();

public partial class Program;

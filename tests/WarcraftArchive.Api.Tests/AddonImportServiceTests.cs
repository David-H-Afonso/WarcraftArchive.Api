using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class AddonImportServiceTests
{
    [Fact]
    public async Task ImportingSameSavedVariablesTwiceIsIdempotent()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser();
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var payload = JsonSerializer.Serialize(new
        {
            schemaVersion = "1",
            addonVersion = "1.0.0",
            gameBuild = 110100,
            locale = "enUS",
            characterExternalId = "Illidan-Hero",
            exportedAt = DateTime.UtcNow,
            observations = new[] { new { eventType = "quest", externalId = "123", observedAt = DateTime.UtcNow, value = new { completed = true } } },
        });

        var first = await service.ImportAsync(user.Id, new AddonImportRequest(payload));
        var second = await service.ImportAsync(user.Id, new AddonImportRequest(payload));

        Assert.False(first.Response!.AlreadyImported);
        Assert.True(second.Response!.AlreadyImported);
        Assert.Single(await context.AddonImports.ToListAsync());
        Assert.Single(await context.AddonObservations.ToListAsync());
    }

    [Theory]
    [InlineData("not-json", "invalid_payload")]
    [InlineData("{\"schemaVersion\":\"99\"}", "unsupported_payload_version")]
    public async Task InvalidOrFuturePayloadDoesNotWrite(string payload, string error)
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser();
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var result = await CreateService(context).ImportAsync(user.Id, new AddonImportRequest(payload));

        Assert.Equal(error, result.Error);
        Assert.Empty(await context.AddonImports.ToListAsync());
        Assert.Empty(await context.AddonObservations.ToListAsync());
    }

    private static AddonImportService CreateService(AppDbContext context) => new(
        context,
        Options.Create(new AddonSettings { CurrentSchemaVersion = "1", MaxPayloadBytes = 100_000, MaxObservations = 10 }),
        TimeProvider.System);

    private static User CreateUser() => new() { Email = $"{Guid.NewGuid():N}@test.local", UserName = "Addon User", PasswordHash = "hash", IsActive = true };
    private static async Task<SqliteConnection> OpenConnectionAsync() { var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync(); return connection; }
    private static async Task<AppDbContext> CreateContextAsync(SqliteConnection connection) { var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options); await context.Database.EnsureCreatedAsync(); return context; }
}

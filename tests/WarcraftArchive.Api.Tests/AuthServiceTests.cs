using System.IdentityModel.Tokens.Jwt;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class AuthServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private AppDbContext _context = null!;
    private AuthService _service = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();
        _service = new AuthService(
            _context,
            Options.Create(new JwtSettings { SecretKey = new string('k', 48) }),
            NullLogger<AuthService>.Instance);
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private Task<User?> CreateAsync(string name) => _service.CreateUserAsync($"{name}@example.test", name, "1", false);

    private async Task<(LoginResponse Login, Guid Session)> SignInAsync(string name, string password = "1")
    {
        var login = await _service.LoginAsync(name, password, "agent", null);
        Assert.NotNull(login);
        return (login, SessionOf(login.AccessToken));
    }

    private static Guid SessionOf(string token) =>
        Guid.Parse(new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.Single(claim => claim.Type == AuthService.SessionClaim).Value);

    [Fact]
    public async Task Username_and_email_open_the_same_account_and_nobody_else_can_take_them()
    {
        var ana = await CreateAsync("Ana");
        var eva = await CreateAsync("Eva");
        Assert.Equal(ana!.Id, (await SignInAsync(" ana ")).Login.UserId);
        Assert.Equal(ana.Id, (await SignInAsync("ANA@example.test")).Login.UserId);
        Assert.Null(await _service.LoginAsync("ana", "2", null, null));

        Assert.Null(await _service.CreateUserAsync("new@example.test", "ANA", "1", false));
        Assert.Null(await _service.CreateUserAsync("new@example.test", "ana@example.test", "1", false));
        var (updated, error) = await _service.UpdateUserAsync(eva!.Id, new UpdateUserRequest("eva@example.test", "ana", false, true));
        Assert.Null(updated);
        Assert.NotNull(error);
        Assert.Equal((null, null), await _service.UpdateUserAsync(Guid.NewGuid(), new UpdateUserRequest("x@example.test", "x", false, true)));
    }

    [Fact]
    public async Task A_username_shared_by_older_accounts_is_never_guessed()
    {
        await CreateAsync("Ana");
        var other = await CreateAsync("Eva");
        other!.UserName = "ana";
        await _context.SaveChangesAsync();

        Assert.Null(await _service.LoginAsync("ana", "1", null, null));
        Assert.Equal(other.Id, (await SignInAsync("eva@example.test")).Login.UserId);
    }

    [Fact]
    public async Task A_session_survives_renewal_and_stops_when_it_is_closed()
    {
        var ana = await CreateAsync("Ana");
        var phone = await SignInAsync("ana");
        var pc = await SignInAsync("ana");
        var renewed = await _service.RefreshAsync(pc.Login.RefreshToken, "agent", null);
        Assert.Equal(pc.Session, SessionOf(renewed!.AccessToken));

        var sessions = await _service.GetSessionsAsync(ana!.Id, pc.Session);
        Assert.Equal(2, sessions.Count);
        Assert.Equal(pc.Session, Assert.Single(sessions, session => session.IsCurrent).Id);

        var eva = await CreateAsync("Eva");
        Assert.False(await _service.RevokeSessionAsync(eva!.Id, phone.Session));
        Assert.True(await _service.RevokeSessionAsync(ana.Id, phone.Session));
        _context.ChangeTracker.Clear(); // Every request works with its own context.
        Assert.False(await _service.IsSessionActiveAsync(ana.Id, phone.Session));
        Assert.Null(await _service.RefreshAsync(phone.Login.RefreshToken, null, null));
        Assert.True(await _service.IsSessionActiveAsync(ana.Id, pc.Session));
    }

    [Fact]
    public async Task Reusing_an_old_renewal_token_closes_only_that_session()
    {
        var ana = await CreateAsync("Ana");
        var phone = await SignInAsync("ana");
        var pc = await SignInAsync("ana");
        await _service.RefreshAsync(phone.Login.RefreshToken, null, null);

        Assert.Null(await _service.RefreshAsync(phone.Login.RefreshToken, null, null));
        _context.ChangeTracker.Clear();
        Assert.False(await _service.IsSessionActiveAsync(ana!.Id, phone.Session));
        Assert.True(await _service.IsSessionActiveAsync(ana.Id, pc.Session));
    }

    [Fact]
    public async Task A_new_password_closes_the_other_sessions_and_deactivation_closes_all()
    {
        var ana = await CreateAsync("Ana");
        var phone = await SignInAsync("ana");
        var pc = await SignInAsync("ana");
        await _service.UpdateUserAsync(ana!.Id, new UpdateUserRequest(ana.Email, ana.UserName, false, true, "2"), pc.Session);
        Assert.False(await _service.IsSessionActiveAsync(ana.Id, phone.Session));
        Assert.True(await _service.IsSessionActiveAsync(ana.Id, pc.Session));
        await SignInAsync("ana", "2");

        await _service.UpdateUserAsync(ana.Id, new UpdateUserRequest(ana.Email, ana.UserName, false, false));
        Assert.False(await _service.IsSessionActiveAsync(ana.Id, pc.Session));
        Assert.Null(await _service.LoginAsync("ana", "2", null, null));
    }
}

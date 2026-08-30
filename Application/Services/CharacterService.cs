using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Warcraft;

namespace WarcraftArchive.Api.Application.Services;

public class CharacterService : ICharacterService
{
    private readonly AppDbContext _context;
    private readonly IMediaStorage? _mediaStorage;
    public CharacterService(AppDbContext context, IMediaStorage? mediaStorage = null) { _context = context; _mediaStorage = mediaStorage; }

    public async Task<List<CharacterDto>> GetAllAsync(Guid ownerUserId)
    {
        return await _context.Characters
            .Include(c => c.OwnerUser)
            .Include(c => c.Warband)
            .Where(c => c.OwnerUserId == ownerUserId)
            .OrderBy(c => c.Name)
            .Select(c => ToDto(c))
            .ToListAsync();
    }

    public async Task<CharacterDto?> GetByIdAsync(Guid id, Guid ownerUserId)
    {
        var c = await _context.Characters
            .Include(c => c.OwnerUser)
            .Include(c => c.Warband)
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == ownerUserId);
        return c == null ? null : ToDto(c);
    }

    public async Task<CharacterImageDescriptor?> GetImageAsync(Guid id, Guid ownerUserId)
    {
        if (_mediaStorage == null) return null;
        var character = await _context.Characters.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.OwnerUserId == ownerUserId);
        if (character?.ImageStorageKey == null || character.ImageContentType == null || character.ImageHash == null || character.ImageFetchedAt == null) return null;
        var path = _mediaStorage.ResolvePath(character.ImageStorageKey);
        return File.Exists(path) ? new CharacterImageDescriptor(path, character.ImageContentType, character.ImageHash, character.ImageFetchedAt.Value) : null;
    }

    public async Task<CharacterDto?> CreateAsync(Guid ownerUserId, CreateCharacterRequest request)
    {
        if (request.WarbandId.HasValue && !await _context.Warbands
                .AnyAsync(w => w.Id == request.WarbandId.Value && w.OwnerUserId == ownerUserId))
            return null;

        var character = new Character
        {
            Name = request.Name.Trim(),
            Level = request.Level,
            Class = request.Class.Trim(),
            Race = request.Race?.Trim(),
            Covenant = request.Covenant?.Trim(),
            WarbandId = request.WarbandId,
            OwnerUserId = ownerUserId,
        };
        _context.Characters.Add(character);
        await _context.SaveChangesAsync();
        await _context.Entry(character).Reference(c => c.OwnerUser).LoadAsync();
        await _context.Entry(character).Reference(c => c.Warband).LoadAsync();
        return ToDto(character);
    }

    public async Task<CharacterDto?> UpdateAsync(Guid id, Guid ownerUserId, UpdateCharacterRequest request)
    {
        var character = await _context.Characters
            .Include(c => c.OwnerUser)
            .Include(c => c.Warband)
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == ownerUserId);
        if (character == null) return null;

        if (request.WarbandId.HasValue && !await _context.Warbands
                .AnyAsync(w => w.Id == request.WarbandId.Value && w.OwnerUserId == ownerUserId))
            return null;

        character.Name = request.Name.Trim();
        character.Level = request.Level;
        character.Class = request.Class.Trim();
        character.Race = request.Race?.Trim();
        character.Covenant = request.Covenant?.Trim();
        character.WarbandId = request.WarbandId;
        await _context.SaveChangesAsync();
        await _context.Entry(character).Reference(c => c.OwnerUser).LoadAsync();
        await _context.Entry(character).Reference(c => c.Warband).LoadAsync();
        return ToDto(character);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid ownerUserId)
    {
        var character = await _context.Characters
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == ownerUserId);
        if (character == null) return false;
        _context.Characters.Remove(character);
        await _context.SaveChangesAsync();
        return true;
    }

    private static CharacterDto ToDto(Character c)
    {
        var warband = c.Warband?.OwnerUserId == c.OwnerUserId ? c.Warband : null;
        return new CharacterDto(
            c.Id, c.Name, c.Level, c.Class, c.Race, c.Covenant,
            warband?.Id, warband?.Name, warband?.Color,
            c.OwnerUserId, c.OwnerUser?.UserName,
            c.ImageStorageKey == null ? null : $"/characters/{c.Id}/image", c.ImageSource,
            c.CreatedAt, c.UpdatedAt);
    }
}

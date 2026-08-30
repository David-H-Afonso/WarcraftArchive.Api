using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface ICharacterService
{
    Task<List<CharacterDto>> GetAllAsync(Guid ownerUserId);
    Task<CharacterDto?> GetByIdAsync(Guid id, Guid ownerUserId);
    Task<CharacterImageDescriptor?> GetImageAsync(Guid id, Guid ownerUserId);
    Task<CharacterDto?> CreateAsync(Guid ownerUserId, CreateCharacterRequest request);
    Task<CharacterDto?> UpdateAsync(Guid id, Guid ownerUserId, UpdateCharacterRequest request);
    Task<CharacterMergeResponse?> MergeAsync(Guid ownerUserId, MergeCharactersRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, Guid ownerUserId);
}

public sealed record CharacterImageDescriptor(string Path, string ContentType, string ContentHash, DateTime FetchedAt);

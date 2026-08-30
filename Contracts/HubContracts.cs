namespace WarcraftArchive.Api.Contracts;

public sealed record CreateHubRequest(Guid CharacterId, string HubType, int Level = 1, int ResourceAmount = 0);
public sealed record UpdateHubRequest(int Level, int ResourceAmount);
public sealed record CreateBuildingRequest(string BuildingType, string Name, int Level = 1, bool IsActive = true);
public sealed record CreateHubMissionRequest(string ExternalId, string Name, string Status = "available", DateTime? AvailableAt = null, DateTime? CompletesAt = null);
public sealed record CreateWorkOrderRequest(string OrderType, string Status = "pending", int Quantity = 1, DateTime? CompletesAt = null);
public sealed record CreateChampionRequest(string ExternalId, string Name, int Level = 1, string Status = "active");
public sealed record CreateAdvancementRequest(string ExternalId, string Name, bool IsUnlocked = false);
public sealed record HubBuildingResponse(Guid Id, string BuildingType, string Name, int Level, bool IsActive);
public sealed record HubMissionResponse(Guid Id, string ExternalId, string Name, string Status, DateTime? AvailableAt, DateTime? CompletesAt);
public sealed record HubWorkOrderResponse(Guid Id, string OrderType, string Status, int Quantity, DateTime? CompletesAt);
public sealed record HubChampionResponse(Guid Id, string ExternalId, string Name, int Level, string Status);
public sealed record HubAdvancementResponse(Guid Id, string ExternalId, string Name, bool IsUnlocked);
public sealed record CharacterHubResponse(Guid Id, Guid CharacterId, string CharacterName, string CharacterClass, string HubType, int Level, int ResourceAmount, IReadOnlyList<HubBuildingResponse> Buildings, IReadOnlyList<HubMissionResponse> Missions, IReadOnlyList<HubWorkOrderResponse> WorkOrders, IReadOnlyList<HubChampionResponse> Champions, IReadOnlyList<HubAdvancementResponse> Advancements, IReadOnlyList<string> UsefulActions);

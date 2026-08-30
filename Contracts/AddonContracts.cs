namespace WarcraftArchive.Api.Contracts;

public sealed record AddonImportRequest(string Payload);
public sealed record AddonImportResponse(Guid ImportId, string Status, bool AlreadyImported, string CharacterExternalId, int ObservationCount, DateTime ImportedAt);
public sealed record AddonImportSummaryResponse(Guid Id, string AddonVersion, int GameBuild, string Locale, string CharacterExternalId, int ObservationCount, DateTime ExportedAt, DateTime ImportedAt, string Status);

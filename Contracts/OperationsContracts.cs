namespace WarcraftArchive.Api.Contracts;

public sealed record BackupResponse(string FileName, long ByteLength, DateTime CreatedAt, string Checksum);
public sealed record OperationsMetricsResponse(int Users, int Characters, int Trackings, int ActiveTrackings, int CatalogEntries, int AvailableCatalogEntries, int Mounts, int OwnedMounts, int ReputationTracks, int AddonImports, int PendingSyncRuns, int FailedSyncRuns, DateTime GeneratedAt);

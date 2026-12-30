namespace GenLauncherGO.Features.Updating.S3;

internal sealed record RemoteFileManifestEntry(
    string FileName,
    string Hash,
    ulong Size);

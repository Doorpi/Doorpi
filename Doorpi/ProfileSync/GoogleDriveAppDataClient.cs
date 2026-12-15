using System.IO;
using Google.Apis.Download;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Upload;
using GoogleFile = Google.Apis.Drive.v3.Data.File;

namespace Doorpi.ProfileSync;

public sealed class GoogleDriveAppDataClient : IDisposable
{
    private const string FileFields = "id,name,mimeType,size,modifiedTime,version,md5Checksum";
    private readonly DriveService _drive;

    public GoogleDriveAppDataClient(GoogleOAuthSession session, string applicationName)
    {
        ArgumentNullException.ThrowIfNull(session);
        _drive = new DriveService(new BaseClientService.Initializer
        {
            HttpClientInitializer = session.Credential,
            ApplicationName = string.IsNullOrWhiteSpace(applicationName) ? "Doorpi" : applicationName
        });
    }

    public async Task<IReadOnlyList<RemoteAppDataFile>> FindAllFilesAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var request = _drive.Files.List();
        request.Spaces = "appDataFolder";
        request.Q = $"name = '{EscapeQueryValue(name)}' and trashed = false";
        request.Fields = $"nextPageToken,files({FileFields})";
        request.PageSize = 50;
        var files = new List<GoogleFile>();
        do
        {
            var response = await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            if (response.Files != null) files.AddRange(response.Files);
            request.PageToken = response.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));

        return files
            .OrderByDescending(file => file.ModifiedTimeDateTimeOffset)
            .ThenByDescending(file => file.Version)
            .ThenByDescending(file => file.Id, StringComparer.Ordinal)
            .Select(ToRemoteFile)
            .ToList();
    }

    public async Task<RemoteAppDataFile?> FindFileAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RemoteAppDataFile> files = await FindAllFilesAsync(name, cancellationToken).ConfigureAwait(false);
        return files.FirstOrDefault();
    }

    internal async Task<Dictionary<string, RemoteAppDataFile>> FindFilesAsync(
        IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        var request = _drive.Files.List();
        request.Spaces = "appDataFolder";
        request.Q = "(" + string.Join(" or ", names.Select(name => $"name = '{EscapeQueryValue(name)}'")) + ") and trashed = false";
        request.Fields = $"nextPageToken,files({FileFields})";
        request.OrderBy = "modifiedTime desc";
        request.PageSize = 100;
        var files = new List<GoogleFile>();
        do
        {
            var page = await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            if (page.Files != null) files.AddRange(page.Files);
            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));
        return files.OrderByDescending(file => file.ModifiedTimeDateTimeOffset).ThenByDescending(file => file.Version)
            .Select(ToRemoteFile).GroupBy(file => file.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    }

    public async Task<RemoteFileContent?> DownloadFileAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        RemoteAppDataFile? file = await FindFileAsync(name, cancellationToken).ConfigureAwait(false);
        return file == null ? null : await DownloadFileAsync(file, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RemoteFileContent> DownloadFileAsync(
        RemoteAppDataFile file,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        using var stream = new MemoryStream();
        IDownloadProgress progress = await _drive.Files.Get(file.Id)
            .DownloadAsync(stream, cancellationToken).ConfigureAwait(false);
        if (progress.Status != DownloadStatus.Completed)
            throw progress.Exception ?? new IOException($"Falha ao baixar '{file.Name}' do Google Drive.");
        return new RemoteFileContent { File = file, Content = stream.ToArray() };
    }

    public async Task<RemoteAppDataFile> UploadFileAsync(
        string name,
        string mimeType,
        ReadOnlyMemory<byte> content,
        string? expectedRevision = null,
        CancellationToken cancellationToken = default,
        bool requireMissing = false)
    {
        IReadOnlyList<RemoteAppDataFile> matches = await FindAllFilesAsync(name, cancellationToken).ConfigureAwait(false);
        RemoteAppDataFile? existing = matches.FirstOrDefault();
        if (requireMissing && matches.Count > 0)
        {
            throw new RemoteFileChangedException(
                $"O arquivo remoto '{name}' foi criado por outra máquina antes da gravação.");
        }
        if (!string.IsNullOrWhiteSpace(expectedRevision) &&
            !string.Equals(existing?.Revision, expectedRevision, StringComparison.Ordinal))
        {
            throw new RemoteFileChangedException(
                $"O arquivo remoto '{name}' mudou antes da gravação.");
        }

        await using var stream = new MemoryStream(content.ToArray(), writable: false);
        GoogleFile response;
        if (existing == null)
        {
            var metadata = new GoogleFile
            {
                Name = name,
                MimeType = mimeType,
                Parents = new[] { "appDataFolder" }
            };
            var upload = _drive.Files.Create(metadata, stream, mimeType);
            upload.Fields = FileFields;
            IUploadProgress progress = await upload.UploadAsync(cancellationToken).ConfigureAwait(false);
            EnsureUploadCompleted(progress, name);
            response = upload.ResponseBody;
        }
        else
        {
            var metadata = new GoogleFile { Name = name, MimeType = mimeType };
            var upload = _drive.Files.Update(metadata, existing.Id, stream, mimeType);
            upload.Fields = FileFields;
            IUploadProgress progress = await upload.UploadAsync(cancellationToken).ConfigureAwait(false);
            EnsureUploadCompleted(progress, name);
            response = upload.ResponseBody;
        }

        return ToRemoteFile(response ?? throw new IOException($"O Google Drive não confirmou o upload de '{name}'."));
    }

    public async Task DeleteFileAsync(string name, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RemoteAppDataFile> files = await FindAllFilesAsync(name, cancellationToken).ConfigureAwait(false);
        foreach (RemoteAppDataFile file in files)
            await DeleteFileByIdAsync(file.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteFileByIdAsync(string fileId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileId)) return;
        try
        {
            await _drive.Files.Delete(fileId).ExecuteAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Google.GoogleApiException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound)
        {
        }
    }

    public void Dispose() => _drive.Dispose();

    private static RemoteAppDataFile ToRemoteFile(GoogleFile file)
        => new()
        {
            Id = file.Id ?? "",
            Name = file.Name ?? "",
            MimeType = file.MimeType ?? "",
            Revision = file.Version?.ToString() ?? "",
            ContentHash = file.Md5Checksum ?? "",
            ModifiedAtUtc = file.ModifiedTimeDateTimeOffset?.ToUniversalTime()
        };

    private static void EnsureUploadCompleted(IUploadProgress progress, string name)
    {
        if (progress.Status != UploadStatus.Completed)
            throw progress.Exception ?? new IOException($"Falha ao enviar '{name}' ao Google Drive.");
    }

    private static string EscapeQueryValue(string value)
        => (value ?? "").Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("'", "\\'", StringComparison.Ordinal);
}

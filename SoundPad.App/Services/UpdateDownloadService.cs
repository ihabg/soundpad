using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SoundPad.App.Services;

public static class UpdateDownloadService
{
    private static readonly HttpClient _http;

    static UpdateDownloadService()
    {
        _http = new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("SoundPad/1.2");
    }

    // Downloads the installer and returns its path only if it matches the SHA256
    // published with the release. A file that does not match is deleted.
    public static Task<string> DownloadAsync(
        string url,
        string? checksumUrl,
        string fileName,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct)
        => DownloadAsync(_http, Path.Combine(Path.GetTempPath(), "SoundPad", "Updates"),
            url, checksumUrl, fileName, progress, ct);

    internal static async Task<string> DownloadAsync(
        HttpClient http,
        string directory,
        string url,
        string? checksumUrl,
        string fileName,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(checksumUrl))
            throw new InvalidDataException("This release has no SHA256 checksum, so the installer cannot be verified.");

        Directory.CreateDirectory(directory);

        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(safeName))
            safeName = "SoundPad-Setup.exe";
        var localPath   = Path.Combine(directory, safeName);
        var partialPath = localPath + ".partial";

        string expected = ParseChecksum(await http.GetStringAsync(checksumUrl, ct).ConfigureAwait(false), safeName);

        try
        {
            string actual = await DownloadFileAsync(http, url, partialPath, progress, ct).ConfigureAwait(false);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(
                    "The downloaded installer does not match its published SHA256 checksum. It was deleted and not run.");
            File.Move(partialPath, localPath, overwrite: true);
        }
        catch
        {
            try { File.Delete(partialPath); } catch { }
            throw;
        }

        return localPath;
    }

    // Accepts "HASH  filename", the format of the .sha256 files in each release.
    internal static string ParseChecksum(string text, string fileName)
    {
        var parts = text.Trim('\uFEFF', ' ', '\r', '\n', '\t')
            .Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool valid = parts.Length > 0 && parts[0].Length == 64 && parts[0].All(Uri.IsHexDigit)
            && (parts.Length == 1 || string.Equals(parts[1].TrimStart('*'), fileName, StringComparison.OrdinalIgnoreCase));
        return valid ? parts[0]
            : throw new InvalidDataException("The SHA256 checksum published with this release is not valid.");
    }

    // Hashes while writing, so the file does not have to be read a second time.
    private static async Task<string> DownloadFileAsync(HttpClient http, string url, string path,
        IProgress<(long Downloaded, long Total)>? progress, CancellationToken ct)
    {
        using var response = await http
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        long total = response.Content.Headers.ContentLength ?? -1L;

        await using var stream = await response.Content
            .ReadAsStreamAsync(ct)
            .ConfigureAwait(false);

        await using var file = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            useAsync: true);

        using var hash  = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var  buffer     = new byte[81920];
        long downloaded = 0;
        int  read;

        while ((read = await stream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            downloaded += read;
            progress?.Report((downloaded, total));
        }

        await file.FlushAsync(ct).ConfigureAwait(false);
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}

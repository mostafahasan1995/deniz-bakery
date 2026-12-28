using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace Gym.Updates;

/// <summary>
/// Downloads releases into the packages folder and hands out only what was checked. Used by the server (from GitHub or a
/// second address) and by the stations (from the server), both while the gym works: downloads and checks keep a pace. Its
/// messages never name the address.
/// </summary>
public sealed class PackageStore(HttpClient http, ProductInfo product, UpdateFolders folders, Action<string> log)
{
    /// <summary>A server that sends nothing for this long is treated as a cut line.</summary>
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Tries per file and address before the next address (the download goes on where it stopped).</summary>
    public int Tries { get; init; } = 3;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// What the switch at this address says now. No file (404) is a "no"; a broken one is <see cref="UpdateErrors.BadSwitch"/>;
    /// an address that cannot be reached (no line, too slow, a server error) stays a connection problem.
    /// </summary>
    public async Task<bool> IsDownloadAllowedAsync(Uri address, CancellationToken cancellationToken)
    {
        // The number in the address: nothing on the way may answer with an old copy.
        var file = new Uri(address, $"{DownloadSwitch.FileName}?{DateTime.UtcNow.Ticks}");
        try
        {
            var content = await GetSmallAsync(file, DownloadSwitch.MaxBytes, cancellationToken);
            ReadOnlySpan<byte> mark = [0xEF, 0xBB, 0xBF]; // Notepad can put it in front
            var text = content.AsSpan();
            var state = JsonSerializer.Deserialize(text.StartsWith(mark) ? text[mark.Length..] : text, UpdateJson.Default.DownloadSwitch);
            return state?.Download ?? throw new JsonException("\"download\" is not in it.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            log($"There is no {DownloadSwitch.FileName}: that counts as off.");
            return false;
        }
        catch (Exception ex) when (ex is JsonException or UpdateException || (ex is HttpRequestException { StatusCode: { } status } && IsAnswer(status)))
        {
            throw new UpdateException(UpdateErrors.BadSwitch, $"{DownloadSwitch.FileName} cannot be read: {Describe(ex)}", ex);
        }
    }

    /// <summary>The signed list at this address, checked.</summary>
    public async Task<VerifiedManifest> GetManifestAsync(Uri address, CancellationToken cancellationToken)
    {
        var content = await GetSmallAsync(new Uri(address, UpdateManifest.FileName), UpdateManifest.MaxBytes, cancellationToken);
        var signature = await GetSmallAsync(new Uri(address, UpdateManifest.SignatureFileName), 4096, cancellationToken);
        return VerifiedManifest.Verify(content, System.Text.Encoding.ASCII.GetString(signature), product);
    }

    /// <summary>How much of this setup is on the disk already: all of it, the first part of a download that was cut, or nothing.</summary>
    public long Received(VerifiedManifest manifest, SetupRole role)
    {
        var file = manifest.File(role);
        var target = new FileInfo(Path.Combine(folders.Package(manifest.Version), file.Name));
        var found = target.Exists ? target : new FileInfo(target.FullName + ".part");
        return found.Exists ? Math.Min(found.Length, file.Size) : 0;
    }

    /// <summary>Downloads one setup of the release (or finishes a download that was cut) and checks it.</summary>
    /// <param name="received">Gets the bytes of this setup that are here, at the start and after every piece; never called when nothing has to be downloaded.</param>
    public async Task DownloadAsync(
        Uri address, VerifiedManifest manifest, SetupRole role, CancellationToken cancellationToken, Action<long>? received = null)
    {
        var file = manifest.File(role);
        var folder = folders.Package(manifest.Version);
        var target = Path.Combine(folder, file.Name);
        if (File.Exists(target) && await MatchesAsync(target, file, cancellationToken))
        {
            SaveManifest(manifest);
            return;
        }

        Directory.CreateDirectory(folder);
        var part = target + ".part";
        var goingOn = File.Exists(part);
        while (true)
        {
            await ReceiveWithRetriesAsync(new Uri(address, file.Name), part, file, received, cancellationToken);
            if (await MatchesAsync(part, file, cancellationToken))
            {
                break;
            }

            File.Delete(part);
            if (!goingOn)
            {
                throw new UpdateException(UpdateErrors.BadFile, $"{file.Name} is not the file in the signed list.");
            }

            // The first part came from an earlier try (maybe another address): once more, from the start.
            log($"{file.Name} is not the file in the signed list; downloading it again from the start.");
            goingOn = false;
        }

        File.Move(part, target, overwrite: true);
        SaveManifest(manifest);
        log($"{file.Name} downloaded and checked.");
    }

    /// <summary>
    /// A downloaded release: its signature is checked again, and the setup is there with the right size. (The process that
    /// runs a setup checks its SHA-256 again.) Null when it is not complete.
    /// </summary>
    public VerifiedManifest? Find(ReleaseVersion version, SetupRole role)
    {
        try
        {
            var folder = folders.Package(version);
            var file = Path.Combine(folder, UpdateManifest.FileName);
            if (!File.Exists(file))
            {
                return null;
            }

            var manifest = VerifiedManifest.Verify(
                File.ReadAllBytes(file), File.ReadAllText(Path.Combine(folder, UpdateManifest.SignatureFileName)), product);
            var setup = new FileInfo(Path.Combine(folder, manifest.File(role).Name));
            return manifest.Version == version && setup.Exists && setup.Length == manifest.File(role).Size ? manifest : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateException)
        {
            log($"The downloaded release {version} is not usable: {ex.Message}");
            return null;
        }
    }

    /// <summary>The newest complete release above the installed version.</summary>
    public VerifiedManifest? FindNewer(ReleaseVersion installed, params SetupRole[] roles) =>
        Versions().Where(version => version > installed).OrderByDescending(version => version)
            .Where(version => roles.All(role => Find(version, role) is not null))
            .Select(version => Find(version, roles[0]))
            .FirstOrDefault();

    /// <summary>Deletes the releases older than this one, but not <paramref name="keep"/>.</summary>
    public void DeleteOlderThan(ReleaseVersion version, ReleaseVersion? keep = null)
    {
        foreach (var old in Versions().Where(found => found < version && found != keep))
        {
            try
            {
                Directory.Delete(folders.Package(old), recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log($"The old release {old} could not be deleted: {ex.Message}");
            }
        }
    }

    private static async Task<bool> MatchesAsync(string path, ManifestFile file, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, useAsync: true);
        if (stream.Length != file.Size)
        {
            return false;
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var pace = new TransferPace(TransferPace.MaxCheck, shareLine: false);
        var started = Stopwatch.GetTimestamp();
        var buffer = new byte[1 << 20];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await Task.Delay(pace.WaitAfter(read, Stopwatch.GetElapsedTime(started)), cancellationToken);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset()) == file.Sha256;
    }

    private List<ReleaseVersion> Versions()
    {
        var versions = new List<ReleaseVersion>();
        if (Directory.Exists(folders.Packages))
        {
            foreach (var folder in Directory.EnumerateDirectories(folders.Packages))
            {
                if (ReleaseVersion.TryParse(Path.GetFileName(folder), out var version))
                {
                    versions.Add(version);
                }
            }
        }

        return versions;
    }

    private void SaveManifest(VerifiedManifest manifest)
    {
        var folder = folders.Package(manifest.Version);
        File.WriteAllText(Path.Combine(folder, UpdateManifest.SignatureFileName), manifest.Signature);
        File.WriteAllBytes(Path.Combine(folder, UpdateManifest.FileName), manifest.Content);
    }

    private async Task ReceiveWithRetriesAsync(Uri address, string part, ManifestFile file, Action<long>? received, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ReceiveAsync(address, part, file, received, cancellationToken);
                return;
            }
            catch (Exception ex) when (attempt < Tries && IsConnectionProblem(ex, cancellationToken))
            {
                log($"Download of {file.Name} was cut ({Describe(ex)}); going on in a moment.");
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    private async Task ReceiveAsync(Uri address, string part, ManifestFile file, Action<long>? received, CancellationToken cancellationToken)
    {
        var have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > file.Size)
        {
            File.Delete(part);
            have = 0;
        }

        if (have == file.Size)
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (have > 0)
        {
            request.Headers.Range = new RangeHeaderValue(have, null);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            File.Delete(part);
            throw new IOException("The address cannot go on with the download; it starts again.");
        }

        response.EnsureSuccessStatusCode();

        // 206 from the right place: go on. Anything else is the whole file again.
        var resumed = response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == have;
        if (response.StatusCode == HttpStatusCode.PartialContent && !resumed)
        {
            File.Delete(part);
            throw new IOException("The address answered with another part of the file; it starts again.");
        }

        if (have > 0)
        {
            log(resumed ? $"Going on with {file.Name} at {have:N0} of {file.Size:N0} bytes." : $"{file.Name} starts again.");
        }

        await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using var target = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16, useAsync: true);
        var total = resumed ? have : 0;
        received?.Invoke(total);
        var buffer = new byte[1 << 16];
        var pace = new TransferPace(TransferPace.MaxDownload, shareLine: true);
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            timeout.CancelAfter(ReadTimeout);
            var read = await source.ReadAsync(buffer, timeout.Token);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > file.Size)
            {
                throw new UpdateException(UpdateErrors.BadFile, $"{file.Name} is larger than the signed list says.");
            }

            await target.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
            received?.Invoke(total);
            await Task.Delay(pace.WaitAfter(read, Stopwatch.GetElapsedTime(started)), cancellationToken);
        }

        if (total < file.Size)
        {
            throw new IOException($"The line was cut after {total:N0} of {file.Size:N0} bytes.");
        }
    }

    private async Task<byte[]> GetSmallAsync(Uri address, int maxBytes, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        var buffer = new byte[maxBytes + 1];
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, timeout.Token);
        return read <= maxBytes
            ? buffer[..read]
            : throw new UpdateException(UpdateErrors.BadManifest, "The file is too large to be an update list.");
    }

    /// <summary>The address itself said no, unlike a server in trouble or something on the way to it (a proxy, a slow line).</summary>
    private static bool IsAnswer(HttpStatusCode status) => (int)status < 500
        && status is not (HttpStatusCode.ProxyAuthenticationRequired or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);

    /// <summary>What went wrong, for the log. The message of a failed request can have the address in it, so it is not used.</summary>
    public static string Describe(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        HttpRequestException { InnerException: SocketException socket } => $"no connection, {socket.SocketErrorCode}",
        HttpRequestException http => $"no connection, {http.HttpRequestError}",
        OperationCanceledException => "no answer in time",
        _ => ex.Message,
    };

    /// <summary>A problem of the line or the address, not of the content; not our own stop.</summary>
    public static bool IsConnectionProblem(Exception ex, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested && ex is (HttpRequestException or IOException or OperationCanceledException);
}

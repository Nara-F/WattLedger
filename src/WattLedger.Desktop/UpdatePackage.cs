using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace WattLedger.Desktop;

internal sealed record UpdatePackage(Version Version, string Name, long Size, string Digest)
{
    internal const string Repository = "Nara-F/WattLedger";
    private const long MaxSize = 256 * 1024 * 1024;

    internal static UpdatePackage FromRelease(JsonElement release, Version version, string name)
    {
        var matches = release.GetProperty("assets").EnumerateArray()
            .Where(asset => asset.GetProperty("name").GetString() == name).ToArray();
        if (matches.Length != 1) throw new JsonException();
        var asset = matches[0];
        var digest = asset.GetProperty("digest").GetString();
        if (asset.GetProperty("state").GetString() != "uploaded" ||
            !asset.GetProperty("size").TryGetInt64(out var size) || size is <= 0 or > MaxSize ||
            digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit)) throw new JsonException();
        return new(version, name, size, digest[7..]);
    }

    // Derive the URL from our own asset names and validated version, never from release text.
    internal async Task DownloadAsync(HttpClient http, Stream output, Action<int> progress, CancellationToken token)
    {
        var uri = new Uri($"https://github.com/{Repository}/releases/download/v{Version}/{Name}");
        for (var hop = 0; hop <= 3; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd($"WattLedger/{UpdateCheck.Current}");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently
                or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (response.Headers.Location is not { IsAbsoluteUri: true } next || next.Scheme != "https"
                    || !next.IsDefaultPort || next.UserInfo.Length > 0
                    || next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException();
                uri = next;
                continue;
            }

            if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException();
            if (response.Content.Headers.ContentLength is long length && length != Size)
                throw new InvalidDataException();
            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long total = 0;
            int previous = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                total += count;
                if (total > Size) throw new InvalidDataException();
                hash.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                var percent = (int)(total * 100 / Size);
                if (percent > previous) progress(previous = percent);
            }
            if (total != Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            return;
        }
        throw new InvalidDataException();
    }
}

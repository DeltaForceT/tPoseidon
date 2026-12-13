using System.Net;
using System.Net.Sockets;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Hosting;

namespace tPoseidon.Launcher;

public sealed record ChannelManifest(LauncherManifest Manifest, byte[] Json, byte[]? Signature);

public interface IUpdateSource
{
    Task<ChannelManifest?> GetManifestAsync(Uri manifestUrl, Uri signatureUrl, CancellationToken ct);

    Task<byte[]?> GetImageAsync(Uri url, CancellationToken ct);

    Task DownloadAsync(Uri url, Stream target, long offset, long maxBytes, IProgress<long>? received, CancellationToken ct);
}

public sealed class HttpUpdateSource : IUpdateSource
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
    private const int BufferBytes = 81920;

    private readonly HttpClient _http;

    public HttpUpdateSource(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
    }

    public static HttpUpdateSource Create() => new(new HttpClient { Timeout = Timeout.InfiniteTimeSpan });

    public async Task<ChannelManifest?> GetManifestAsync(Uri manifestUrl, Uri signatureUrl, CancellationToken ct)
    {
        var bytes = await ReadSmallAsync(manifestUrl, LauncherManifest.MaxManifestBytes, ct).ConfigureAwait(false);
        if (bytes is null)
        {
            return null;
        }

        var signature = await ReadSmallAsync(signatureUrl, ManifestSignature.MaxSignatureBytes, ct).ConfigureAwait(false);
        try
        {
            return new ChannelManifest(LauncherManifest.Parse(bytes), bytes, signature);
        }
        catch (InvalidDataException ex)
        {
            throw new PlayFailure(PlayFailureReason.UpdateFailed, Loc.F(LauncherStr.LauncherUpdateSourceTheServerSUpdateInformation, ex.Message), Loc.T(LauncherStr.LauncherLauncherSelfUpdateTellTheServerOwner), ex);
        }
    }

    public Task<byte[]?> GetImageAsync(Uri url, CancellationToken ct) =>
        ReadSmallAsync(url, LauncherManifest.MaxBannerBytes, ct);

    public async Task DownloadAsync(Uri url, Stream target, long offset, long maxBytes, IProgress<long>? received, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (offset > 0)
        {
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, null);
        }

        using var response = await SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            target.SetLength(0);
            target.Position = 0;
            throw new PlayFailure(PlayFailureReason.ServerUnreachable, Loc.T(LauncherStr.LauncherUpdateSourceTheServerCouldNotContinue));
        }

        Check(response, url);
        if (response.StatusCode == HttpStatusCode.OK && offset > 0)
        {
            target.SetLength(0);
            target.Position = 0;
            offset = 0;
        }

        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[BufferBytes];
        var total = offset;
        while (true)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(StallTimeout);
            int read;
            try
            {
                read = await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new PlayFailure(PlayFailureReason.ServerUnreachable, Loc.F(LauncherStr.LauncherUpdateSourceTheDownloadFromStalled, url.Authority));
            }
            catch (IOException ex)
            {
                throw new PlayFailure(PlayFailureReason.ServerUnreachable, Loc.F(LauncherStr.LauncherUpdateSourceTheDownloadFromWasInterrupted, url.Authority, ex.Message), null, ex);
            }

            if (read == 0)
            {
                return;
            }

            total += read;
            if (total > maxBytes)
            {
                throw new PlayFailure(PlayFailureReason.UpdateFailed, Loc.F(LauncherStr.LauncherUpdateSourceIsBiggerThanTheManifest, url.AbsolutePath));
            }

            await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            received?.Report(read);
        }
    }

    private async Task<byte[]?> ReadSmallAsync(Uri url, long limit, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            Check(response, url);
            if (response.Content.Headers.ContentLength > limit)
            {
                throw new PlayFailure(PlayFailureReason.UpdateFailed, Loc.F(LauncherStr.LauncherUpdateSourceIsBiggerThanTheAllowed, url.AbsolutePath, limit));
            }

            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var memory = new MemoryStream();
            var buffer = new byte[BufferBytes];
            int read;
            while ((read = await body.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (memory.Length + read > limit)
                {
                    throw new PlayFailure(PlayFailureReason.UpdateFailed, Loc.F(LauncherStr.LauncherUpdateSourceIsBiggerThanTheAllowed, url.AbsolutePath, limit));
                }

                memory.Write(buffer, 0, read);
            }

            return memory.ToArray();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PlayFailure(PlayFailureReason.ServerUnreachable, Loc.F(LauncherStr.LauncherUpdateSourceTheServerAtDidNot, url.Authority), Loc.T(LauncherStr.LauncherUpdateSourceCheckTheAddressYourInternet), null);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!;
        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
        {
            throw new PlayFailure(PlayFailureReason.WebPortClosed, Loc.F(LauncherStr.LauncherUpdateSourceTheServerSWebPort, url.Authority), PlayFailure.WebPortClosedHint, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new PlayFailure(PlayFailureReason.ServerUnreachable, Loc.F(LauncherStr.LauncherUpdateSourceTheServerAtCouldNot, url.Authority, ex.Message), Loc.T(LauncherStr.LauncherUpdateSourceCheckTheAddressYourInternet), ex);
        }
    }

    private static void Check(HttpResponseMessage response, Uri url)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        throw response.StatusCode == HttpStatusCode.TooManyRequests
            ? new PlayFailure(PlayFailureReason.ServerBusy, Loc.F(LauncherStr.LauncherUpdateSourceIsLimitingYourRequests, url.Authority))
            : new PlayFailure(PlayFailureReason.ServerRefused, Loc.F(LauncherStr.LauncherUpdateSourceTheServerRefused, url.AbsolutePath, (int)response.StatusCode));
    }
}

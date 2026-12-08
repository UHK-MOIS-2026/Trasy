using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Places;

public sealed record PlaceSearchResult(string Name, double Lat, double Lon);

public interface IGeocodingProvider
{
    Task<IReadOnlyList<PlaceSearchResult>> SearchAsync(string? query, CancellationToken ct);
}

public sealed class NominatimOptions
{
    public const string Section = "Geocoding:Nominatim";
    public string BaseUrl { get; set; } = "https://nominatim.openstreetmap.org";
    public string UserAgent { get; set; } = "Trasy-UHK-RoutePlanner/1.0";
}

/// <summary>
/// One instance per API process: explicit user searches only, cached and serialized at ≤1 request/s.
/// Multiple API replicas must use a shared limiter or a different provider before deployment.
/// </summary>
public sealed class NominatimGeocodingProvider(IHttpClientFactory clients, IOptions<NominatimOptions> options)
    : IGeocodingProvider, IDisposable
{
    public const string ClientName = "Nominatim";
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 256 });
    private long? lastRequest;

    public async Task<IReadOnlyList<PlaceSearchResult>> SearchAsync(string? query, CancellationToken ct)
    {
        query = query?.Trim();
        if (query is null || query.Length is < 3 or > 200 || query.Any(char.IsControl))
            ValidationErrors.Throw("q", "Zadejte místo nebo adresu o délce 3 až 200 znaků.");
        var key = query!.ToUpperInvariant();
        if (cache.TryGetValue<IReadOnlyList<PlaceSearchResult>>(key, out var cached)) return cached!;

        // Reject excess concurrent searches instead of building an unbounded provider queue.
        if (!await gate.WaitAsync(0, ct))
            throw new ExternalServiceException("Vyhledávání míst je právě vytížené. Zkuste to za okamžik.", isTransient: true);
        try
        {
            if (cache.TryGetValue<IReadOnlyList<PlaceSearchResult>>(key, out cached)) return cached!;
            if (lastRequest is { } previous)
            {
                TimeSpan remaining;
                while ((remaining = TimeSpan.FromSeconds(1) - Stopwatch.GetElapsedTime(previous)) > TimeSpan.Zero)
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1, Math.Ceiling(remaining.TotalMilliseconds))), ct);
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"{options.Value.BaseUrl.TrimEnd('/')}/search?format=jsonv2&limit=5&accept-language=cs&q={Uri.EscapeDataString(query)}");
            request.Headers.UserAgent.ParseAdd(options.Value.UserAgent);
            request.Headers.Accept.ParseAdd("application/json");
            lastRequest = Stopwatch.GetTimestamp();
            using var response = await clients.CreateClient(ClientName).SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
                throw new ExternalServiceException("Služba vyhledávání míst není dostupná. Zkuste to později.",
                    isTransient: response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout
                        || (int)response.StatusCode >= 500);

            var rows = await response.Content.ReadFromJsonAsync<NominatimResult[]>(cancellationToken: timeout.Token);
            if (rows is null || rows.Length > 5) throw InvalidResponse();
            var results = new List<PlaceSearchResult>();
            foreach (var row in rows)
            {
                if (row is null || string.IsNullOrWhiteSpace(row.DisplayName) || row.DisplayName.Length > 2000
                    || !double.TryParse(row.Lat, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
                    || !double.TryParse(row.Lon, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
                    || !Geo.IsValidLatLon(lat, lon)) throw InvalidResponse();
                results.Add(new(row.DisplayName, lat, lon));
            }
            cache.Set(key, (IReadOnlyList<PlaceSearchResult>)results, new MemoryCacheEntryOptions
            {
                Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
            });
            return results;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ExternalServiceException("Vyhledávání místa trvalo příliš dlouho. Zkuste to později.", isTransient: true);
        }
        catch (HttpRequestException)
        {
            throw new ExternalServiceException("Služba vyhledávání míst není dosažitelná. Zkuste to později.", isTransient: true);
        }
        catch (JsonException) { throw InvalidResponse(); }
        finally { gate.Release(); }
    }

    private static ExternalServiceException InvalidResponse() => new("Služba vyhledávání míst vrátila neplatnou odpověď.");
    private sealed record NominatimResult(
        [property: JsonPropertyName("display_name")] string? DisplayName, string? Lat, string? Lon);

    public void Dispose()
    {
        cache.Dispose();
        gate.Dispose();
    }
}

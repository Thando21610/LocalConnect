using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LocalConnect.Application.Common;

namespace LocalConnect.Infrastructure.Places;

public sealed class GooglePlacesOptions
{
    public string? ApiKey { get; set; }
    public bool Enabled { get; set; }
    public int MaxResults { get; set; } = 10;
    public double DefaultRadiusMeters { get; set; } = 25000;
}

public sealed record ExternalPlaceDto(
    string Provider,
    string PlaceId,
    string Name,
    string Address,
    double? Latitude,
    double? Longitude,
    string? PrimaryType,
    double? Rating,
    int? UserRatingCount,
    string? GoogleMapsUri,
    bool IsClaimed = false,
    string? Attribution = "Google Maps");

public sealed record ExternalPlaceSearchRequest(
    string Query,
    double? Latitude,
    double? Longitude,
    double? RadiusMeters,
    int? Limit,
    string? LanguageCode = "en");

public sealed record ExternalPlaceSearchResponse(
    string Provider,
    bool Configured,
    IReadOnlyList<ExternalPlaceDto> Places,
    string? Message);

public sealed class GooglePlacesService(
    HttpClient http,
    GooglePlacesOptions options,
    ILogger<GooglePlacesService> logger)
{
    public async Task<ExternalPlaceSearchResponse> SearchAsync(ExternalPlaceSearchRequest request, CancellationToken ct)
    {
        new Validator()
            .Text(request.Query, "query", 2, 160)
            .Check((request.Latitude is null) == (request.Longitude is null), "location", "Provide both latitude and longitude.")
            .Check(request.Latitude is null || request.Latitude is >= -90 and <= 90, "latitude", "Latitude is invalid.")
            .Check(request.Longitude is null || request.Longitude is >= -180 and <= 180, "longitude", "Longitude is invalid.")
            .Check(request.RadiusMeters is null or >= 100 and <= 50000, "radiusMeters", "Radius must be between 100 and 50,000 metres.")
            .ThrowIfInvalid();

        if (!options.Enabled || string.IsNullOrWhiteSpace(options.ApiKey))
            return new("Google Places", false, [], "External discovery is not configured yet. LocalConnect verified listings remain available.");

        var body = new Dictionary<string, object?>
        {
            ["textQuery"] = request.Query.Trim(),
            ["pageSize"] = Math.Clamp(request.Limit ?? options.MaxResults, 1, 20),
            ["languageCode"] = string.IsNullOrWhiteSpace(request.LanguageCode) ? "en" : request.LanguageCode,
            ["regionCode"] = "ZA"
        };
        if (request.Latitude is double lat && request.Longitude is double lng)
        {
            body["locationBias"] = new
            {
                circle = new
                {
                    center = new { latitude = lat, longitude = lng },
                    radius = Math.Clamp(request.RadiusMeters ?? options.DefaultRadiusMeters, 100, 50000)
                }
            };
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText")
        {
            Content = JsonContent.Create(body)
        };
        message.Headers.TryAddWithoutValidation("X-Goog-Api-Key", options.ApiKey);
        message.Headers.TryAddWithoutValidation("X-Goog-FieldMask",
            "places.id,places.displayName,places.formattedAddress,places.location,places.primaryType,places.rating,places.userRatingCount,places.googleMapsUri,places.attributions");
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Google Places returned HTTP {StatusCode}.", (int)response.StatusCode);
            if ((int)response.StatusCode >= 500)
                throw AppException.Unavailable("External business discovery is temporarily unavailable.");
            throw AppException.Unavailable("External business discovery could not complete. Check the Google Places API configuration.");
        }

        var result = await response.Content.ReadFromJsonAsync<PlacesResponse>(cancellationToken: ct) ?? new();
        var places = (result.Places ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p.Id) && !string.IsNullOrWhiteSpace(p.DisplayName?.Text))
            .Select(p => new ExternalPlaceDto(
                "Google Places",
                p.Id!,
                p.DisplayName!.Text!,
                p.FormattedAddress ?? string.Empty,
                p.Location?.Latitude,
                p.Location?.Longitude,
                p.PrimaryType,
                p.Rating,
                p.UserRatingCount,
                p.GoogleMapsUri,
                false,
                p.Attributions?.FirstOrDefault()?.Provider ?? "Google Maps"))
            .ToList();
        return new("Google Places", true, places, places.Count == 0 ? "No external businesses matched. Try a broader search or another area." : null);
    }

    private sealed class PlacesResponse { public List<Place>? Places { get; set; } }
    private sealed class Place
    {
        public string? Id { get; set; }
        public DisplayName? DisplayName { get; set; }
        public string? FormattedAddress { get; set; }
        public PlaceLocation? Location { get; set; }
        public string? PrimaryType { get; set; }
        public double? Rating { get; set; }
        public int? UserRatingCount { get; set; }
        public string? GoogleMapsUri { get; set; }
        public List<Attribution>? Attributions { get; set; }
    }
    private sealed class DisplayName { public string? Text { get; set; } }
    private sealed class PlaceLocation { public double? Latitude { get; set; } public double? Longitude { get; set; } }
    private sealed class Attribution { public string? Provider { get; set; } public string? ProviderUri { get; set; } }
}

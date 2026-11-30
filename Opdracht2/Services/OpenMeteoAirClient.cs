using System.Globalization;
using System.Net.Http.Json;
using AirPulse_API.Data;
using AirPulse_API.Models;
using AirPulse.Shared;
using Microsoft.EntityFrameworkCore;

namespace AirPulse_API.Services;

public class OpenMeteoAirClient : IAirQualityService
{
    private readonly HttpClient _httpClient;
    private readonly AirPulseDbContext _dbContext;
    private readonly ILogger<OpenMeteoAirClient> _logger;

    public OpenMeteoAirClient(HttpClient httpClient, AirPulseDbContext dbContext, ILogger<OpenMeteoAirClient> logger)
    {
        _httpClient = httpClient;
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task SyncCityDataAsync(CityLocation city, CancellationToken cancellationToken = default)
    {
        // Gebruik InvariantCulture zodat decimalen altijd met een punt (52.37) worden geformatteerd
        var lat = city.Latitude.ToString(CultureInfo.InvariantCulture);
        var lon = city.Longitude.ToString(CultureInfo.InvariantCulture);

        var url = $"https://air-quality-api.open-meteo.com/v1/air-quality?latitude={lat}&longitude={lon}&hourly=european_aqi,pm2_5,pm10,nitrogen_dioxide&past_days=7&forecast_days=4&timezone=Europe%2FAmsterdam";

        var response = await _httpClient.GetFromJsonAsync<OpenMeteoResponse>(url, cancellationToken);

        if (response?.Hourly == null)
        {
            _logger.LogWarning("Geen data ontvangen van Open-Meteo voor {City}", city.Name);
            return;
        }

    var now = DateTime.UtcNow;
    var amsterdamZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
    var amsterdamNow = TimeZoneInfo.ConvertTimeFromUtc(now, amsterdamZone);

    // 1. Verzamel eerst alle geldige tijdstempels uit de API-response
    var parsedEntries = new List<(int Index, DateTime Timestamp, bool IsForecast)>();
    for (int i = 0; i < response.Hourly.Time.Count; i++)
    {
        if (DateTime.TryParse(response.Hourly.Time[i], out var timestamp))
        {
            parsedEntries.Add((i, timestamp, timestamp > amsterdamNow));
        }
    }

    if (parsedEntries.Count == 0)
        return;

    var minTimestamp = parsedEntries.Min(e => e.Timestamp);
    var maxTimestamp = parsedEntries.Max(e => e.Timestamp);

    // 2. Haal alle bestaande records voor deze stad en dit tijdsvenster in 1 query op
    var existingSamples = await _dbContext.AirSamples
        .Where(s => s.City == city.Name
                && s.Timestamp >= minTimestamp
                && s.Timestamp <= maxTimestamp)
        .ToDictionaryAsync(s => (s.Timestamp, s.IsForecast), cancellationToken);

    var newSamples = new List<AirSample>();

    // 3. Verwerk alles in het geheugen
    foreach (var (i, timestamp, isForecast) in parsedEntries)
    {
        if (existingSamples.TryGetValue((timestamp, isForecast), out var existingSample))
        {
            // Bestaand record van hetzelfde type
            existingSample.EuropeanAqi = response.Hourly.EuropeanAqi.ElementAtOrDefault(i);
            existingSample.Pm25 = isForecast ? null : response.Hourly.Pm25.ElementAtOrDefault(i);
            existingSample.Pm10 = isForecast ? null : response.Hourly.Pm10.ElementAtOrDefault(i);
            existingSample.NitrogenDioxide = isForecast ? null : response.Hourly.NitrogenDioxide.ElementAtOrDefault(i);
            existingSample.LastUpdated = now;
        }
        else
        {
            // Nieuw record: verzamel in de lijst voor batch-insert
            newSamples.Add(new AirSample
            {
                City = city.Name,
                Timestamp = timestamp,
                IsForecast = isForecast,
                EuropeanAqi = response.Hourly.EuropeanAqi.ElementAtOrDefault(i),
                Pm25 = isForecast ? null : response.Hourly.Pm25.ElementAtOrDefault(i),
                Pm10 = isForecast ? null : response.Hourly.Pm10.ElementAtOrDefault(i),
                NitrogenDioxide = isForecast ? null : response.Hourly.NitrogenDioxide.ElementAtOrDefault(i),
                LastUpdated = now
            });
        }
    }

    // 4. Voeg alle nieuwe records in 1 batch toe en sla in 1 transactie op
    if (newSamples.Count > 0)
    {
        _dbContext.AirSamples.AddRange(newSamples);
    }

    await _dbContext.SaveChangesAsync(cancellationToken);
    _logger.LogInformation("Luchtkwaliteit voor {City} succesvol gesynchroniseerd ({NewCount} nieuw).", city.Name, newSamples.Count);
    }

   public async Task<List<AirSample>> GetSamplesAsync(string city, DateTime? start, DateTime? end, string type = "both")
{
    var amsterdamZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
    var amsterdamToday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, amsterdamZone).Date;

    var startDate = start?.Date ?? amsterdamToday;
    var endDate = end?.Date.AddDays(1).AddTicks(-1) ?? startDate.AddDays(7);

    var query = _dbContext.AirSamples
        .Where(s => s.City.ToLower() == city.ToLower()
                 && s.Timestamp >= startDate
                 && s.Timestamp <= endDate);

    if (type == "actual")
        query = query.Where(s => !s.IsForecast);
    else if (type == "forecast")
        query = query.Where(s => s.IsForecast);

    return await query
        .OrderBy(s => s.Timestamp)
        .ToListAsync();
}
}
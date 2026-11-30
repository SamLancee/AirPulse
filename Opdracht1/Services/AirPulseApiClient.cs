using System.Net.Http.Json;
using AirPulse.Models;
using AirPulse.Shared;

namespace AirPulse.Services;

public class AirPulseApiClient
{
    private readonly HttpClient _httpClient;

    public AirPulseApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<List<string>> FetchCitiesAsync()
{
    try
    {
        var response = await _httpClient.GetAsync("api/air/cities");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<string>>() ?? new List<string>();
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        throw new InvalidOperationException("De backend API is momenteel niet bereikbaar. Controleer of Opdracht 2 draait.", ex);
    }
}

    public async Task<List<AirSample>> FetchAirQualityAsync(string city, DateTime? start = null, DateTime? end = null, string type = "both")
    {
        var queryParams = new List<string> { $"type={Uri.EscapeDataString(type)}" };
        if (start.HasValue) queryParams.Add($"start={start.Value:yyyy-MM-ddTHH:mm:ss}");
        if (end.HasValue) queryParams.Add($"end={end.Value:yyyy-MM-ddTHH:mm:ss}");

        var url = $"api/air/{Uri.EscapeDataString(city)}?{string.Join("&", queryParams)}";

        try
        {
            var response = await _httpClient.GetAsync(url);

            // 404 = API werkt wel, maar er zijn voor deze stad/periode geen rijen gevonden
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new List<AirSample>();
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<List<AirSample>>() ?? new List<AirSample>();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("De backend API is momenteel niet bereikbaar. Controleer of Opdracht 2 draait.", ex);
        }
    }

}
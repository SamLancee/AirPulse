using AirPulse.Models;
using AirPulse.Services;
using AirPulse.Shared;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace AirPulse.Controllers;

public class HomeController : Controller
{
    private readonly IAirQualityService _airQualityService;

    public HomeController(IAirQualityService airQualityService)
    {
        _airQualityService = airQualityService;
    }

   [HttpGet]
    public async Task<IActionResult> Index(string? city, string? range)
    {
    var selectedRange = string.IsNullOrWhiteSpace(range) ? "7days" : range;
    var (queryStart, queryEnd, queryType) = GetRangeParameters(selectedRange);
    var selectedCityName = string.IsNullOrWhiteSpace(city) ? "Amsterdam" : city;

    try
    {
        var availableCities = await _airQualityService.GetAvailableCitiesAsync();

        if (string.IsNullOrWhiteSpace(city))
            selectedCityName = availableCities.FirstOrDefault() ?? "Amsterdam";

        // Haal nu alléén de gevraagde periode en het gevraagde type op uit de API
        var samples = await _airQualityService.GetAirQualityHistoryAsync(selectedCityName, queryStart, queryEnd, queryType);

        // Bij 'forecast' is er geen actuele sample; pak dan het eerstvolgende voorspelde uur voor de kaartjes
        var latestSample = selectedRange == "forecast"
            ? samples.FirstOrDefault()
            : samples.LastOrDefault(s => !s.IsForecast);

        var viewModel = new AirQualityView
        {
            SelectedCity = selectedCityName,
            SelectedRange = selectedRange,
            StartDate = queryStart,
            EndDate = queryEnd,
            AvailableCities = availableCities.Select(c => new SelectListItem
            {
                Value = c,
                Text = c,
                Selected = c.Equals(selectedCityName, StringComparison.OrdinalIgnoreCase)
            }).ToList(),
            LatestSample = latestSample,
            HistorySamples = samples,
            ErrorMessage = latestSample == null
                ? $"Geen metingen gevonden voor {selectedCityName} in de gekozen periode."
                : null
        };

        return View(viewModel);
    }
    catch (InvalidOperationException ex)
    {
        return View(new AirQualityView
        {
            SelectedCity = selectedCityName,
            SelectedRange = selectedRange,
            StartDate = queryStart,
            EndDate = queryEnd,
            ErrorMessage = ex.Message
        });
    }
}

private static (DateTime start, DateTime end, string type) GetRangeParameters(string range, bool onlyActual = false)
{
    var now = DateTime.Now;
    return range switch
    {
        "today" => (now.Date, now, onlyActual ? "actual" : "both"),
        "2days" => (now.AddDays(-2), now, onlyActual ? "actual" : "both"),
        "forecast" => (now, now.AddDays(4), "forecast"),
        _ => (now.AddDays(-7), now, onlyActual ? "actual" : "both") // default: "7days"
    };

}

[HttpGet]
public async Task<IActionResult> Vergelijken(string? cityA, string? cityB, string? range)
{
    var selectedRange = string.IsNullOrWhiteSpace(range) ? "7days" : range;
    var (queryStart, queryEnd, queryType) = GetRangeParameters(selectedRange, onlyActual: selectedRange != "forecast");

    try
    {
        var availableCities = await _airQualityService.GetAvailableCitiesAsync();

        cityA ??= availableCities.FirstOrDefault() ?? "Amsterdam";
        cityB ??= availableCities.Skip(1).FirstOrDefault() ?? "Parijs";

        // Haal beide steden parallel op met het gekozen tijdsvenster en rijtype
        var taskA = _airQualityService.GetAirQualityHistoryAsync(cityA, queryStart, queryEnd, queryType);
        var taskB = _airQualityService.GetAirQualityHistoryAsync(cityB, queryStart, queryEnd, queryType);

        await Task.WhenAll(taskA, taskB);

        var samplesA = await taskA;
        var samplesB = await taskB;

        var latestA = selectedRange == "forecast" ? samplesA.FirstOrDefault() : samplesA.LastOrDefault();
        var latestB = selectedRange == "forecast" ? samplesB.FirstOrDefault() : samplesB.LastOrDefault();

        var viewModel = new CompareAirQualityViewModel
        {
            CityA = cityA,
            CityB = cityB,
            SelectedRange = selectedRange,
            StartDate = queryStart,
            EndDate = queryEnd,
            AvailableCities = availableCities.Select(c => new SelectListItem
            {
                Value = c,
                Text = c
            }).ToList(),
            LatestCityA = latestA,
            LatestCityB = latestB,
            HistoryCityA = samplesA,
            HistoryCityB = samplesB,
            ErrorMessage = (latestA == null || latestB == null)
                ? $"Geen metingen gevonden voor {(latestA == null ? cityA : cityB)} in deze periode."
                : null
        };

        return View(viewModel);
    }
    catch (InvalidOperationException ex)
    {
        return View(new CompareAirQualityViewModel
        {
            CityA = cityA ?? "Amsterdam",
            CityB = cityB ?? "Parijs",
            SelectedRange = selectedRange,
            StartDate = queryStart,
            EndDate = queryEnd,
            ErrorMessage = ex.Message
        });
    }
}

}
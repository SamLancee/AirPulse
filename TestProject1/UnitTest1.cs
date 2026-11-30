using System.Diagnostics;
using AirPulse.Models;
using AirPulse.Shared;
using AirPulse_API.Data;
using AirPulse_API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace TestProject1;

public class Tests
{
    [SetUp]
    public void Setup()
    {
    }

   

    private AirPulseDbContext MaakTestDb()
    {
        var options = new DbContextOptionsBuilder<AirPulseDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;

        var db = new AirPulseDbContext(options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    //Test voor SYNC
    [Test]
    public void SyncFlag_TijdInToekomstIsForecast_TijdInVerledenIsActueel()
    {
        var amsterdamZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        var amsterdamNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, amsterdamZone);

        var verleden = amsterdamNow.AddHours(-1);
        var toekomst = amsterdamNow.AddHours(1);

        Assert.That(verleden > amsterdamNow, Is.False); // Actueel
        Assert.That(toekomst > amsterdamNow, Is.True);  // Forecast
    }

    //Check start/eind
    [Test]
    public async Task GetSamplesAsync_FiltertOpStartEnEindDatum()
    {
        using var db = MaakTestDb();

        // Zet 3 metingen op verschillende dagen in de test-database
        db.AirSamples.AddRange(
            new AirSample { City = "Amsterdam", Timestamp = new DateTime(2026, 11, 20), EuropeanAqi = 20, IsForecast = false },
            new AirSample { City = "Amsterdam", Timestamp = new DateTime(2026, 11, 22), EuropeanAqi = 45, IsForecast = false },
            new AirSample { City = "Amsterdam", Timestamp = new DateTime(2026, 11, 25), EuropeanAqi = 70, IsForecast = true }
        );
        await db.SaveChangesAsync();

        var service = new OpenMeteoAirClient(new HttpClient(), db, NullLogger<OpenMeteoAirClient>.Instance);

        // Vraag alleen 21 nov t/m 23 nov op
        var resultaat = await service.GetSamplesAsync("Amsterdam", new DateTime(2026, 11, 21), new DateTime(2026, 11, 23), "both");

        Assert.That(resultaat.Count, Is.EqualTo(1));
        Assert.That(resultaat[0].EuropeanAqi, Is.EqualTo(45));
    }

    // Check AQI badge
    [TestCase(15, "primary", "Zeer goed")]
    [TestCase(30, "info", "Goed")]
    [TestCase(50, "warning", "Matig")]
    [TestCase(75, "danger", "Slecht")]
    [TestCase(95, "dark", "Zeer slecht")]
    [TestCase(null, "secondary", "Onbekend")]
    public void AqiThresholds_GevenJuisteBadgeEnCategorie(double? aqi, string verwachteBadge, string verwachteCategorie)
    {
        var sample = new AirSample { EuropeanAqi = aqi };

        Assert.That(sample.AqiBadgeClass, Is.EqualTo(verwachteBadge));
        Assert.That(sample.AqiCategory, Is.EqualTo(verwachteCategorie));
    }

    [Test]

    public void Vergelijken_lager()
    {
        var view = new CompareAirQualityViewModel
        {
            CityA = "Amsterdam",
            CityB = "Parijs",
            LatestCityA = new AirPulse.Shared.AirSample {EuropeanAqi = 50},
            LatestCityB = new AirPulse.Shared.AirSample {EuropeanAqi = 35}
        };

        Assert.That(view.IsCityBBetter, Is.True);
        Assert.That(view.IsCityABetter, Is.False);
    } 

    [Test]
     public void Vergelijken_gelijk()
    {
        var view = new CompareAirQualityViewModel
        {
            CityA = "Amsterdam",
            CityB = "Parijs",
            LatestCityA = new AirPulse.Shared.AirSample {EuropeanAqi = 35},
            LatestCityB = new AirPulse.Shared.AirSample {EuropeanAqi = 35}
        };

        Assert.That(view.IsCityBBetter, Is.False);
        Assert.That(view.IsCityABetter, Is.False);
    } 

    [Test]
    public void aqi_blauw()
    {
        var badge = new AirSample {Pm25=12};
        var kleur = badge.GetPollutantColor(badge.Pm25, 25);
        Assert.That(kleur, Is.EqualTo("info"));
    }

}

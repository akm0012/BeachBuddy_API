using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using BeachBuddy.Controllers;
using BeachBuddy.Enums;
using BeachBuddy.Models.Dtos;
using BeachBuddy.Repositories;
using BeachBuddy.Services.Weather;
using BeachBuddy.UnitTests.Builders;
using BeachBuddy.UnitTests.Fakes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.UnitTests.Controllers;

public class DashboardWeatherTests
{
    private readonly LatLonParameters location = new() { Lat = "10", Lon = "-20" };
    private readonly IWeatherService provider = Substitute.For<IWeatherService>();
    private readonly IBeachBuddyRepository repository = Substitute.For<IBeachBuddyRepository>();
    private readonly DashboardController dashboard;
    private readonly WeatherController weather;

    public DashboardWeatherTests()
    {
        dashboard = new DashboardController(null, repository, Substitute.For<IStatusRepository>(),
            TestMapper.Create(), provider, new RecordingNotificationService(),
            Substitute.For<IHostApplicationLifetime>(), NullLogger<DashboardController>.Instance);
        weather = new WeatherController(provider, NullLogger<WeatherController>.Instance);
    }

    private static OpenWeatherDto Forecast() => JsonSerializer.Deserialize<OpenWeatherDto>("""
        {
          "lat":10, "lon":-20,
          "current":{"dt":1700000000,"sunrise":1699980000,"sunset":1700020000,"temp":76,
                     "feels_like":78,"humidity":55,"clouds":30,"wind_speed":6,
                     "weather":[{"main":"Clouds","icon":"03d"}]},
          "hourly":[{"dt":1700003600,"temp":77,"feels_like":79,"wind_speed":7,
                     "weather":[{"icon":"02d"}]}],
          "daily":[{"dt":1700086400,"sunrise":1700066400,"sunset":1700106400,
                    "temp":{"min":60,"max":82},"feels_like":{"day":81},"uvi":4,
                    "weather":[{"icon":"01d"}]}]
        }
        """)!;

    private static OpenUVDto Uv() => new()
    {
        result = new()
        {
            uv = 3.25, uv_max = 6.5,
            uv_time = "2025-06-01T10:00:00Z", uv_max_time = "2025-06-01T13:00:00Z",
            safe_exposure_time = new() { st1 = 11, st2 = 12, st3 = 13, st4 = 14, st5 = 15, st6 = 16 }
        }
    };

    private async Task<DashboardDto> ReadDashboard()
    {
        var response = await dashboard.GetDashboardData(location);
        return response.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<DashboardDto>();
    }

    [Fact]
    public async Task GetDashboardData_AllInputs_MapsRosterScoresAndFlattensUv()
    {
        var members = TestRoster.Create();
        members[1].Scores.Add(ScoreBuilder.Build(members[1], 4));
        repository.GetUsers().Returns(members);
        var report = new BeachConditionsDto { FlagColor = "Green", SurfHeight = "Low", UpdatedTime = "10:00" };
        var uv = Uv();
        provider.GetBeachConditions().Returns(report);
        provider.GetWeather(location).Returns(Forecast());
        provider.GetCurrentUVIndex(location).Returns(uv);

        var result = await ReadDashboard();

        result.Users.Select(m => m.Id).ShouldBe(members.Select(m => m.Id));
        var member = result.Users.Single(m => m.Id == members[1].Id);
        member.FullName.ShouldBe("Member Test2");
        member.Scores.ShouldHaveSingleItem().WinCount.ShouldBe(4);
        result.BeachConditions.ShouldBeSameAs(report);
        result.WeatherInfo.current.dt.ShouldBe(1700000000L);
        var flattened = result.DashboardUvDto;
        flattened.uv.ShouldBe(3.25);
        flattened.uv_max.ShouldBe(6.5);
        flattened.uv_time.ShouldBe(uv.result.uv_time);
        flattened.uv_max_time.ShouldBe(uv.result.uv_max_time);
        var exposure = flattened.safe_exposure_time;
        new[] { exposure.st1, exposure.st2, exposure.st3, exposure.st4, exposure.st5, exposure.st6 }
            .ShouldBe(new int?[] { 11, 12, 13, 14, 15, 16 });
    }

    [Fact]
    public async Task GetWeatherForLatLong_SyntheticForecast_PreservesSecondsAndNestedForecasts()
    {
        provider.GetWeather(location).Returns(Forecast());

        var response = await weather.GetWeatherForLatLong(location);

        var value = response.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<OpenWeatherDto>();
        value.lat.ShouldBe(10);
        value.lon.ShouldBe(-20);
        value.current.sunrise.ShouldBe(1699980000L);
        value.current.sunset.ShouldBe(1700020000L);
        value.current.feels_like.ShouldBe(78);
        value.current.weather.Single().icon.ShouldBe("03d");
        var hour = value.hourly.ShouldHaveSingleItem();
        hour.dt.ShouldBe(value.current.dt + 3600);
        hour.wind_speed.ShouldBe(7);
        hour.weather.Cast<JsonElement>().Single().GetProperty("icon").GetString().ShouldBe("02d");
        var day = value.daily.ShouldHaveSingleItem();
        day.dt.ShouldBe(value.current.dt + 86400);
        day.sunrise.ShouldBe(value.current.sunrise + 86400);
        day.sunset.ShouldBe(value.current.sunset + 86400);
        day.temp.min.ShouldBe(60);
        day.temp.max.ShouldBe(82);
        day.feels_like.day.ShouldBe(81);
        day.weather.Cast<JsonElement>().Single().GetProperty("icon").GetString().ShouldBe("01d");
    }

    [Fact]
    public async Task WeatherActions_ProviderData_ReturnActualBeachAndWrappedUvModels()
    {
        provider.GetBeachConditions().Returns(new BeachConditionsDto { FlagColor = "Yellow" });
        provider.GetCurrentUVIndex(location).Returns(Uv());

        var beach = await weather.GetWeather();
        var uv = await weather.GetCurrentUVForLatLong(location);

        beach.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<BeachConditionsDto>()
            .FlagColor.ShouldBe("Yellow");
        uv.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<OpenUVDto>().result.uv.ShouldBe(3.25);
    }

    [Fact]
    public async Task GetDashboardData_MissingProviderData_ReturnsNullSections()
    {
        provider.GetBeachConditions().Returns((BeachConditionsDto?)null);
        provider.GetWeather(location).Returns((OpenWeatherDto?)null);
        provider.GetCurrentUVIndex(location).Returns((OpenUVDto?)null);

        var result = await ReadDashboard();

        result.BeachConditions.ShouldBeNull();
        result.DashboardUvDto.ShouldBeNull();
        result.WeatherInfo.ShouldBeNull();
    }

    [Fact]
    public async Task GetDashboardData_BeachReportThrows_StillReturnsUvAndForecast()
    {
        provider.GetBeachConditions().Returns(Task.FromException<BeachConditionsDto>(new TimeoutException()));
        provider.GetWeather(location).Returns(Forecast());
        provider.GetCurrentUVIndex(location).Returns(Uv());

        var result = await ReadDashboard();

        result.BeachConditions.ShouldBeNull();
        result.DashboardUvDto.uv.ShouldBe(3.25);
        result.WeatherInfo.current.humidity.ShouldBe(55);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetDashboardData_UvOrWeatherThrows_PropagatesProviderFailure(bool uvFails)
    {
        var failure = new TimeoutException("Synthetic timeout");
        if (uvFails)
            provider.GetCurrentUVIndex(location).Returns(Task.FromException<OpenUVDto>(failure));
        else
            provider.GetWeather(location).Returns(Task.FromException<OpenWeatherDto>(failure));

        var error = await Should.ThrowAsync<TimeoutException>(ReadDashboard);

        error.ShouldBeSameAs(failure);
        await repository.DidNotReceive().GetUsers();
    }

    [Theory]
    [InlineData("-90", "-180", true)]
    [InlineData("90", "180", true)]
    [InlineData("91", "0", false)]
    [InlineData("-91", "0", false)]
    [InlineData("0", "-181", false)]
    [InlineData("0", "181", false)]
    [InlineData("north", "1", false)]
    [InlineData("1", "west", false)]
    [InlineData("", "1", false)]
    [InlineData("1", "", false)]
    public void Validate_CoordinateStrings_EnforcesRequiredFieldsAndBounds(string lat, string lon, bool valid)
    {
        var input = new LatLonParameters { Lat = lat, Lon = lon };
        Validator.TryValidateObject(input, new ValidationContext(input), null, true).ShouldBe(valid);
    }

    [Theory]
    [InlineData("NaN", "0")]
    [InlineData("0", "NaN")]
    [Trait("Behavior", "Legacy")]
    public void Validate_NonfiniteCoordinate_CurrentlyPassesRangeCheck(string lat, string lon)
    {
        var input = new LatLonParameters { Lat = lat, Lon = lon };
        Validator.TryValidateObject(input, new ValidationContext(input), null, true).ShouldBeTrue();
    }

    [Theory]
    [InlineData(SkinType.One, 100)]
    [InlineData(SkinType.Two, 120)]
    [InlineData(SkinType.Three, 160)]
    [InlineData(SkinType.Four, 200)]
    [InlineData(SkinType.Five, 320)]
    [InlineData(SkinType.Six, 600)]
    public void GetSafeExposureTime_SixProfiles_ScalesForUvAndSpf(SkinType skin, double baseline)
    {
        Exposure(skin, 5, 3).ShouldBe(baseline);
        Exposure(skin, 10, 3).ShouldBe(baseline / 2);
        Exposure(skin, 5, 6).ShouldBe(baseline * 2);
    }

    [Fact]
    [Trait("Behavior", "Legacy")]
    public void GetSafeExposureTime_OutOfDomainInputs_RecordsControllerValuesBeforeSerialization()
    {
        double.IsPositiveInfinity(Exposure(SkinType.One, 0, 1)).ShouldBeTrue();
        Exposure(SkinType.One, 5, 0).ShouldBe(0);
        Exposure(SkinType.One, -5, 3).ShouldBe(-100);
        Should.Throw<ArgumentOutOfRangeException>(() => Exposure((SkinType)0, 5, 1));
    }

    private double Exposure(SkinType skin, double uv, int spf) =>
        weather.GetSafeExposureTime(skin, uv, spf).ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<double>();
}

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TaskFlow.Constants;
using TaskFlow.Models;
using TaskFlow.Services;
using Xunit;

public class CompanyTimeTests
{
    private static CurrentUserServices UserIn(string? timeZoneId)
    {
        var claims = timeZoneId == null ? Array.Empty<Claim>() : new[] { new Claim(CustomClaims.TimeZone, timeZoneId) };
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        return new CurrentUserServices(new HttpContextAccessor { HttpContext = http });
    }

    [Fact]
    public void Today_IsTheCompanysLocalDate()
    {
        var kathmandu = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");
        Assert.Equal(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, kathmandu).Date, UserIn("Asia/Kathmandu").Today);
        Assert.Equal(TimeSpan.FromMinutes(345), UserIn("Asia/Kathmandu").TimeZone.BaseUtcOffset); // UTC+5:45
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Not/AZone")]
    public void MissingOrUnknownZone_FallsBackToUtc(string? id)
    {
        Assert.Equal(TimeZoneInfo.Utc, UserIn(id).TimeZone);
        Assert.Equal(TimeZoneInfo.Utc, Company.FindTimeZone(id));
    }
}

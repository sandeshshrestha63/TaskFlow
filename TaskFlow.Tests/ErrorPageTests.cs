using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using TaskFlow.Controllers;
using TaskFlow.Models;
using Xunit;

public class ErrorPageTests
{
    private static DefaultHttpContext _http = new();

    private static (ErrorViewModel Model, int Status) Render(Exception error)
    {
        var http = _http = new DefaultHttpContext();
        http.Features.Set<IExceptionHandlerPathFeature>(new ExceptionHandlerFeature { Error = error, Path = "/x" });
        var controller = new HomeController(NullLogger<HomeController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        var view = Assert.IsType<ViewResult>(controller.Error());
        return ((ErrorViewModel)view.Model!, http.Response.StatusCode);
    }

    [Fact]
    public void BlockedWrite_ShowsItsMessage_As403()
    {
        var (model, status) = Render(new UnauthorizedAccessException("Viewing a company is read-only. Exit the view to make changes."));
        Assert.Equal("Viewing a company is read-only. Exit the view to make changes.", model.Message);
        Assert.Equal(403, status);
    }

    // Background saves (data-ajax) read the reason from this header and show it as a toast.
    [Fact]
    public void BlockedWrite_SendsItsMessageInAHeader()
    {
        Render(new UnauthorizedAccessException("Your company's TaskFlow subscription has run out."));
        Assert.Equal("Your company's TaskFlow subscription has run out.", Uri.UnescapeDataString(_http.Response.Headers["X-Message"]!));
    }

    [Fact]
    public void OtherErrors_StayGeneric()
    {
        var (model, status) = Render(new InvalidOperationException("internal detail"));
        Assert.Null(model.Message);
        Assert.NotEqual(403, status);
    }
}

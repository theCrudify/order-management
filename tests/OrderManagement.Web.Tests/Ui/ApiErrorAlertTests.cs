using Bunit;
using OrderManagement.SharedKernel;
using OrderManagement.Web.Services;
using OrderManagement.Web.Shared;

namespace OrderManagement.Web.Tests.Ui;

public sealed class ApiErrorAlertTests : BunitContext
{
    private static readonly string[] s_allowed = ["Shipped", "Cancelled"];

    public ApiErrorAlertTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public void NoError_RendersNothing() => Render<ApiErrorAlert>().Markup.Trim().ShouldBeEmpty();

    [Fact]
    public async Task EveryError_ShowsItsCorrelationId_AndCanCopyIt()
    {
        var error = await ErrorAsync(500, "INTERNAL_ERROR");
        var cut = Render<ApiErrorAlert>(p => p.Add(a => a.Error, error));

        cut.Find("[data-testid=alert-reference]").TextContent.ShouldBe("corr-123");
        cut.Find(".alert-reference button").Click();

        JSInterop.VerifyInvoke("navigator.clipboard.writeText").Arguments.ShouldBe(["corr-123"]);
    }

    [Fact]
    public async Task Conflict_NamesWhoChangedTheOrder_AndItsStatusNow()
    {
        var error = await ErrorAsync(409, ErrorCodes.ConcurrencyConflict, new { currentStatus = "Shipped", currentVersion = 4, lastChangedBy = "Ayu Admin" });

        var text = Render<ApiErrorAlert>(p => p.Add(a => a.Error, error)).Find("[data-testid=api-error-message]").TextContent;

        text.ShouldContain("Ayu Admin");
        text.ShouldContain("Shipped");
    }

    [Fact]
    public async Task Forbidden_NamesTheMissingPermission()
    {
        var error = await ErrorAsync(403, ErrorCodes.Forbidden, new { requiredPermission = "orders.status.ship" });

        Render<ApiErrorAlert>(p => p.Add(a => a.Error, error)).Markup.ShouldContain("orders.status.ship");
    }

    [Fact]
    public async Task InvalidTransition_ListsWhatIsAllowed()
    {
        var error = await ErrorAsync(422, ErrorCodes.InvalidStatusTransition, new { allowedTransitions = s_allowed });

        Render<ApiErrorAlert>(p => p.Add(a => a.Error, error)).Find("[data-testid=api-error-message]").TextContent.ShouldContain("Shipped, Cancelled");
    }

    [Fact]
    public async Task AnswerThatIsNotFromTheApi_StillBecomesAReadableError()
    {
        using var response = new HttpResponseMessage(System.Net.HttpStatusCode.BadGateway) { Content = new StringContent("<html>Bad gateway</html>") };

        var error = await ApiError.ReadAsync(response);

        error.Code.ShouldBe("HTTP_502");
        error.Detail.ShouldContain("502");
    }

    private static async Task<ApiError> ErrorAsync(int status, string code, object? meta = null)
    {
        using var response = FakeApi.Problem(status, code, meta: meta);
        return await ApiError.ReadAsync(response);
    }
}

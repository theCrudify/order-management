using Bunit;
using OrderManagement.UI.Components;

namespace OrderManagement.Web.Tests.Ui;

public sealed class LoadingButtonTests : BunitContext
{
    [Fact]
    public void ThreeQuickClicks_RunTheActionOnce_AndTheButtonIsDisabledMeanwhile()
    {
        var running = new TaskCompletionSource();
        var calls = 0;
        var cut = Render<LoadingButton>(p => p
            .Add(b => b.OnClick, () =>
            {
                calls++;
                return running.Task;
            })
            .AddChildContent("Simpan"));

        cut.Find("button").Click();
        cut.Find("button").Click();
        cut.Find("button").Click();

        calls.ShouldBe(1);
        cut.Find("button").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("button").GetAttribute("aria-busy").ShouldBe("true");

        running.SetResult();
        cut.WaitForAssertion(() => cut.Find("button").HasAttribute("disabled").ShouldBeFalse());
    }

    [Fact]
    public void AFailedAction_LeavesTheButtonUsableAgain()
    {
        var calls = 0;
        var cut = Render<LoadingButton>(p => p.Add(b => b.OnClick, () => ++calls == 1 ? Task.FromException(new InvalidOperationException("boom")) : Task.CompletedTask));

        Should.Throw<InvalidOperationException>(() => cut.Find("button").Click());
        cut.Find("button").Click();

        calls.ShouldBe(2);
    }
}

using Bunit;
using Microsoft.AspNetCore.Components;
using OrderManagement.UI.Components;

namespace OrderManagement.Web.Tests.Ui;

public sealed class TableAndPagerTests : BunitContext
{
    private static readonly RenderFragment s_header = builder => builder.AddMarkupContent(0, "<th>Nama</th>");
    private static readonly RenderFragment<string> s_row = item => builder => builder.AddMarkupContent(0, $"<td>{item}</td>");

    [Fact]
    public void Table_ShowsLoading_WhileItemsAreNull()
    {
        var cut = Render<DataTable<string>>(p => p.Add(t => t.Header, s_header).Add(t => t.Row, s_row));

        cut.Find(".table-state").TextContent.ShouldContain("Memuat");
    }

    [Fact]
    public void Table_ShowsTheEmptyText_WhenThereIsNothing()
    {
        var cut = Render<DataTable<string>>(p => p.Add(t => t.Items, []).Add(t => t.Header, s_header).Add(t => t.Row, s_row).Add(t => t.EmptyText, "Kosong."));

        cut.Find(".table-state").TextContent.ShouldBe("Kosong.");
    }

    [Fact]
    public void Table_RendersOneRowPerItem()
    {
        var cut = Render<DataTable<string>>(p => p.Add(t => t.Items, ["Beras", "Gula"]).Add(t => t.Header, s_header).Add(t => t.Row, s_row));

        cut.FindAll("tbody tr").Select(r => r.TextContent).ShouldBe(["Beras", "Gula"]);
    }

    [Theory]
    [InlineData(1, 3, true, false)]
    [InlineData(2, 3, false, false)]
    [InlineData(3, 3, false, true)]
    [InlineData(1, 0, true, true)]
    public void Pager_DisablesTheButtonsAtTheEnds(int page, int totalPages, bool previousDisabled, bool nextDisabled)
    {
        var cut = Render<Pager>(p => p.Add(x => x.Page, page).Add(x => x.TotalPages, totalPages));

        var buttons = cut.FindAll("button");
        buttons[0].HasAttribute("disabled").ShouldBe(previousDisabled);
        buttons[1].HasAttribute("disabled").ShouldBe(nextDisabled);
    }

    [Fact]
    public void Pager_ReportsTheRequestedPage()
    {
        var requested = 0;
        var cut = Render<Pager>(p => p.Add(x => x.Page, 2).Add(x => x.TotalPages, 3).Add(x => x.OnPageChanged, page => requested = page));

        cut.Find("[data-testid=pager-next]").Click();

        requested.ShouldBe(3);
    }
}

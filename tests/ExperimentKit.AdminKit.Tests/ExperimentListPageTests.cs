using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ExperimentListPageTests : ModuleContext
{
    [Fact]
    public void S_ADM_1_A_read_only_admin_sees_the_list_and_no_create_or_status_action()
    {
        Start(["experiments.read"], [Seeds.Make("alpha", ExperimentStatus.Running), Seeds.Make("beta", ExperimentStatus.Draft)]);

        var page = Render<ExperimentListPage>();

        Assert.Equal(2, page.FindAll(".exp-row").Count);
        Assert.Empty(page.FindAll(".exp-create"));
        Assert.Empty(page.FindAll(".exp-action"));
    }

    [Fact]
    public void S_ADM_5_The_list_shows_the_create_button_to_an_admin_who_may_edit()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);

        var page = Render<ExperimentListPage>();

        Assert.NotNull(page.Find(".exp-create a"));
        Assert.Contains("Checkout button color", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_5_The_filter_by_status_lists_only_the_experiments_of_that_status()
    {
        Start(["experiments.read"], [Seeds.Make("alpha", ExperimentStatus.Running), Seeds.Make("beta", ExperimentStatus.Draft), Seeds.Make("gamma", ExperimentStatus.Stopped)]);
        var page = Render<ExperimentListPage>();

        page.Find(".exp-filter-draft").Click();

        PollAssert(() => Assert.Contains("beta", Assert.Single(page.FindAll(".exp-row")).TextContent, StringComparison.Ordinal));
        page.Find(".exp-filter-all").Click();
        PollAssert(() => Assert.Equal(3, page.FindAll(".exp-row").Count));
    }

    [Fact]
    public void S_ADM_5_An_empty_store_shows_the_empty_text()
    {
        Start(["experiments.read"]);

        var page = Render<ExperimentListPage>();

        Assert.Contains("No experiments.", page.Find(".exp-empty").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_1_Without_the_read_permission_the_page_shows_an_error_and_no_data()
    {
        Start([], [Seeds.Make()]);

        var page = Render<ExperimentListPage>();

        Assert.Contains("permission", page.Find(".exp-error").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".exp-row"));
    }

    [Fact]
    public void S_ADM_23_The_status_shows_as_a_chip_with_an_icon_and_a_text()
    {
        Start(["experiments.read"], [Seeds.Make("alpha", ExperimentStatus.Running), Seeds.Make("beta", ExperimentStatus.Paused)]);

        var page = Render<ExperimentListPage>();

        var chips = page.FindAll(".exp-status .adminkit-status-chip");
        Assert.Equal(2, chips.Count);
        Assert.All(chips, chip => Assert.NotEmpty(chip.QuerySelectorAll("svg")));
        Assert.Equal(["Running", "Paused"], chips.Select(c => c.TextContent.Trim()));
    }

    [Fact]
    public void S_ADM_23_The_rows_have_a_row_header_and_a_caption_for_assistive_tools()
    {
        Start(["experiments.read"], [Seeds.Make("alpha")]);

        var page = Render<ExperimentListPage>();

        Assert.NotNull(page.Find("table caption"));
        Assert.Equal("alpha", page.Find(".exp-row th[scope=row]").TextContent.Trim());
    }

    [Fact]
    public void S_ADM_23_An_empty_filter_says_so_and_an_empty_store_offers_the_create_page()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make("alpha", ExperimentStatus.Running)]);
        var page = Render<ExperimentListPage>();

        page.Find(".exp-filter-stopped").Click();

        PollAssert(() =>
        {
            Assert.Contains("No experiments with this status.", page.Find(".exp-empty").TextContent, StringComparison.Ordinal);
            Assert.Empty(page.FindAll(".exp-empty a"));
            Assert.Equal("true", page.Find(".exp-filter-stopped").GetAttribute("aria-pressed"));
            Assert.Equal("false", page.Find(".exp-filter-all").GetAttribute("aria-pressed"));
        });
    }

    [Fact]
    public void S_ADM_23_An_empty_store_gives_the_create_link_only_to_an_admin_who_may_edit()
    {
        Start(["experiments.read", "experiments.edit"]);
        var editor = Render<ExperimentListPage>();
        Assert.EndsWith("experiments/new", editor.Find(".exp-empty a").GetAttribute("href"), StringComparison.Ordinal);

        var reader = new ExperimentListPageTests();
        reader.Start(["experiments.read"]);
        var readOnly = reader.Render<ExperimentListPage>();
        Assert.Empty(readOnly.FindAll(".exp-empty a"));
    }
}

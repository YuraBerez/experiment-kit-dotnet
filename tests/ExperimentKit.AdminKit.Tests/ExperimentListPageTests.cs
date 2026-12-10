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

        Assert.NotNull(page.Find(".exp-create"));
        Assert.Contains("Checkout button color", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_5_The_filter_by_status_lists_only_the_experiments_of_that_status()
    {
        Start(["experiments.read"], [Seeds.Make("alpha", ExperimentStatus.Running), Seeds.Make("beta", ExperimentStatus.Draft), Seeds.Make("gamma", ExperimentStatus.Stopped)]);
        var page = Render<ExperimentListPage>();

        page.Find(".exp-filter-draft").Click();

        var row = Assert.Single(page.FindAll(".exp-row"));
        Assert.Contains("beta", row.TextContent, StringComparison.Ordinal);
        page.Find(".exp-filter-all").Click();
        Assert.Equal(3, page.FindAll(".exp-row").Count);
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
}

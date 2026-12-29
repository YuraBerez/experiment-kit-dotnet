using ExperimentKit.AdminKit.Internal;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ExperimentFormTests
{
    [Theory]
    [InlineData(20, 2000)]
    [InlineData(33.33, 3333)]
    [InlineData(0.01, 1)]
    [InlineData(12.345, 1235)]
    [InlineData(100, 10000)]
    [InlineData(150, 10000)]
    [InlineData(-5, 0)]
    public void S_ADM_22_Percent_converts_to_basis_points_rounded_and_clamped(double percent, int expected) =>
        Assert.Equal(expected, ExperimentForm.ToBasisPoints((decimal)percent));

    [Fact]
    public void S_ADM_22_Percent_properties_read_and_write_basis_points()
    {
        var form = ExperimentForm.CreateNew();

        form.TrafficPercent = 12.5m;
        form.Variants[0].WeightPercent = 33.34m;

        Assert.Equal(1250, form.TrafficBasisPoints);
        Assert.Equal(3334, form.Variants[0].WeightBasisPoints);
        Assert.Equal(33.34m, form.Variants[0].WeightPercent);
    }

    [Theory]
    [InlineData(1, new[] { 10000 })]
    [InlineData(2, new[] { 5000, 5000 })]
    [InlineData(3, new[] { 3334, 3333, 3333 })]
    public void S_ADM_22_Split_evenly_adds_up_to_10000(int count, int[] expected)
    {
        var form = new ExperimentForm();
        for (var i = 0; i < count; i++)
        {
            form.Variants.Add(new ExperimentForm.VariantRow { Key = "v" + i });
        }

        form.SplitEvenly();

        Assert.Equal(expected, form.Variants.Select(v => v.WeightBasisPoints));
        Assert.Equal(10000, form.WeightTotalBasisPoints);
    }

    [Fact]
    public void S_ADM_22_Split_evenly_with_no_variant_does_nothing() => new ExperimentForm().SplitEvenly();

    [Fact]
    public void S_ADM_22_The_blocking_reason_names_the_first_problem()
    {
        var form = ExperimentForm.CreateNew();
        Assert.Equal("ExperimentsNeedKey", form.BlockingReasonKey(creating: true));
        Assert.Equal("ExperimentsNeedName", form.BlockingReasonKey(creating: false));

        form.Key = "k";
        form.Name = "n";
        Assert.Null(form.BlockingReasonKey(creating: true));

        form.Variants[1].Key = "control";
        Assert.Equal("ExperimentsNeedVariantKeys", form.BlockingReasonKey(creating: true));

        form.Variants[1].Key = " ";
        Assert.Equal("ExperimentsNeedVariantKeys", form.BlockingReasonKey(creating: true));

        form.Variants[1].Key = "b";
        form.Variants[1].WeightBasisPoints = 4000;
        Assert.Equal("ExperimentsWeightsMismatch", form.BlockingReasonKey(creating: true));

        form.Variants.Clear();
        Assert.Equal("ExperimentsNeedVariants", form.BlockingReasonKey(creating: true));
    }

    [Fact]
    public void S_ADM_22_The_snapshot_changes_with_every_edited_value()
    {
        var form = ExperimentForm.CreateNew();
        var start = form.Snapshot();
        Assert.Equal(start, form.Snapshot());

        form.Name = "x";
        var named = form.Snapshot();
        form.Variants[0].Payload = "p";
        var payload = form.Snapshot();
        var rule = new ExperimentForm.RuleRow();
        rule.Conditions.Add(new ExperimentForm.ConditionRow { Attribute = "country", ValuesText = "UA" });
        form.Rules.Add(rule);

        Assert.Equal(4, new[] { start, named, payload, form.Snapshot() }.Distinct().Count());
    }
}

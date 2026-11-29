using Bunit;
using SwimLog.Web.Features.Stats;

namespace SwimLog.Tests.Stats;

public class ChartComponentTests : BunitContext
{
    private static List<ColumnChart.Column> Columns(params int[] values) =>
        values.Select((v, i) => new ColumnChart.Column($"W{i}", $"Week {i}", v, 1)).ToList();

    [Fact]
    public void Draws_one_bar_per_nonzero_column_and_labels_only_the_peak()
    {
        var chart = Render<ColumnChart>(p => p.Add(x => x.Columns, Columns(1000, 0, 4200, 3000)).Add(x => x.Unit, "yd"));

        Assert.Equal(3, chart.FindAll(".wide path.bar").Count);
        Assert.Equal("4,200", chart.Find(".wide .cap-label").TextContent);
        Assert.Equal(4, chart.FindAll(".wide rect.hit").Count);
    }

    [Fact]
    public void Compact_chart_for_phones_has_the_same_bars_and_fewer_x_labels()
    {
        var chart = Render<ColumnChart>(p => p.Add(x => x.Columns, Columns(Enumerable.Range(1, 12).Select(i => i * 100).ToArray())).Add(x => x.Unit, "yd"));

        Assert.Equal(12, chart.FindAll(".compact path.bar").Count);
        Assert.Equal(12, chart.FindAll(".wide .tick.x").Count);
        // Every third label, counted back from the most recent so it's always shown.
        Assert.Equal(["W2", "W5", "W8", "W11"], chart.FindAll(".compact .tick.x").Select(t => t.TextContent));
    }

    [Fact]
    public void Hover_or_focus_shows_a_tooltip_with_the_value()
    {
        var chart = Render<ColumnChart>(p => p.Add(x => x.Columns, Columns(1000, 2500)).Add(x => x.Unit, "yd"));
        Assert.Empty(chart.FindAll(".chart-tooltip"));

        chart.FindAll(".wide rect.hit")[1].Focus();

        var tooltip = chart.Find(".wide .chart-tooltip");
        Assert.Contains("2,500 yd", tooltip.TextContent);
        Assert.Contains("Week 1", tooltip.TextContent);
    }

    [Fact]
    public void Table_view_lists_every_value()
    {
        var chart = Render<ColumnChart>(p => p.Add(x => x.Columns, Columns(1000, 0, 2500)).Add(x => x.Unit, "m"));
        Assert.Equal(3, chart.FindAll(".table-view tbody tr").Count);
    }

    [Fact]
    public void Y_axis_uses_round_ticks()
    {
        var chart = Render<ColumnChart>(p => p.Add(x => x.Columns, Columns(4200)).Add(x => x.Unit, "yd"));
        Assert.Equal(["0", "1,000", "2,000", "3,000", "4,000", "5,000"], chart.FindAll(".wide .tick.y").Select(t => t.TextContent));
    }

    [Fact]
    public void Share_list_shows_amount_and_percent_of_total()
    {
        var list = Render<ShareList>(p => p
            .Add(x => x.Total, 4000)
            .Add(x => x.Rows, [new ShareList.Row("Easy", 3000, "effort-easy"), new ShareList.Row("Race", 1000, "effort-race")]));

        Assert.Equal(["75%", "25%"], list.FindAll(".share-pct").Select(e => e.TextContent));
        Assert.Contains("width: 100%", list.FindAll(".share-bar")[0].GetAttribute("style"));
        Assert.Contains("effort-race", list.FindAll(".share-bar")[1].ClassName);
    }

    [Fact]
    public void Compact_ticks_above_ten_thousand_but_zero_stays_zero()
    {
        var chart = Render<ColumnChart>(p => p.Add(x => x.Columns, Columns(12700)).Add(x => x.Unit, "yd"));
        Assert.Equal(["0", "5K", "10K", "15K"], chart.FindAll(".wide .tick.y").Select(t => t.TextContent));
    }
}

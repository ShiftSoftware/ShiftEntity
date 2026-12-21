using Newtonsoft.Json;
using ShiftSoftware.ShiftEntity.Core;
using ShiftSoftware.ShiftEntity.Model;
using ShiftSoftware.TypeAuth.Core;
using Xunit;

namespace ShiftSoftware.ShiftEntity.Tests.DataGrid;

/// <summary>
/// <see cref="GeneralActionTree.DataGridBulkActionLimit"/> on real TypeAuth contexts: what a user's access trees give, and
/// what <see cref="DataGridBulkActionLimitExtensions"/> does with it.
/// </summary>
public class DataGridBulkActionLimitTests
{
    private const int MinimumAccess = 5;

    // Saved access trees hold this key. A rename drops every grant without an error, and takes users down to the minimum.
    [Fact]
    public void The_key_in_saved_access_trees_and_the_name_in_the_tree_editor_stay_as_they_are()
    {
        Assert.Equal("DataGridBulkActionLimit", nameof(GeneralActionTree.DataGridBulkActionLimit));
        Assert.Equal("Data Grid Bulk Action Limit", GeneralActionTree.DataGridBulkActionLimit.Name);

        var node = TypeAuth().FindActionTreeNode("GeneralActionTree.DataGridBulkActionLimit");

        Assert.Same(GeneralActionTree.DataGridBulkActionLimit, node?.Action);
    }

    [Fact]
    public void A_user_without_the_grant_gets_the_minimum()
    {
        Assert.Equal(MinimumAccess, TypeAuth().GetDataGridBulkActionLimit());
    }

    [Fact]
    public void A_host_that_does_not_register_the_tree_gets_the_minimum()
    {
        var typeAuth = new TypeAuthContextBuilder().AddAccessTree(Grant(50)).Build();

        Assert.Equal(MinimumAccess, typeAuth.GetDataGridBulkActionLimit());
    }

    [Fact]
    public void The_whole_tree_gives_the_maximum()
    {
        var tree = JsonConvert.SerializeObject(new Dictionary<string, object>
        {
            [nameof(GeneralActionTree)] = new[] { Access.Read, Access.Write, Access.Delete, Access.Maximum },
        });

        Assert.Equal(int.MaxValue, TypeAuth(tree).GetDataGridBulkActionLimit());
    }

    [Theory]
    [InlineData(50, 50)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(2.9, 2)]
    [InlineData(2000.0, 2000)]
    [InlineData(99_999_999_999, int.MaxValue)]
    public void The_granted_value_is_the_limit_in_whole_rows(double granted, int expected)
    {
        Assert.Equal(expected, TypeAuth(Grant(granted)).GetDataGridBulkActionLimit());
    }

    [Theory]
    [InlineData(10, 40)]
    [InlineData(40, 10)]
    public void The_greatest_value_of_the_users_trees_is_the_limit(int first, int second)
    {
        Assert.Equal(40, TypeAuth(Grant(first), Grant(second)).GetDataGridBulkActionLimit());
    }

    // The two limits are granted apart: a user can be allowed to list 1,000 rows and act on only 50.
    [Fact]
    public void The_read_limit_and_the_bulk_action_limit_do_not_affect_each_other()
    {
        var reader = TypeAuth(Grant(2000, nameof(GeneralActionTree.DataGridMaxTop)));
        var actor = TypeAuth(Grant(2000));

        Assert.Equal(MinimumAccess, reader.GetDataGridBulkActionLimit());
        Assert.Equal(2000, reader.AccessValue(GeneralActionTree.DataGridMaxTop));

        Assert.Equal(2000, actor.GetDataGridBulkActionLimit());
        Assert.Equal(MinimumAccess, actor.AccessValue(GeneralActionTree.DataGridMaxTop));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(50)]
    public void An_action_can_take_up_to_the_limit(int rowCount)
    {
        TypeAuth(Grant(50)).EnsureDataGridBulkActionLimit(rowCount);
    }

    [Fact]
    public void An_action_that_takes_more_is_refused_with_a_400_that_names_both_numbers()
    {
        var typeAuth = TypeAuth(Grant(50));

        var refusal = Assert.Throws<DataGridBulkActionLimitException>(() => typeAuth.EnsureDataGridBulkActionLimit(51));

        Assert.Equal(400, refusal.HttpStatusCode);
        Assert.Equal(51, refusal.RowCount);
        Assert.Equal(50, refusal.Limit);
        Assert.Equal("Bulk Action Limit Exceeded", refusal.Message.Title);
        Assert.Equal("51 records are selected. One action can take at most 50. Please select fewer records.", refusal.Message.Body);
    }

    // Endpoints that catch ShiftEntityException today answer the refusal with its 400 and message, with no change.
    [Fact]
    public void The_refusal_is_a_ShiftEntityException()
    {
        Assert.IsAssignableFrom<ShiftEntityException>(new DataGridBulkActionLimitException(6, 5));
    }

    // The read limit takes 0 as "no limit". Here 0 allows no row, so it can't be used to get around the limit.
    [Fact]
    public void A_limit_of_0_allows_no_row()
    {
        var typeAuth = TypeAuth(Grant(0));

        typeAuth.EnsureDataGridBulkActionLimit(0);
        Assert.Throws<DataGridBulkActionLimitException>(() => typeAuth.EnsureDataGridBulkActionLimit(1));
    }

    internal static string Grant(double value, string action = nameof(GeneralActionTree.DataGridBulkActionLimit))
        => JsonConvert.SerializeObject(new Dictionary<string, object>
        {
            [nameof(GeneralActionTree)] = new Dictionary<string, object> { [action] = (decimal)value },
        });

    internal static TypeAuthContext TypeAuth(params string[] accessTrees)
    {
        var builder = new TypeAuthContextBuilder().AddActionTree<GeneralActionTree>();

        foreach (var accessTree in accessTrees)
            builder.AddAccessTree(accessTree);

        return builder.Build();
    }
}

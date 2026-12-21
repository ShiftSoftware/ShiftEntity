using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.ModelBuilder;
using Newtonsoft.Json;
using NSubstitute;
using ShiftSoftware.ShiftEntity.Core;
using ShiftSoftware.ShiftEntity.EFCore;
using ShiftSoftware.ShiftEntity.Model;
using ShiftSoftware.ShiftEntity.Model.Dtos;
using ShiftSoftware.ShiftEntity.Web;
using ShiftSoftware.TypeAuth.Core;
using ShiftSoftware.TypeAuth.Core.Actions;
using Xunit;

namespace ShiftSoftware.ShiftEntity.Tests.DataGrid;

/// <summary>
/// The rows a data grid action selected, loaded by any GetSelected… method: at most
/// <see cref="GeneralActionTree.DataGridBulkActionLimit"/> of them, counted by the database, with no opt-out. SQLite runs
/// the real SQL, so a refusal can be shown to have loaded nothing.
/// </summary>
public sealed class BulkActionSelectionTests : IAsyncLifetime
{
    private const int Limit = 3;

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Commands commands = new();
    private Store db = default!;

    public async ValueTask InitializeAsync()
    {
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        db = new Store(new DbContextOptionsBuilder<Store>().UseSqlite(connection).AddInterceptors(commands).Options);
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        // Rows 1-6: four labelled "Open", two labelled "Closed". Row 7 is deleted, and row 8 is out of the user's reach.
        db.Rows.AddRange(
            new Row { ID = 1, Label = "Open" }, new Row { ID = 2, Label = "Open" }, new Row { ID = 3, Label = "Open" },
            new Row { ID = 4, Label = "Open" }, new Row { ID = 5, Label = "Closed" }, new Row { ID = 6, Label = "Closed" },
            new Row { ID = 7, Label = "Closed", Deleted = true }, new Row { ID = 8, Label = "Closed", OutOfReach = true });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        commands.Sql.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        await db.DisposeAsync();
        await connection.DisposeAsync();
    }

    public enum Loader { EntitiesByIds, ListDTOsByIds, EntitiesByOData, ListDTOsByOData }

    public static TheoryData<Loader, string?> EveryLoaderWithAndWithoutAFilter()
    {
        var data = new TheoryData<Loader, string?>();

        foreach (var loader in Enum.GetValues<Loader>())
        {
            data.Add(loader, null);
            data.Add(loader, "Label eq 'Open'");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryLoaderWithAndWithoutAFilter))]
    public async Task All_rows_are_refused_over_the_limit_and_loaded_at_it(Loader loader, string? filter)
    {
        var expected = filter is null ? 6 : 4;
        var all = new SelectStateDTO<WidgetListDTO> { All = true, Total = expected, Filter = filter };

        AssertRefusal(await Refused(loader, expected - 1, all), rows: expected, limit: expected - 1);

        Assert.Equal(expected, await Count(loader, expected, all));
    }

    // The count and the load are two queries. A row another request adds between them must not take the action over
    // the limit.
    [Theory]
    [MemberData(nameof(EveryLoaderWithAndWithoutAFilter))]
    public async Task A_row_added_between_the_count_and_the_load_does_not_take_all_rows_over_the_limit(Loader loader, string? filter)
    {
        var limit = filter is null ? 6 : 4;
        var all = new SelectStateDTO<WidgetListDTO> { All = true, Total = limit, Filter = filter };
        commands.BeforeFirstLoad = "INSERT INTO Rows (ID, Label, Deleted, OutOfReach) VALUES (100, 'Open', 0, 0)";

        var refusal = await Assert.ThrowsAsync<DataGridBulkActionLimitException>(() => Count(loader, limit, all));

        Assert.Null(commands.BeforeFirstLoad);
        Assert.Equal(limit + 1, refusal.RowCount);
        Assert.Equal(limit, refusal.Limit);
    }

    [Theory]
    [InlineData(Loader.EntitiesByIds)]
    [InlineData(Loader.ListDTOsByIds)]
    public async Task A_selection_at_the_limit_is_loaded_and_one_over_it_is_refused(Loader loader)
    {
        Assert.Equal(3, await Count(loader, Limit, Selected(1, 2, 3)));

        AssertRefusal(await Refused(loader, Limit, Selected(1, 2, 3, 4)), rows: 4, Limit);
    }

    // With all rows selected, SelectStateDTO.Count is the Total that the browser sent.
    [Theory]
    [InlineData(Loader.EntitiesByIds, null)]
    [InlineData(Loader.EntitiesByIds, "Label eq 'Open'")]
    [InlineData(Loader.ListDTOsByIds, null)]
    [InlineData(Loader.ListDTOsByIds, "Label eq 'Open'")]
    public async Task The_browsers_own_total_is_not_trusted(Loader loader, string? filter)
    {
        var understated = new SelectStateDTO<WidgetListDTO> { All = true, Total = 1, Filter = filter };
        Assert.Equal(1, understated.Count);
        AssertRefusal(await Refused(loader, Limit, understated), rows: filter is null ? 6 : 4, Limit);

        var overstated = new SelectStateDTO<WidgetListDTO> { All = true, Total = 1_000, Filter = "Label eq 'Closed'" };
        Assert.Equal(2, await Count(loader, Limit, overstated));
    }

    [Theory]
    [InlineData(Loader.EntitiesByIds)]
    [InlineData(Loader.ListDTOsByIds)]
    public async Task Rows_that_would_not_be_loaded_do_not_count(Loader loader)
    {
        // Deleted, out of reach, unknown and selected twice.
        Assert.Equal(2, await Count(loader, Limit, Selected(5, 6, 7, 8, 99, 5, 6)));
    }

    [Theory]
    [InlineData(Loader.EntitiesByIds)]
    [InlineData(Loader.ListDTOsByIds)]
    public async Task A_user_without_the_grant_can_take_5_rows(Loader loader)
    {
        Assert.Equal(5, await Count(loader, null, Selected(1, 2, 3, 4, 5)));

        AssertRefusal(await Refused(loader, null, Selected(1, 2, 3, 4, 5, 6)), rows: 6, limit: 5);
    }

    [Theory]
    [InlineData(Loader.EntitiesByIds)]
    [InlineData(Loader.ListDTOsByIds)]
    public async Task A_limit_of_0_refuses_one_row_and_lets_an_empty_selection_through(Loader loader)
    {
        AssertRefusal(await Refused(loader, 0, Selected(1)), rows: 1, limit: 0);

        Assert.Equal(0, await Count(loader, 0, Selected()));
    }

    [Fact]
    public async Task The_data_level_access_switches_reach_the_repository()
    {
        var http = Http(10);

        await Handler.GetSelectedEntitiesAsync(http, Selected(8), disableDefaultDataLevelAccess: true, disableGlobalFilters: true);

        await http.RequestServices.GetRequiredService<IWidgetRepository>().Received(1).GetIQueryable(null, null, true, true);
    }

    [Fact]
    public async Task The_secure_controller_has_the_same_limit()
    {
        Assert.Equal(3, (await Controller(Limit).GetSelectedEntitiesAsync(Selected(1, 2, 3))).Count);
        Assert.Equal(3, (await Controller(Limit).GetSelectedListDTOsAsync(Selected(1, 2, 3))).Count);

        var controller = Controller(Limit);
        commands.Sql.Clear();
        AssertRefusal(
            await Assert.ThrowsAsync<DataGridBulkActionLimitException>(() => controller.GetSelectedEntitiesAsync(Selected(1, 2, 3, 4))),
            rows: 4, Limit);

        controller = Controller(Limit);
        AssertRefusal(
            await Assert.ThrowsAsync<DataGridBulkActionLimitException>(() => controller.GetSelectedListDTOsAsync(Selected(1, 2, 3, 4))),
            rows: 4, Limit);
    }

    [Fact]
    public async Task The_secure_controller_loads_nothing_without_read_access()
    {
        Assert.Empty(await Controller(Limit, read: false).GetSelectedEntitiesAsync(Selected(1, 2, 3, 4)));
        Assert.Empty(commands.Sql);
    }

    [Fact]
    public async Task Skipping_the_secure_controllers_access_check_does_not_skip_the_limit()
    {
        var controller = Controller(Limit, read: false);

        Assert.Equal(3, (await controller.GetSelectedEntitiesAsync(Selected(1, 2, 3), skipAuthentication: true)).Count);
        await Assert.ThrowsAsync<DataGridBulkActionLimitException>(() =>
            controller.GetSelectedEntitiesAsync(Selected(1, 2, 3, 4), skipAuthentication: true));
    }

    // Most endpoints load the selection outside their try. Without the filter the refusal would be a 500.
    [Fact]
    public async Task A_controller_answers_a_refusal_it_does_not_catch_with_a_400_and_its_message()
    {
        using var server = Server(Limit);
        using var client = server.CreateClient();

        using var allowed = await client.PostAsJsonAsync("/bulk-action-limit/uncaught", Selected(1, 2, 3));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(3, await allowed.Content.ReadFromJsonAsync<int>(TestContext.Current.CancellationToken));

        using var refused = await client.PostAsJsonAsync("/bulk-action-limit/uncaught", Selected(1, 2, 3, 4));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var body = await refused.Content.ReadFromJsonAsync<ShiftEntityResponse<object>>(TestContext.Current.CancellationToken);
        Assert.Equal("Bulk Action Limit Exceeded", body?.Message?.Title);
        Assert.Equal("4 records are selected. One action can take at most 3. Please select fewer records.", body?.Message?.Body);
    }

    // The filter handles only the refusal. Any other uncaught exception behaves as it did before.
    [Fact]
    public async Task The_filter_leaves_other_exceptions_alone()
    {
        using var server = Server(Limit);
        using var client = server.CreateClient();

        var thrown = await Assert.ThrowsAsync<ShiftEntityException>(() =>
            client.PostAsJsonAsync("/bulk-action-limit/other", Selected(1)));

        Assert.IsNotType<DataGridBulkActionLimitException>(thrown);
    }

    private static readonly ShiftEntityCrudHandler<IWidgetRepository, Widget, WidgetListDTO, WidgetDTO> Handler = new();

    private static SelectStateDTO<WidgetListDTO> Selected(params int[] ids)
        => new() { Items = ids.Select(x => new WidgetListDTO { ID = x.ToString() }).ToList() };

    private async Task<int> Count(Loader loader, double? limit, SelectStateDTO<WidgetListDTO> selection)
    {
        var http = Http(limit);

        return loader switch
        {
            Loader.EntitiesByIds => (await Handler.GetSelectedEntitiesAsync(http, selection)).Count,
            Loader.ListDTOsByIds => (await Handler.GetSelectedListDTOsAsync(http, selection)).Count,
            Loader.EntitiesByOData => (await Handler.GetSelectedEntitiesAsync(http, OData(http, selection))).Count,
            Loader.ListDTOsByOData => (await Handler.GetSelectedListDTOsAsync(http, OData(http, selection))).Count,
            _ => throw new ArgumentOutOfRangeException(nameof(loader)),
        };
    }

    // The OData overloads take all rows, or all rows of a filter.
    private static ODataQueryOptions<WidgetListDTO> OData(HttpContext http, SelectStateDTO<WidgetListDTO> selection)
    {
        Assert.True(selection.All);

        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<WidgetListDTO>("ListDTOs");

        if (selection.Filter is not null)
            http.Request.QueryString = QueryString.Create("$filter", selection.Filter);

        return new ODataQueryOptions<WidgetListDTO>(new ODataQueryContext(builder.GetEdmModel(), typeof(WidgetListDTO), new()), http.Request);
    }

    private async Task<DataGridBulkActionLimitException> Refused(Loader loader, double? limit, SelectStateDTO<WidgetListDTO> selection)
    {
        commands.Sql.Clear();

        return await Assert.ThrowsAsync<DataGridBulkActionLimitException>(() => Count(loader, limit, selection));
    }

    private void AssertRefusal(DataGridBulkActionLimitException refusal, int rows, int limit)
    {
        Assert.Equal(400, refusal.HttpStatusCode);
        Assert.Equal(rows, refusal.RowCount);
        Assert.Equal(limit, refusal.Limit);

        // One COUNT ran, and no row was read.
        Assert.True(IsCount(Assert.Single(commands.Sql)));
        commands.Sql.Clear();
    }

    private static bool IsCount(string sql) => sql.Contains("COUNT(*)", StringComparison.OrdinalIgnoreCase);

    private BulkActionLimitTestController Controller(double? limit, bool read = true)
        => new() { ControllerContext = new ControllerContext { HttpContext = Http(limit, read) } };

    private HttpContext Http(double? limit, bool read = true)
    {
        var services = new ServiceCollection();
        services.AddControllers().AddShiftEntityWeb();
        Register(services, limit, read);

        return new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
    }

    private TestServer Server(double? limit)
        => new(new WebHostBuilder().ConfigureServices(services =>
        {
            services.AddRouting();
            services.AddControllers().AddApplicationPart(typeof(BulkActionLimitTestController).Assembly).AddShiftEntityWeb();
            Register(services, limit, read: true);
        }).Configure(app =>
        {
            app.UseRouting();
            app.UseEndpoints(endpoints => endpoints.MapControllers());
        }));

    private void Register(IServiceCollection services, double? limit, bool read)
    {
        var builder = new TypeAuthContextBuilder().AddActionTree<GeneralActionTree>().AddActionTree<WidgetActions>();

        if (limit is not null)
            builder.AddAccessTree(DataGridBulkActionLimitTests.Grant(limit.Value));

        if (read)
        {
            builder.AddAccessTree(JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                [nameof(WidgetActions)] = new Dictionary<string, object> { [nameof(WidgetActions.Widgets)] = new[] { Access.Read } },
            }));
        }

        var repository = Substitute.For<IWidgetRepository>();
        var entities = db.Rows.Where(x => !x.OutOfReach).Select(x => new Widget { ID = x.ID, IsDeleted = x.Deleted, Label = x.Label });
        repository.GetIQueryable(null, null, Arg.Any<bool>(), Arg.Any<bool>()).Returns(ValueTask.FromResult(entities));
        repository.OdataList(Arg.Any<IQueryable<Widget>>()).Returns(call => ValueTask.FromResult(
            call.Arg<IQueryable<Widget>>().Select(x => new WidgetListDTO { ID = x.ID.ToString(), IsDeleted = x.IsDeleted, Label = x.Label })));

        services.AddSingleton<ITypeAuthService>(builder.Build()).AddSingleton(repository);
    }

    public interface IWidgetRepository : IShiftRepositoryAsync<Widget, WidgetListDTO, WidgetDTO>,
        IShiftRepositoryWithOptions<Widget, WidgetListDTO, WidgetDTO>;

    [ActionTree("Widgets", "Widgets")]
    public class WidgetActions
    {
        public readonly static ReadWriteDeleteAction Widgets = new("Widgets");
    }

    public sealed class Widget : ShiftEntity<Widget>
    {
        public string? Label { get; set; }
    }

    public sealed class WidgetListDTO : ShiftEntityListDTO
    {
        public override string? ID { get; set; }
        public string? Label { get; set; }
    }

    public sealed class WidgetDTO : ShiftEntityViewAndUpsertDTO
    {
        public override string? ID { get; set; }
    }

    private sealed class Store(DbContextOptions<Store> options) : DbContext(options)
    {
        public DbSet<Row> Rows => Set<Row>();
    }

    private sealed class Row
    {
        public long ID { get; set; }
        public string Label { get; set; } = "";
        public bool Deleted { get; set; }
        public bool OutOfReach { get; set; }
    }

    private sealed class Commands : DbCommandInterceptor
    {
        public List<string> Sql { get; } = [];

        // Runs once on the connection, just before the first query that isn't a COUNT: another request's insert.
        public string? BeforeFirstLoad { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (BeforeFirstLoad is not null && !IsCount(command.CommandText))
            {
                using var insert = command.Connection!.CreateCommand();
                insert.CommandText = BeforeFirstLoad;
                BeforeFirstLoad = null;
                insert.ExecuteNonQuery();
            }

            Sql.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}

/// <summary>
/// An endpoint that loads the selection outside any try, as most endpoints that call GetSelected… do.
/// </summary>
[Route("bulk-action-limit")]
public sealed class BulkActionLimitTestController()
    : ShiftEntitySecureControllerAsync<BulkActionSelectionTests.IWidgetRepository, BulkActionSelectionTests.Widget,
        BulkActionSelectionTests.WidgetListDTO, BulkActionSelectionTests.WidgetDTO>(BulkActionSelectionTests.WidgetActions.Widgets)
{
    [HttpPost("uncaught")]
    public async Task<IActionResult> Uncaught([FromBody] SelectStateDTO<BulkActionSelectionTests.WidgetListDTO> selection)
        => Ok((await GetSelectedEntitiesAsync(selection)).Count);

    [HttpPost("other")]
    public IActionResult Other([FromBody] SelectStateDTO<BulkActionSelectionTests.WidgetListDTO> selection)
        => throw new ShiftEntityException(new Message("Conflict"), 409);
}

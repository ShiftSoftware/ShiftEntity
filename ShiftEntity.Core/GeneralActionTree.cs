namespace ShiftSoftware.ShiftEntity.Core;

using ShiftSoftware.TypeAuth.Core;
using ShiftSoftware.TypeAuth.Core.Actions;

[ActionTree("General", "General Actions")]
public class GeneralActionTree
{
    public readonly static BooleanAction DataGridExport = new("Data Grid Export", null);
    public readonly static DecimalAction DataGridMaxTop = new("Data Grid Max Top", null, 5, int.MaxValue);

    /// <summary>
    /// The most selected rows one data grid action can take, such as a ShiftList action button that changes or exports
    /// the selected rows.
    /// </summary>
    /// <remarks>
    /// Every GetSelectedEntitiesAsync and GetSelectedListDTOsAsync of ShiftEntity.Web enforces it, and no endpoint can
    /// turn it off. The rows are counted in the database before any row is loaded. A user without this grant gets 5.
    /// 0 allows no row. It is a limit, not a permission: the endpoint still checks its own access. The limit for
    /// reading rows is <see cref="DataGridMaxTop"/>, a separate grant. The saved access trees hold this field's name,
    /// so renaming it drops every grant. Register this tree on the API and on the web app: where it isn't registered,
    /// everyone gets 5, administrators included. On the server a missing ITypeAuthService refuses every selection.
    /// </remarks>
    public readonly static DecimalAction DataGridBulkActionLimit = new("Data Grid Bulk Action Limit", null, 5, int.MaxValue);
}
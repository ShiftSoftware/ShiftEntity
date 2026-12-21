using ShiftSoftware.ShiftEntity.Model;
using ShiftSoftware.TypeAuth.Core;
using System;
using System.Globalization;

namespace ShiftSoftware.ShiftEntity.Core;

/// <summary>
/// Reads and enforces <see cref="GeneralActionTree.DataGridBulkActionLimit"/>, on the server and in the browser.
/// </summary>
public static class DataGridBulkActionLimitExtensions
{
    /// <summary>
    /// The most selected rows the user can take in one data grid action, or 0 when the user can take none.
    /// </summary>
    public static int GetDataGridBulkActionLimit(this ITypeAuthService typeAuth)
    {
        var action = GeneralActionTree.DataGridBulkActionLimit;

        var value = typeAuth.AccessValue(action) ?? decimal.Parse(action.MinimumAccess!, CultureInfo.InvariantCulture);

        return (int)Math.Clamp(Math.Floor(value), 0, int.MaxValue);
    }

    /// <summary>
    /// Refuses a data grid action that takes more rows than the user can take in one action.
    /// </summary>
    /// <param name="typeAuth">The access of the user who runs the action.</param>
    /// <param name="rowCount">The rows the action takes, counted on the server.</param>
    /// <exception cref="DataGridBulkActionLimitException">400, when <paramref name="rowCount"/> is over the limit.</exception>
    public static void EnsureDataGridBulkActionLimit(this ITypeAuthService typeAuth, int rowCount)
    {
        var limit = typeAuth.GetDataGridBulkActionLimit();

        if (rowCount > limit)
            throw new DataGridBulkActionLimitException(rowCount, limit);
    }
}

/// <summary>
/// The refusal of a data grid action that takes more selected rows than <see cref="GeneralActionTree.DataGridBulkActionLimit"/>
/// allows the user. It is a 400. Code that catches <see cref="ShiftEntityException"/> catches it too, and ShiftEntity.Web
/// controllers answer it with its message when the endpoint doesn't catch it.
/// </summary>
public class DataGridBulkActionLimitException : ShiftEntityException
{
    /// <summary>The selected rows, counted on the server.</summary>
    public int RowCount { get; }

    /// <summary>The most rows the user can take in one action.</summary>
    public int Limit { get; }

    public DataGridBulkActionLimitException(int rowCount, int limit)
        : base(new Message(
            "Bulk Action Limit Exceeded",
            $"{rowCount} records are selected. One action can take at most {limit}. Please select fewer records."
        ), (int)System.Net.HttpStatusCode.BadRequest)
    {
        RowCount = rowCount;
        Limit = limit;
    }
}

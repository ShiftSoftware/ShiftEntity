using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ShiftSoftware.ShiftEntity.Core;
using ShiftSoftware.ShiftEntity.Model;

namespace ShiftSoftware.ShiftEntity.Web;

/// <summary>
/// Answers a <see cref="DataGridBulkActionLimitException"/> that an action didn't catch with its 400 and message,
/// instead of a 500. <see cref="ShiftEntityControllerBase{Repository, Entity, ListDTO, ViewAndUpsertDTO}"/> carries it,
/// so every ShiftEntity controller has it without host code. Any other exception is left alone.
/// </summary>
/// <remarks>Minimal API endpoints don't run MVC filters, so they catch the refusal themselves.</remarks>
public sealed class DataGridBulkActionLimitExceptionFilter : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not DataGridBulkActionLimitException ex)
            return;

        context.Result = new ObjectResult(new ShiftEntityResponse<object>
        {
            Message = ex.Message,
            Additional = ex.AdditionalData,
        })
        {
            StatusCode = ex.HttpStatusCode,
        };

        context.ExceptionHandled = true;
    }
}

namespace ShiftSoftware.ShiftEntity.Model.Validation;

/// <summary>
/// A request body that ShiftEntity's minimal API validation checks: every argument of an endpoint that implements it is
/// validated with its DataAnnotations before the handler runs, and a failure answers 400 with the same
/// <see cref="ShiftEntityResponse{T}"/> body the controller pipeline produces. Every view and upsert DTO implements it;
/// any other request type opts in by implementing it too.
/// </summary>
public interface IShiftEntityValidatable
{
}

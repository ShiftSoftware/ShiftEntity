using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using ShiftSoftware.ShiftEntity.Model;
using ShiftSoftware.ShiftEntity.Model.Dtos;
using ShiftSoftware.ShiftEntity.Model.Validation;
using ShiftSoftware.ShiftEntity.Web.Endpoints;
using System.ComponentModel.DataAnnotations;
using Xunit;

namespace ShiftSoftware.ShiftEntity.Tests.Web;

/// <summary>
/// The minimal API validation filter checks every argument that implements <see cref="IShiftEntityValidatable"/>:
/// the view and upsert DTOs, as before, and any other request type that opts in. Anything else passes untouched.
/// </summary>
public class ValidationEndpointFilterTests
{
    [Fact]
    public async Task An_upsert_DTO_is_still_checked()
    {
        var result = await RunAsync(new ProductDTO());

        AssertRefused(result, nameof(ProductDTO.Name));
    }

    [Fact]
    public async Task A_request_that_opts_in_is_checked_with_the_same_answer()
    {
        var result = await RunAsync(new SignInBody());

        AssertRefused(result, nameof(SignInBody.Identifier));
    }

    [Fact]
    public async Task A_valid_request_reaches_the_handler()
    {
        var result = await RunAsync(new SignInBody { Identifier = "+15550100" });

        Assert.Equal("handled", result);
    }

    [Fact]
    public async Task A_type_that_does_not_opt_in_is_not_checked()
    {
        var result = await RunAsync(new PlainBody());

        Assert.Equal("handled", result);
    }

    private static async Task<object?> RunAsync(object argument)
    {
        var context = new DefaultEndpointFilterInvocationContext(new DefaultHttpContext(), argument);

        return await new ShiftEntityValidationEndpointFilter().InvokeAsync(context, _ => ValueTask.FromResult<object?>("handled"));
    }

    private static void AssertRefused(object? result, string member)
    {
        var json = Assert.IsType<JsonHttpResult<ShiftEntityResponse<object>>>(result);

        Assert.Equal(400, json.StatusCode);
        Assert.Equal(member, Assert.Single(json.Value!.Message!.SubMessages!).For);
    }

    private sealed class ProductDTO : ShiftEntityViewAndUpsertDTO
    {
        public override string? ID { get; set; }

        [Required]
        public string? Name { get; set; }
    }

    private sealed class SignInBody : IShiftEntityValidatable
    {
        [Required]
        public string? Identifier { get; set; }
    }

    private sealed class PlainBody
    {
        [Required]
        public string? Identifier { get; set; }
    }
}

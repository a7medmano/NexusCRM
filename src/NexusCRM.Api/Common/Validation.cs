using System.ComponentModel.DataAnnotations;

namespace NexusCRM.Api.Common;

public static class Validation
{
    /// <summary>
    /// Validates a DTO with its DataAnnotations and turns the failures into the RFC 7807 shape
    /// the contract promises: 400 with an <c>errors</c> map keyed by camelCase field name.
    /// </summary>
    public static IResult? Validate<T>(T model, HttpContext httpContext)
    {
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(model!, new ValidationContext(model!), results, validateAllProperties: true))
        {
            return null;
        }

        var errors = results
            .SelectMany(result => (result.MemberNames.Any() ? result.MemberNames : [string.Empty])
                .Select(member => new { Field = ToCamelCase(member), Message = result.ErrorMessage ?? "Invalid value." }))
            .GroupBy(entry => entry.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Message).ToArray());

        httpContext.Items[ProblemCodes.ItemKey] = ProblemCodes.ValidationFailed;

        return Results.ValidationProblem(
            errors,
            title: "One or more validation errors occurred.",
            type: ProblemCodes.Type(ProblemCodes.ValidationFailed),
            statusCode: StatusCodes.Status400BadRequest);
    }

    private static string ToCamelCase(string value) =>
        string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];
}

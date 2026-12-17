using System.ComponentModel.DataAnnotations;

namespace ISKOTrack.Models;

// Model-level checks for the profile dropdowns, so a direct form post with a value
// that is not in the list fails validation too. The lists themselves live in FormRules,
// which the Razor dropdowns also use.
public static class ProfileOptions
{
    public static IReadOnlyList<string> Campuses => FormRules.Campuses;

    public static IReadOnlyList<string> Colleges { get; } =
        FormRules.Colleges.Select(college => college.Code).ToArray();

    public static IReadOnlyList<string> IncomeBrackets => FormRules.IncomeBrackets;

    public static ValidationResult? Campus(string? value) =>
        Check(value, Campuses, "Select a campus from the list.");

    public static ValidationResult? College(string? value) =>
        Check(value, Colleges, "Select a college from the list.");

    public static ValidationResult? Income(string? value) =>
        Check(value, IncomeBrackets, "Select an annual household income bracket.");

    private static ValidationResult? Check(string? value, IReadOnlyList<string> list, string error) =>
        string.IsNullOrEmpty(value) || list.Contains(value) ? ValidationResult.Success : new ValidationResult(error);

    public static ValidationResult? Grade(decimal value) =>
        decimal.Round(value, 2) == value ? ValidationResult.Success :
            new ValidationResult("Enter a GWA with at most two decimal places.");
}

using System.ComponentModel.DataAnnotations;

namespace ISKOTrack.Models;

// Shared by the Razor dropdowns and validation of direct form submissions.
public static class ProfileOptions
{
    public static IReadOnlyList<string> Campuses { get; } = new[]
    {
        "Sta. Mesa", "Bataan", "Biñan", "Bansud", "Calauan",
        "Lopez", "Maragondon", "Mulanay", "Parañaque",
        "Pulilan", "Quezon City", "Ragay", "Sablayan", "San Juan",
        "San Pedro", "Santa Maria", "Santa Rosa", "Santo Tomas",
        "Taguig", "Unisan"
    };

    public static IReadOnlyList<string> Colleges { get; } = new[]
    {
        "CAF", "CAL", "CADBE", "CBA", "CCIS", "CEA", "CE", "COC",
        "COED", "CHK", "CL", "CPSPA", "CS", "CSSD", "CTHTM", "ITECH"
    };

    // Annual household income in whole pesos.
    public static IReadOnlyList<string> IncomeBrackets { get; } = new[]
    {
        "Below PHP 100,000", "PHP 100,000 - 149,999", "PHP 150,000 - 300,000",
        "PHP 300,001 - 500,000", "Above PHP 500,000"
    };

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

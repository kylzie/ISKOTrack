using System.ComponentModel.DataAnnotations;
using ISKOTrack.Models;
using ISKOTrack.Areas.Identity.Pages.Account;
using NUnit.Framework;

namespace ISKOTrack.Tests;

public class ValidationTests
{
    private static bool IsValid(object model) =>
        Validator.TryValidateObject(model, new ValidationContext(model), new List<ValidationResult>(), true);

    private static StudentProfile Example() => new()
    {
        UserId = "student", StudentNumber = "2025-04611-MN-0",
        Campus = "Sta. Mesa", College = "CCIS", Program = "BSIT",
        YearLevel = 2, Gwa = 1.50m, IncomeBracket = "Below PHP 100,000"
    };

    [TestCase("2025-04611-MN-0", true)]
    [TestCase("2025-04611-mn-0", true)]
    [TestCase("2025-4611-MN-0", false)]
    [TestCase("2025-04611-12-0", false)]
    [TestCase("", false)]
    public void StudentNumberFormat(string number, bool expected)
    {
        var profile = Example();
        profile.StudentNumber = number;

        var actual = IsValid(profile);

        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(5, true)]
    [TestCase(6, false)]
    public void YearLevelBoundaries(int year, bool expected)
    {
        var profile = Example();
        profile.YearLevel = year;

        var actual = IsValid(profile);

        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase(0.99, false)]
    [TestCase(1, true)]
    [TestCase(1.235, false)]
    [TestCase(5, true)]
    [TestCase(5.01, false)]
    public void GradeBoundaries(double grade, bool expected)
    {
        var profile = Example();
        profile.Gwa = (decimal)grade;

        var actual = IsValid(profile);

        Assert.That(actual, Is.EqualTo(expected));
    }


    [TestCase(0, false)]
    [TestCase(100, true)]
    [TestCase(101, false)]
    public void ProgramBoundaries(int length, bool expected)
    {
        var profile = Example();
        profile.Program = new string('A', length);

        var actual = IsValid(profile);

        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase("Taguig", "CEA", "PHP 150,000 - 300,000", true)]
    [TestCase("Quezon City", "CSSD", "Below PHP 100,000", true)]
    [TestCase("Unknown", "CCIS", "Below PHP 100,000", false)]
    [TestCase("Taguig", "XXX", "Below PHP 100,000", false)]
    [TestCase("Taguig", "CCIS", "any", false)]
    public void ProfileChoices(string campus, string college, string bracket, bool expected)
    {
        var profile = Example();
        profile.Campus = campus;
        profile.College = college;
        profile.IncomeBracket = bracket;

        var actual = IsValid(profile);

        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase("María-José", "M.", "Cruz", true)]
    [TestCase("", "", "Cruz", false)]
    [TestCase("Ana3", "", "Cruz", false)]
    [TestCase("Ana", "M@", "Cruz", false)]
    [TestCase("Ana", "", "...", false)]
    [TestCase("Ana", "", "De Vera", true)]
    public void RegistrationName(string first, string middle, string last, bool expected)
    {
        var input = new RegisterModel.InputModel {
            FirstName = first, MiddleName = middle, LastName = last, Email = "ana@gmail.com",
            PupWebmail = "ana@iskolarngbayan.pup.edu.ph", StudentNumber = "2025-12345-MN-0",
            Password = "Example1!", ConfirmPassword = "Example1!", AgreeToPrivacy = true
        };

        var actual = IsValid(input);

        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase(49, true)]
    [TestCase(50, false)]
    public void FullNameIncludesSeparator(int lastLength, bool expected)
    {
        var input = new RegisterModel.InputModel {
            FirstName = new string('A', 50), LastName = new string('B', lastLength),
            Email = "ana@gmail.com",
            PupWebmail = "ana@iskolarngbayan.pup.edu.ph", StudentNumber = "2025-12345-MN-0", Password = "Example1!", ConfirmPassword = "Example1!", AgreeToPrivacy = true
        };

        var actual = IsValid(input);

        Assert.That(actual, Is.EqualTo(expected));
    }
}

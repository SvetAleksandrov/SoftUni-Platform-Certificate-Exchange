
namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.ComponentModel.DataAnnotations;
using SoftUni_Platform_Certificate_Exchange.Helpers;
using SoftUni_Platform_Certificate_Exchange.Models;
using SoftUni_Platform_Certificate_Exchange.Services;
using SoftUni_Platform_Certificate_Exchange.ViewModels;
using Xunit;

public class FinalValidationTests
{
    // Изпълнява Data Annotations проверките на ViewModel
    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            results,
            validateAllProperties: true);

        return results;
    }

    // Проверяваме обработката на null и интервали
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("  example.com  ", "example.com")]
    [InlineData("Alpha Beta", "Alpha Beta")]
    public void Search_NormalizesInput(
        string? input, string expected)
    {
        Assert.Equal(expected, FilterInputHelper.Search(input));
    }

    // Неразрешени Group By стойности се отхвърлят
    [Theory]
    [InlineData("STATUS", "status")]
    [InlineData(" organization ", "organization")]
    [InlineData("invalid", "none")]
    [InlineData(null, "none")]
    [InlineData("", "none")]
    public void GroupBy_AcceptsOnlyAllowedOptions(
        string? input, string expected)
    {
        var result = FilterInputHelper.Option(
            input, "none",
            "none", "status", "organization");

        Assert.Equal(expected, result);
    }

    // Неразрешени Sort стойности се заменят с default
    [Theory]
    [InlineData("SUBMITTED_ASC", "submitted_asc")]
    [InlineData("invalid", "submitted_desc")]
    [InlineData(null, "submitted_desc")]
    public void Sort_AcceptsOnlyAllowedOptions(
        string? input, string expected)
    {
        var result = FilterInputHelper.Option(
            input, "submitted_desc",
            "submitted_asc", "submitted_desc");

        Assert.Equal(expected, result);
    }

    // При Rejected коментарът е задължителен
    [Fact]
    public void Rejected_WithoutComment_IsInvalid()
    {
        var model = new CertificateReviewViewModel
        {
            CertificateSubmissionId = 101,
            Decision = CertificateReviewDecision.Rejected,
            Comment = " "
        };

        Assert.NotEmpty(Validate(model));
    }

    // При Approved коментарът е опционален
    [Fact]
    public void Approved_WithoutComment_IsValid()
    {
        var model = new CertificateReviewViewModel
        {
            CertificateSubmissionId = 101,
            Decision = CertificateReviewDecision.Approved
        };

        Assert.Empty(Validate(model));
    }

    // Не допускаме празно решение
    [Fact]
    public void Review_WithoutDecision_IsInvalid()
    {
        var model = new CertificateReviewViewModel
        {
            CertificateSubmissionId = 101,
            Decision = null
        };

        Assert.NotEmpty(Validate(model));
    }

    // Описанието има ограничение до 500 символа
    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void Description_Has500CharacterLimit(
        int length, bool expectedValid)
    {
        var model = new CertificateEditViewModel
        {
            Id = 101,
            Description = new string('A', length)
        };

        Assert.Equal(expectedValid, Validate(model).Count == 0);
    }

    // Паролата трябва да има поне 12 символа
    [Theory]
    [InlineData("12345678901", false)]
    [InlineData("123456789012", true)]
    public void Password_MinimumLength(
        string password, bool expectedValid)
    {
        var model = new ChangePasswordViewModel
        {
            CurrentPassword = "OldPassword123!",
            NewPassword = password,
            ConfirmPassword = password
        };

        Assert.Equal(expectedValid, Validate(model).Count == 0);
    }

    // Потвърждението трябва да съвпада с новата парола
    [Fact]
    public void Password_Mismatch_IsInvalid()
    {
        var model = new ChangePasswordViewModel
        {
            CurrentPassword = "OldPassword123!",
            NewPassword = "NewPassword123!",
            ConfirmPassword = "OtherPassword123!"
        };

        Assert.NotEmpty(Validate(model));
    }

    // Генерираните временни пароли отговарят на формата
    [Fact]
    public void TemporaryPassword_HasRequiredCharacterTypes()
    {
        const string symbols = "!@#$%*-_";

        // Проверяваме многократно заради случайния генератор
        for (int i = 0; i < 20; i++)
        {
            var password = TemporaryPasswordGenerator.Generate();

            Assert.Equal(20, password.Length);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsDigit);
            Assert.Contains(password, c => symbols.Contains(c));
        }
    }

    // Невалиден имейл не преминава Login validation
    [Fact]
    public void Login_InvalidEmail_IsRejected()
    {
        var model = new LoginViewModel
        {
            Email = "not-an-email",
            Password = "ExamplePassword123!"
        };

        Assert.NotEmpty(Validate(model));
    }
}

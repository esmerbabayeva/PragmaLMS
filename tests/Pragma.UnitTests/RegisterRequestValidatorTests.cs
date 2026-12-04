using Pragma.Application.Common;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.Validators.Auth;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.UnitTests;

public class RegisterRequestValidatorTests
{
    private static readonly string RuntimeValidPassword = $"TestDef!{Guid.NewGuid():N}1a";
    private readonly RegisterRequestValidator _validator = new();

    [Fact]
    public void Validate_ValidStudent_NoRole_NoConfirmPassword_ReturnsValid()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: RuntimeValidPassword
        );

        var result = _validator.Validate(dto);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_ValidStudent_WithRoleStudent_ReturnsValid()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: RuntimeValidPassword,
            ConfirmPassword: RuntimeValidPassword,
            Role: UserRoles.Student
        );

        var result = _validator.Validate(dto);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Theory]
    [InlineData("Student")]
    [InlineData("Instructor")]
    [InlineData("instructor")]
    public void Validate_PublicRegistrationRole_IsValid(string role)
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: RuntimeValidPassword,
            Role: role
        );

        var result = _validator.Validate(dto);

        Assert.DoesNotContain(result.Errors, e => e.PropertyName == nameof(RegisterRequestDto.Role));
    }

    [Theory]
    [InlineData("Teacher")]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    [InlineData("SuperAdmin")]
    public void Validate_PrivilegedRole_ReturnsInvalidWithClearMessage(string attemptedRole)
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: RuntimeValidPassword,
            Role: attemptedRole
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        var roleError = Assert.Single(result.Errors, e => e.PropertyName == nameof(RegisterRequestDto.Role));
        Assert.Equal("İctimai qeydiyyat yalnız 'Student' və ya 'Instructor' rolunu qəbul edir.", roleError.ErrorMessage);
    }

    [Fact]
    public void Validate_PasswordTooShort_ReturnsMinLengthError()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: "Pass1!" // 6 chars (less than 8)
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == PasswordPolicy.MessageMinLength);
    }

    [Fact]
    public void Validate_PasswordMissingUppercase_ReturnsUppercaseError()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: $"noupper!{Guid.NewGuid():N}1".ToLowerInvariant()
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == PasswordPolicy.MessageUppercase);
    }

    [Fact]
    public void Validate_PasswordMissingLowercase_ReturnsLowercaseError()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: $"NOLOWER!{Guid.NewGuid():N}1".ToUpperInvariant()
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == PasswordPolicy.MessageLowercase);
    }

    [Fact]
    public void Validate_PasswordMissingDigit_ReturnsDigitError()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: "Password!!!"
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == PasswordPolicy.MessageDigit);
    }

    [Fact]
    public void Validate_PasswordMissingSpecialChar_ReturnsSpecialCharError()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: $"NoSpecial{Guid.NewGuid():N}1A"
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == PasswordPolicy.MessageSpecialChar);
    }

    [Fact]
    public void Validate_PasswordMultipleViolations_ReturnsAllViolationsTogether()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: "pass" // < 8 chars, no uppercase, no digit, no symbol
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        var passwordErrors = result.Errors.Where(e => e.PropertyName == nameof(RegisterRequestDto.Password)).Select(e => e.ErrorMessage).ToList();

        Assert.Contains(PasswordPolicy.MessageMinLength, passwordErrors);
        Assert.Contains(PasswordPolicy.MessageUppercase, passwordErrors);
        Assert.Contains(PasswordPolicy.MessageDigit, passwordErrors);
        Assert.Contains(PasswordPolicy.MessageSpecialChar, passwordErrors);
        Assert.True(passwordErrors.Count >= 4);
    }

    [Fact]
    public void Validate_ConfirmPasswordMismatch_ReturnsMismatchError()
    {
        var dto = new RegisterRequestDto(
            FirstName: "Murad",
            LastName: "Hüseynov",
            Email: "murad@pragma.az",
            Password: RuntimeValidPassword,
            ConfirmPassword: $"DiffPw!{Guid.NewGuid():N}1a"
        );

        var result = _validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequestDto.ConfirmPassword));
    }

    [Fact]
    public void PasswordPolicy_ValidateHelper_ReturnsExpectedErrors()
    {
        var errors = PasswordPolicy.Validate("weak");

        Assert.Contains(PasswordPolicy.MessageMinLength, errors);
        Assert.Contains(PasswordPolicy.MessageUppercase, errors);
        Assert.Contains(PasswordPolicy.MessageDigit, errors);
        Assert.Contains(PasswordPolicy.MessageSpecialChar, errors);

        var validErrors = PasswordPolicy.Validate("StrongP@ssw0rd");
        Assert.Empty(validErrors);
    }
}

namespace Pragma.Application.Common;

/// <summary>
/// Biznes xətasının təsviri üçün dəyər tipi (Value Object).
/// </summary>
public record Error(string Code, string Message, ErrorType Type = ErrorType.Failure)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);
    public static readonly Error NullValue = new("Error.NullValue", "Tələb olunan dəyər boşdur (null).", ErrorType.Validation);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error NotFound(string message) => new("General.NotFound", message, ErrorType.NotFound);

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);
    public static Error Validation(string message) => new("Validation.Error", message, ErrorType.Validation);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static Error Conflict(string message) => new("General.Conflict", message, ErrorType.Conflict);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);
    public static Error Unauthorized(string message) => new("Auth.Unauthorized", message, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
    public static Error Forbidden(string message) => new("Auth.Forbidden", message, ErrorType.Forbidden);

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);
    public static Error Failure(string message) => new("General.Failure", message, ErrorType.Failure);

    public static Error TooManyRequests(string code, string message) => new(code, message, ErrorType.TooManyRequests);

    public static Error PaymentRequired(string code, string message) => new(code, message, ErrorType.PaymentRequired);

    public static Error ServiceUnavailable(string code, string message) => new(code, message, ErrorType.ServiceUnavailable);

    public IReadOnlyDictionary<string, object?> Metadata { get; init; } = new Dictionary<string, object?>();

    public Error WithMetadata(string key, object? value) =>
        this with { Metadata = new Dictionary<string, object?>(Metadata) { [key] = value } };

    public virtual bool Equals(Error? other) =>
        other is not null && Code == other.Code && Message == other.Message && Type == other.Type;

    public override int GetHashCode() => HashCode.Combine(Code, Message, Type);
}

public enum ErrorType
{
    Failure = 1,
    Validation = 2,
    NotFound = 3,
    Conflict = 4,
    Unauthorized = 5,
    Forbidden = 6,
    TooManyRequests = 7,
    PaymentRequired = 8,
    ServiceUnavailable = 9
}

using FluentValidation;
using Pragma.Application.DTOs.Courses;

namespace Pragma.Application.Validators.Courses;

public class CreateCourseValidator : AbstractValidator<CreateCourseDto>
{
    public CreateCourseValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Kursun adı mütləq daxil edilməlidir.")
            .MaximumLength(200).WithMessage("Kursun adı 200 simvoldan çox ola bilməz.");

        RuleFor(x => x.CategoryId)
            .NotEmpty().WithMessage("Kateqoriya mütləq seçilməlidir.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Qiymət mənfi ola bilməz.");

        RuleFor(x => x.Level)
            .IsInEnum().WithMessage("Kurs səviyyəsi düzgün seçilməyib.");

        RuleFor(x => x.DeliveryMode)
            .IsInEnum().WithMessage("Tədris modeli düzgün seçilməyib.");

        RuleFor(x => x.ThumbnailUrl)
            .Must(u => string.IsNullOrWhiteSpace(u) || (Uri.TryCreate(u.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
            .WithMessage("Şəkil linki etibarlı http və ya https formatında olmalıdır.");
    }
}

public class UpdateCourseValidator : AbstractValidator<UpdateCourseDto>
{
    public UpdateCourseValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Kursun adı mütləq daxil edilməlidir.")
            .MaximumLength(200).WithMessage("Kursun adı 200 simvoldan çox ola bilməz.");

        RuleFor(x => x.CategoryId)
            .NotEmpty().WithMessage("Kateqoriya mütləq seçilməlidir.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Qiymət mənfi ola bilməz.");

        RuleFor(x => x.Level)
            .IsInEnum().WithMessage("Kurs səviyyəsi düzgün seçilməyib.");

        RuleFor(x => x.DeliveryMode)
            .IsInEnum().WithMessage("Tədris modeli düzgün seçilməyib.");

        RuleFor(x => x.Status)
            .IsInEnum().WithMessage("Kurs statusu düzgün seçilməyib.");

        RuleFor(x => x.ThumbnailUrl)
            .Must(u => string.IsNullOrWhiteSpace(u) || (Uri.TryCreate(u.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
            .WithMessage("Şəkil linki etibarlı http və ya https formatında olmalıdır.");
    }
}

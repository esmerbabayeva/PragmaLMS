using FluentValidation;
using Pragma.Application.DTOs.Announcements;

namespace Pragma.Application.Validators.Announcements;

public class CreateAnnouncementValidator : AbstractValidator<CreateAnnouncementDto>
{
    public CreateAnnouncementValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Elanın başlığı boş ola bilməz.")
            .MaximumLength(200).WithMessage("Elanın başlığı ən çox 200 simvol ola bilər.");

        RuleFor(x => x.Content)
            .NotEmpty().WithMessage("Elanın mətni boş ola bilməz.")
            .MaximumLength(4000).WithMessage("Elanın mətni ən çox 4000 simvol ola bilər.");
    }
}

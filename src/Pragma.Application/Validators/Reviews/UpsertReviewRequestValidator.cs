using FluentValidation;
using Pragma.Application.DTOs.Reviews;

namespace Pragma.Application.Validators.Reviews;

public class UpsertReviewRequestValidator : AbstractValidator<UpsertReviewRequestDto>
{
    public const int MaxCommentLength = 1000;

    public UpsertReviewRequestValidator()
    {
        RuleFor(x => x.Rating)
            .InclusiveBetween(1, 5).WithMessage("Reytinq 1 ilə 5 arasında olmalıdır.");

        RuleFor(x => x.Comment)
            .MaximumLength(MaxCommentLength).WithMessage($"Rəy maksimum {MaxCommentLength} simvol ola bilər.");
    }
}

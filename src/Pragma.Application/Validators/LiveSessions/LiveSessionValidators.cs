using FluentValidation;
using Pragma.Application.DTOs.LiveSession;

namespace Pragma.Application.Validators.LiveSessions;

public static class LiveSessionUrlValidator
{
    private static readonly string[] AllowedHosts = new[]
    {
        "youtube.com",
        "www.youtube.com",
        "youtu.be",
        "vimeo.com",
        "player.vimeo.com",
        "drive.google.com",
        "meet.google.com",
        "zoom.us",
        "daily.co",
        "meet.jit.si",
        "jit.si",
        "8x8.vc"
    };

    public static bool IsValidUrl(string? url, out string? errorMessage)
    {
        errorMessage = null;
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            errorMessage = "Keçid linki düzgün URL formatında deyil.";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            errorMessage = "Yalnız təhlükəsiz https:// protokolu ilə olan linklər qəbul edilir.";
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        var isAllowed = AllowedHosts.Any(allowed =>
            host == allowed || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase));

        if (!isAllowed)
        {
            errorMessage = "Link yalnız icazə verilən domenlərdən ola bilər (daily.co, zoom.us, meet.google.com, youtube.com, vimeo.com, drive.google.com, meet.jit.si).";
            return false;
        }

        return true;
    }
}

public class CreateLiveSessionValidator : AbstractValidator<CreateLiveSessionDto>
{
    internal static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    public CreateLiveSessionValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Kohort mütləq seçilməlidir.");

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Dərs başlığı mütləq daxil edilməlidir.")
            .MaximumLength(200).WithMessage("Dərs başlığı 200 simvoldan çox ola bilməz.");

        RuleFor(x => x.ScheduledStartUtc)
            .Must(start => EnsureUtc(start) >= DateTime.UtcNow.AddMinutes(-2))
            .WithMessage("Canlı dərs keçmiş vaxta planlaşdırıla bilməz.");

        RuleFor(x => x.DurationMinutes)
            .InclusiveBetween(15, 300).WithMessage("Dərsin müddəti 15 ilə 300 dəqiqə arasında olmalıdır.");

        RuleFor(x => x.MeetingUrl)
            .Must((dto, url) => LiveSessionUrlValidator.IsValidUrl(url, out _))
            .WithMessage(x =>
            {
                LiveSessionUrlValidator.IsValidUrl(x.MeetingUrl, out var error);
                return error ?? "Keçid linki yolverilməzdir.";
            });

        RuleFor(x => x.RecordingUrl)
            .Must((dto, url) => LiveSessionUrlValidator.IsValidUrl(url, out _))
            .WithMessage(x =>
            {
                LiveSessionUrlValidator.IsValidUrl(x.RecordingUrl, out var error);
                return error ?? "Video qeyd linki yolverilməzdir.";
            });
    }
}

public class UpdateLiveSessionValidator : AbstractValidator<UpdateLiveSessionDto>
{
    public UpdateLiveSessionValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Dərs başlığı mütləq daxil edilməlidir.")
            .MaximumLength(200).WithMessage("Dərs başlığı 200 simvoldan çox ola bilməz.");

        RuleFor(x => x.DurationMinutes)
            .InclusiveBetween(15, 300).WithMessage("Dərsin müddəti 15 ilə 300 dəqiqə arasında olmalıdır.");

        RuleFor(x => x.MeetingUrl)
            .Must((dto, url) => LiveSessionUrlValidator.IsValidUrl(url, out _))
            .WithMessage(x =>
            {
                LiveSessionUrlValidator.IsValidUrl(x.MeetingUrl, out var error);
                return error ?? "Keçid linki yolverilməzdir.";
            });

        RuleFor(x => x.RecordingUrl)
            .Must((dto, url) => LiveSessionUrlValidator.IsValidUrl(url, out _))
            .WithMessage(x =>
            {
                LiveSessionUrlValidator.IsValidUrl(x.RecordingUrl, out var error);
                return error ?? "Video qeyd linki yolverilməzdir.";
            });
    }
}

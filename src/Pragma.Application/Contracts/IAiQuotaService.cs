using Pragma.Application.DTOs.AiMentor;

namespace Pragma.Application.Contracts;

/// <summary>
/// Pulsuz tələbələr üçün gündəlik AI Mentor kvotası (Pro, Admin, Teacher, Instructor limitsizdir).
/// </summary>
public interface IAiQuotaService
{
    Task<AiQuotaDto> GetQuotaAsync(CancellationToken ct = default);

    /// <summary>Kvotadan bir sorğu ayırır; limit bitibsə false qaytarır.</summary>
    Task<bool> TryConsumeAsync(CancellationToken ct = default);

    /// <summary>AI cavabı alınmadıqda ayrılmış sorğunu geri qaytarır.</summary>
    void Refund();

    int DailyLimit { get; }
}

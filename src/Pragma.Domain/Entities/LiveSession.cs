using Pragma.Domain.Common;
using Pragma.Domain.Enums;

namespace Pragma.Domain.Entities;

/// <summary>
/// Kohort daxilində keçirilən canlı video dərs (Daily.co və ya xarici fallback).
/// </summary>
public class LiveSession : BaseEntity
{
    public Guid CohortId { get; set; }
    public Cohort? Cohort { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Dərsin planlaşdırılmış başlama vaxtı (UTC).
    /// </summary>
    public DateTime ScheduledStartUtc { get; set; }

    /// <summary>
    /// Dərsin davametmə müddəti (dəqiqə).
    /// </summary>
    public int DurationMinutes { get; set; } = 90;

    public LiveSessionStatus Status { get; set; } = LiveSessionStatus.Scheduled;

    public bool IsInstant { get; set; } = false;
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    public DateTime? LastHeartbeatUtc { get; set; }

    /// <summary>
    /// Daily.co video otağının unikal adı.
    /// </summary>
    public string? RoomName { get; set; }

    /// <summary>
    /// Video zəng otağının tam qoşulma linki.
    /// </summary>
    public string? MeetingUrl { get; set; }

    /// <summary>
    /// Daily.co qeydinin unikal identifikatoru.
    /// </summary>
    public string? RecordingId { get; set; }

    /// <summary>
    /// Xarici video qeyd linki (fallback rejimi üçün).
    /// </summary>
    public string? RecordingUrl { get; set; }
}

namespace Pragma.Application.DTOs.AiMentor;

public record AiChatTurnDto(
    string Role,
    string Content
);

public record AiAskRequestDto(
    string Question,
    List<AiChatTurnDto>? History = null
);

public record AiAskResponseDto(
    string Answer,
    List<string> SuggestedFollowUps
);

public record AiQuizHintResponseDto(
    string QuestionText,
    string SocraticHint
);

public record AiQuotaDto(
    bool IsUnlimited,
    int? DailyLimit,
    int UsedToday,
    int? RemainingToday
);

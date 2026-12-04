namespace Pragma.Application.Common;

/// <summary>
/// Süni intellekt və xarici AI provayderləri üçün tənzimləmələr (POCO).
/// Clean Architecture: Application qatı IConfiguration-dan asılı olmur.
/// Dəstəklənən provayderlər: Google Gemini və ixtiyari Lokal 7B/Ollama modeli.
/// </summary>
public class AiSettings
{
    public string Provider { get; set; } = "Gemini"; // "Gemini" | "Local7B" | "Ollama"
    public string? GeminiApiKey { get; set; }
    public string GeminiModel { get; set; } = DefaultGeminiModel;
    public const string DefaultGeminiModel = "gemini-2.5-flash";
    public string Local7BEndpoint { get; set; } = "http://localhost:11434/api/chat";
    public string Local7BModel { get; set; } = "llama3:8b";
    public int FreeDailyLimit { get; set; } = 10;
    public int RateLimitPerMinute { get; set; } = 15;
}

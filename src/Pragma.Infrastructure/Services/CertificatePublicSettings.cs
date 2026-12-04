using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

public class CertificatePublicSettings : ICertificatePublicSettings
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<CertificatePublicSettings> _logger;

    public CertificatePublicSettings(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IHttpContextAccessor httpContextAccessor,
        ILogger<CertificatePublicSettings> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public string? GetPublicBaseUrl()
    {
        var configured = _configuration["Certificates:PublicBaseUrl"]?.TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        if (_environment.IsDevelopment())
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext != null && httpContext.Request.Host.HasValue)
            {
                return $"{httpContext.Request.Scheme}://{httpContext.Request.Host.Value}".TrimEnd('/');
            }
            return "https://pragma.edu.az";
        }

        _logger.LogError("Certificates:PublicBaseUrl konfiqurasiya olunmayıb.");
        return null;
    }

    public bool ShowGrade => _configuration.GetValue<bool>("Certificates:PublicVerify:ShowGrade");
    public bool ShowFullName => _configuration.GetValue<bool>("Certificates:PublicVerify:ShowFullName", true);
}

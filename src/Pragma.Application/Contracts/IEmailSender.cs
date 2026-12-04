namespace Pragma.Application.Contracts;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default);
}

public sealed class SmtpNotConfiguredException : InvalidOperationException
{
    public SmtpNotConfiguredException(string message) : base(message) { }
}

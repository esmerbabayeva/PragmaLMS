using Pragma.Application.Common;

namespace Pragma.Application.Contracts;

public interface IAvatarStorageService
{
    string RootPath { get; }
    Task<Result<string>> SaveAvatarAsync(Stream content, CancellationToken ct = default);
    Task DeleteAvatarAsync(string? storedFileName, CancellationToken ct = default);
}

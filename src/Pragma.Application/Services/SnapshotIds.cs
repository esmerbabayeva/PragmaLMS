using System.Security.Cryptography;
using System.Text;

namespace Pragma.Application.Services;

internal static class SnapshotIds
{
    public static Guid Question(Guid assignmentId, int questionIndex) =>
        Create($"{assignmentId:N}:q{questionIndex}");

    public static Guid Option(Guid assignmentId, int questionIndex, int optionIndex) =>
        Create($"{assignmentId:N}:q{questionIndex}:o{optionIndex}");

    private static Guid Create(string seed)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(seed), hash);
        return new Guid(hash[..16]);
    }
}

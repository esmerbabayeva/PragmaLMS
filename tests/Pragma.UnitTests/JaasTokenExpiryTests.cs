using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class JaasTokenExpiryTests
{
    private static JitsiLiveRoomProvider CreateJaasProvider()
    {
        using var rsa = RSA.Create(2048);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JaaS:AppId"] = "vpaas-magic-cookie-test",
            ["JaaS:KeyId"] = "vpaas-magic-cookie-test/kid",
            ["JaaS:PrivateKey"] = rsa.ExportPkcs8PrivateKeyPem()
        }).Build();
        return new JitsiLiveRoomProvider(config, NullLogger<JitsiLiveRoomProvider>.Instance);
    }

    private static long ReadExp(string token) =>
        new JwtSecurityTokenHandler().ReadJwtToken(token).Payload.Expiration!.Value;

    [Fact]
    public async Task JoinForSessionReadFromDatabase_TokenExpMatchesValidUntilAndIsInFuture()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var studentId = Guid.NewGuid();
        var nowUnspecified = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        Guid sessionId;

        await using (var seed = new AppDbContext(options))
        {
            var teacherId = Guid.NewGuid();
            var category = new Category { Name = "Net", Slug = "net" };
            var course = new Course { Title = "C#", Slug = "csharp", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = teacherId };
            var cohort = new Cohort { CourseId = course.Id, Name = "C1", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-1) };
            var session = new LiveSession
            {
                CohortId = cohort.Id,
                Title = "JaaS",
                ScheduledStartUtc = nowUnspecified.AddMinutes(-5),
                StartedAtUtc = nowUnspecified.AddMinutes(-2),
                LastHeartbeatUtc = nowUnspecified,
                DurationMinutes = 90,
                Status = LiveSessionStatus.Live,
                RoomName = "pragma-jaas-room"
            };
            seed.AddRange(category, course, cohort, session);
            seed.CohortEnrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });
            await seed.SaveChangesAsync();
            sessionId = session.Id;
        }

        await using var context = new AppDbContext(options);
        var service = new LiveSessionService(
            context,
            Mock.Of<ICurrentUserService>(),
            Mock.Of<ICourseAccessService>(),
            CreateJaasProvider(),
            NullLogger<LiveSessionService>.Instance);

        var result = await service.JoinLiveSessionAsync(sessionId, studentId, isAdmin: false);

        Assert.True(result.IsSuccess);
        Assert.Equal("JaaS", result.Value.Provider);
        var validUntil = result.Value.ValidUntilUtc!.Value;
        Assert.Equal(DateTimeKind.Utc, validUntil.Kind);
        var exp = ReadExp(result.Value.Token!);
        Assert.Equal(new DateTimeOffset(validUntil).ToUnixTimeSeconds(), exp);
        Assert.True(exp > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public async Task TokenExp_TreatsNonLocalKindsAsUtc(DateTimeKind kind)
    {
        var expireAtUtc = new DateTime(2030, 1, 1, 12, 0, 0, kind);

        var result = await CreateJaasProvider().CreateMeetingTokenAsync("pragma-room", isOwner: true, expireAtUtc);

        Assert.True(result.IsSuccess);
        var expected = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        Assert.Equal(expected, ReadExp(result.Value.Token));
        Assert.Equal(expected, UtcTime.ToUnixSeconds(expireAtUtc));
    }
}

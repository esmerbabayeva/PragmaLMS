using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class Stage11FixesUnitTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            if (File.Exists(Path.Combine(current.FullName, "PragmaLMS.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Repository root (PragmaLMS.slnx) not found.");
    }

    private static string RunNodeScript(string script)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"pragma-test-{Guid.NewGuid():N}.cjs");
        File.WriteAllText(tempFile, script, new System.Text.UTF8Encoding(false));
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "node",
                Arguments = $"\"{tempFile}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi)!;
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(10000);
            Assert.True(proc.ExitCode == 0, $"Node script failed (exit {proc.ExitCode}): {stderr}\n{stdout}");
            return stdout;
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void AvatarDelete_PortalAndAdmin_RequireConfirmationBeforeDeleting()
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));
        var adminProfileHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.Admin", "Views", "Profile", "Index.cshtml"));

        // Portal must use two-stage confirmAvatarDelete before calling deleteAvatar()
        Assert.Contains("confirmAvatarDelete = true", portalHtml);
        Assert.Contains("t('acc_avatar_delete_confirm')", portalHtml);
        Assert.Contains("t('acc_avatar_delete_yes')", portalHtml);
        Assert.DoesNotContain("@click=\"deleteAvatar()\"", portalHtml.Replace("confirmAvatarDelete ? '' : ''", "")
            .Split('\n').FirstOrDefault(l => l.Contains("acc_avatar_delete")) ?? "");

        // Admin MVC must keep two-step confirmation box
        Assert.Contains("id=\"adminAvatarDeleteAskBtn\"", adminProfileHtml);
        Assert.Contains("id=\"adminAvatarDeleteConfirmBox\"", adminProfileHtml);
        Assert.Contains("id=\"adminAvatarDeleteCancelBtn\"", adminProfileHtml);

        // Execute real deleteAvatar() logic via Node.js: without confirmation, fetch must NOT be called
        var match = Regex.Match(portalHtml, @"async deleteAvatar\(\)\s*\{(?<body>[\s\S]*?\n\s*\},)");
        Assert.True(match.Success, "deleteAvatar() not found in index.html");
        var body = match.Groups["body"].Value.TrimEnd();
        if (body.EndsWith(",")) body = body[..^1];

        var nodeScript = $@"
const calls = [];
const ctx = {{
    token: 'tok-123',
    avatarUploading: false,
    confirmAvatarDelete: false,
    userAvatarUrl: '/media/avatars/a.png',
    avatarError: '',
    t: (k) => k,
    extractProblemMessage: (e, f) => f,
    showToast: () => {{}},
    apiFetch: async (url, opts) => {{
        calls.push({{ url, method: opts?.method }});
        return {{ ok: true }};
    }},
    async deleteAvatar() {{{body}
}};
global.localStorage = {{ removeItem: () => {{}} }};
(async () => {{
    await ctx.deleteAvatar();
    if (calls.length !== 0) throw new Error('Deleted without confirmation!');
    ctx.confirmAvatarDelete = true;
    await ctx.deleteAvatar();
    if (calls.length !== 1 || calls[0].url !== '/api/v1/account/avatar' || calls[0].method !== 'DELETE') {{
        throw new Error('Expected single DELETE call after confirmation');
    }}
    if (ctx.confirmAvatarDelete !== false) throw new Error('confirmAvatarDelete was not reset');
    process.stdout.write('OK');
}})().catch(e => {{ console.error(e); process.exit(1); }});
";
        var output = RunNodeScript(nodeScript);
        Assert.Equal("OK", output);
    }

    [Theory]
    [InlineData("az", "Modul 1: Giriş və Arxitektura Əsasları", "1. Onion Architecture qatları")]
    [InlineData("en", "Module 1: Giriş və Arxitektura Əsasları", "1. Onion Architecture qatları")]
    [InlineData("ru", "Модуль 1: Giriş və Arxitektura Əsasları", "1. Onion Architecture qatları")]
    public void CourseDetails_GetModuleTitleAndGetLessonTitle_ReturnNonEmptyTitles(
        string lang, string expectedModuleTitle, string expectedLessonTitle)
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));

        var modMatch = Regex.Match(portalHtml, @"getModuleTitle\s*\((?<p>[^)]*)\)\s*\{(?<body>[\s\S]*?\n\s*\},)");
        var lesMatch = Regex.Match(portalHtml, @"getLessonTitle\s*\((?<p>[^)]*)\)\s*\{(?<body>[\s\S]*?\n\s*\},)");
        Assert.True(modMatch.Success, "getModuleTitle not found in index.html");
        Assert.True(lesMatch.Success, "getLessonTitle not found in index.html");

        var modBody = modMatch.Groups["body"].Value.TrimEnd();
        if (modBody.EndsWith(",")) modBody = modBody[..^1];
        var lesBody = lesMatch.Groups["body"].Value.TrimEnd();
        if (lesBody.EndsWith(",")) lesBody = lesBody[..^1];

        var nodeScript = $@"
const ctx = {{
    currentLang: '{lang}',
    getModuleTitle({modMatch.Groups["p"].Value}) {{{modBody},
    getLessonTitle({lesMatch.Groups["p"].Value}) {{{lesBody}
}};
const mTitle = ctx.getModuleTitle({{ title: 'Modul 1: Giriş və Arxitektura Əsasları' }});
const lTitle = ctx.getLessonTitle({{ title: '1. Onion Architecture qatları' }});
process.stdout.write(JSON.stringify({{ mTitle, lTitle }}));
";
        var output = RunNodeScript(nodeScript);
        Assert.Contains(expectedModuleTitle, output);
        Assert.Contains(expectedLessonTitle, output);
    }

    [Fact]
    public async Task LiveSessionService_ComputesEffectiveStatusByTimeWindow()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var cohort = new Cohort { Name = "FE-Test", TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        var pastSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Past Session",
            ScheduledStartUtc = DateTime.UtcNow.AddDays(-2),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Scheduled, // DB still says Scheduled
            MeetingUrl = "https://meet.jit.si/past"
        };
        var liveNowSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Live Now Session",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-5),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Live,
            LastHeartbeatUtc = DateTime.UtcNow,
            MeetingUrl = "https://meet.jit.si/live"
        };
        var futureSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Future Session",
            ScheduledStartUtc = DateTime.UtcNow.AddDays(1),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/future"
        };
        var cancelledSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Cancelled Session",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-5),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Cancelled,
            MeetingUrl = "https://meet.jit.si/cancelled"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.AddRange(pastSession, liveNowSession, futureSession, cancelledSession);
        await context.SaveChangesAsync();

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            new Mock<ILiveRoomProvider>().Object,
            NullLogger<LiveSessionService>.Instance);

        var result = await service.GetCohortLiveSessionsAsync(cohort.Id, studentId, isAdmin: false);
        Assert.True(result.IsSuccess);

        var byId = result.Value.ToDictionary(s => s.Id);
        Assert.Equal(LiveSessionStatus.Ended, byId[pastSession.Id].Status);
        Assert.False(byId[pastSession.Id].IsJoinable);

        Assert.Equal(LiveSessionStatus.Live, byId[liveNowSession.Id].Status);
        Assert.True(byId[liveNowSession.Id].IsJoinable);

        Assert.Equal(LiveSessionStatus.Scheduled, byId[futureSession.Id].Status);
        Assert.False(byId[futureSession.Id].IsJoinable);

        Assert.Equal(LiveSessionStatus.Cancelled, byId[cancelledSession.Id].Status);
        Assert.False(byId[cancelledSession.Id].IsJoinable);
    }

    [Fact]
    public void PortalLiveSessionCard_NoHardcodedUntranslatedAzStrings()
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));

        // Ensure raw untranslated expressions from the live session card are gone
        Assert.DoesNotContain("session.status === 3 ? 'Tamamlanıb' : 'Qoşulma vaxtı deyil'", portalHtml);
        Assert.DoesNotContain("x-text=\"session.durationMinutes + ' dəq'\"", portalHtml);
        Assert.DoesNotContain("x-text=\"courseLiveSessions.length + ' dərs'\"", portalHtml);
        Assert.DoesNotContain("x-html=", portalHtml);
        Assert.DoesNotContain("alert(", portalHtml);
    }

    [Fact]
    public void ApiJs_Login401_DoesNotClearSession_AndProtected401RefreshesOnce()
    {
        var root = FindRepoRoot();
        var apiJsPath = Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "js", "api.js").Replace("\\", "\\\\");

        var nodeScript = $@"
const events = [];
const store = {{
    'pragma-token': 'old-access-token',
    'pragma-lang': 'az'
}};
global.localStorage = {{
    getItem: (k) => store[k] || null,
    setItem: (k, v) => {{ store[k] = String(v); }},
    removeItem: (k) => {{ delete store[k]; }}
}};
global.sessionStorage = {{
    getItem: () => null,
    setItem: () => {{}},
    removeItem: () => {{}}
}};
global.window = {{
    dispatchEvent: (ev) => {{ events.push(ev.type || ev); }}
}};
global.CustomEvent = function(name) {{ this.type = name; }};

const fetchCalls = [];
global.fetch = async (url, opts) => {{
    fetchCalls.push({{ url, auth: opts?.headers?.Authorization || '', credentials: opts?.credentials, body: opts?.body }});
    if (url === '/api/auth/login') {{
        return {{
            ok: false,
            status: 401,
            statusText: 'Unauthorized',
            headers: {{ get: () => 'application/problem+json' }},
            json: async () => ({{ title: 'Auth.InvalidCredentials', detail: 'Email və ya şifrə yanlışdır.' }})
        }};
    }}
    if (url === '/api/v1/auth/refresh') {{
        return {{
            ok: true,
            status: 200,
            headers: {{ get: () => 'application/json' }},
            json: async () => ({{ accessToken: 'new-access-token', refreshTokenExpiresUtc: '2026-12-31T00:00:00Z' }})
        }};
    }}
    if (url === '/api/courses/my-courses') {{
        if (opts?.headers?.Authorization === 'Bearer old-access-token') {{
            return {{
                ok: false,
                status: 401,
                statusText: 'Unauthorized',
                headers: {{ get: () => 'application/problem+json' }},
                json: async () => ({{ detail: 'Expired' }})
            }};
        }}
        return {{
            ok: true,
            status: 200,
            headers: {{ get: () => 'application/json' }},
            json: async () => ({{ ok: true, items: [1] }})
        }};
    }}
    throw new Error('Unexpected URL: ' + url);
}};

const api = require('{apiJsPath}');

(async () => {{
    // 1. Login 401 must throw server detail and MUST NOT trigger pragma:unauthorized or clear tokens
    let loginErr = null;
    try {{
        await api.post('auth/login', {{ email: 'a@b.c', password: 'wrong' }});
    }} catch (e) {{
        loginErr = e;
    }}
    if (!loginErr || loginErr.message !== 'Email və ya şifrə yanlışdır.') {{
        throw new Error('Unexpected login error: ' + (loginErr && loginErr.message));
    }}
    if (events.includes('pragma:unauthorized')) {{
        throw new Error('Login 401 incorrectly fired pragma:unauthorized');
    }}
    if (store['pragma-token'] !== 'old-access-token') {{
        throw new Error('Login 401 incorrectly cleared pragma-token');
    }}

    // 2. Protected 401 must refresh once and retry with new token
    const res = await api.get('courses/my-courses');
    if (!res || !res.ok) throw new Error('Protected retry failed');
    if (store['pragma-token'] !== 'new-access-token') throw new Error('Access token not updated');
    if ('pragma-refresh-token' in store) throw new Error('Refresh token must not be stored in localStorage');
    const refreshCalls = fetchCalls.filter(c => c.url === '/api/v1/auth/refresh');
    if (refreshCalls.length !== 1) throw new Error('Expected 1 refresh call, got ' + refreshCalls.length);
    if (refreshCalls[0].credentials !== 'include') throw new Error('Refresh must send the HttpOnly cookie');
    if (refreshCalls[0].body) throw new Error('Refresh must not send a token in the body');

    process.stdout.write('OK');
}})().catch(e => {{ console.error(e); process.exit(1); }});
";
        var output = RunNodeScript(nodeScript);
        Assert.Equal("OK", output);
    }
}

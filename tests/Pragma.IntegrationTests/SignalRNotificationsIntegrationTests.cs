using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Teacher;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.IntegrationTests;

public class SignalRNotificationsIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public SignalRNotificationsIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private sealed record RealtimeNotificationMessage(
        Guid Id,
        string Type,
        string Title,
        string Message,
        DateTime CreatedAtUtc,
        string? Link);

    private async Task<(string Token, Guid UserId)> LoginAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        auth.Should().NotBeNull();
        return (auth!.AccessToken, auth.User.Id);
    }

    private HubConnection CreateHubConnection(string? accessToken, HttpTransportType transports = HttpTransportType.WebSockets)
    {
        var hubUrl = new Uri(_factory.Server.BaseAddress, "/hubs/notifications");
        return new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.Transports = transports;
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.WebSocketFactory = async (context, cancellationToken) =>
                {
                    var wsClient = _factory.Server.CreateWebSocketClient();
                    var uri = context.Uri;
                    if (!string.IsNullOrWhiteSpace(accessToken))
                    {
                        var separator = string.IsNullOrEmpty(uri.Query) ? "?" : "&";
                        uri = new Uri($"{uri}{separator}access_token={Uri.EscapeDataString(accessToken)}");
                    }
                    return await wsClient.ConnectAsync(uri, cancellationToken);
                };
                if (!string.IsNullOrWhiteSpace(accessToken))
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
    }

    [Fact]
    public async Task Hub_WithoutJwt_RejectsConnectionWithUnauthorized()
    {
        await using var connection = CreateHubConnection(accessToken: null, HttpTransportType.LongPolling);

        var act = async () => await connection.StartAsync();

        var ex = await act.Should().ThrowAsync<HttpRequestException>();
        ex.Which.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task QueryStringAccessToken_IsIgnoredOnNonHubApiEndpoints()
    {
        var (studentToken, _) = await LoginAsync(PragmaDbSeeder.DemoStudentEmail, CustomWebApplicationFactory.TestDefaultPassword);

        var response = await _client.GetAsync($"/api/v1/notifications/unread-count?access_token={Uri.EscapeDataString(studentToken)}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<Guid> FindTeacherCohortForStudentAsync(string teacherToken, Guid studentId)
    {
        using var groupsReq = new HttpRequestMessage(HttpMethod.Get, "/api/teacher/groups");
        groupsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var groupsRes = await _client.SendAsync(groupsReq);
        groupsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var groups = await groupsRes.Content.ReadFromJsonAsync<List<AssignedGroupSummaryDto>>();
        groups.Should().NotBeNullOrEmpty();

        foreach (var group in groups!)
        {
            using var studentsReq = new HttpRequestMessage(HttpMethod.Get, $"/api/teacher/groups/{group.Id}/students");
            studentsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
            var studentsRes = await _client.SendAsync(studentsReq);
            if (!studentsRes.IsSuccessStatusCode) continue;
            var students = await studentsRes.Content.ReadFromJsonAsync<List<GroupStudentDto>>();
            if (students?.Any(s => s.StudentId == studentId) == true)
                return group.Id;
        }

        throw new InvalidOperationException($"No teacher cohort found containing student {studentId}.");
    }

    [Fact]
    public async Task TeacherSubmitsGrade_ConnectedTargetStudentReceivesNotification_WhileOtherStudentDoesNot()
    {
        var (teacherToken, _) = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var (aytacToken, aytacId) = await LoginAsync(PragmaDbSeeder.DemoStudentEmail, CustomWebApplicationFactory.TestDefaultPassword);
        var (otherStudentToken, _) = await LoginAsync(PragmaDbSeeder.LiveDemoStudentEmail, CustomWebApplicationFactory.TestDefaultPassword);

        var targetCohortId = await FindTeacherCohortForStudentAsync(teacherToken, aytacId);

        var aytacTcs = new TaskCompletionSource<RealtimeNotificationMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var otherReceived = new List<RealtimeNotificationMessage>();

        await using var aytacHub = CreateHubConnection(aytacToken, HttpTransportType.WebSockets);
        await using var otherHub = CreateHubConnection(otherStudentToken, HttpTransportType.WebSockets);

        aytacHub.On<RealtimeNotificationMessage>("notificationReceived", msg => aytacTcs.TrySetResult(msg));
        otherHub.On<RealtimeNotificationMessage>("notificationReceived", msg => otherReceived.Add(msg));

        await aytacHub.StartAsync();
        await otherHub.StartAsync();

        // İlk bağlantıda əvvəlki bildirişlər push edilməməlidir
        await Task.Delay(150);
        aytacTcs.Task.IsCompleted.Should().BeFalse();

        // Müəllim API ilə Aytac-a qiymət yazır
        using var gradeReq = new HttpRequestMessage(HttpMethod.Post, "/api/teacher/grades")
        {
            Content = JsonContent.Create(new AssignGradeDto(
                GroupId: targetCohortId,
                StudentId: aytacId,
                MiniProjectGrade: 93.5m,
                FinalGrade: null,
                AbsentCount: null,
                LateCount: null,
                TeacherFeedback: "SignalR test grade"))
        };
        gradeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var gradeRes = await _client.SendAsync(gradeReq);
        gradeRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var received = await aytacTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        received.Id.Should().NotBeEmpty();
        received.Type.Should().Be("GradePosted");
        received.Title.Should().NotBeNullOrWhiteSpace();
        received.Message.Should().Contain("93.5");
        received.Link.Should().Be("/portal/index.html#my-grades");
        received.CreatedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(2));

        // Başqa tələbə (Xanımana) bu qiymət bildirişini almamalıdır
        await Task.Delay(350);
        otherReceived.Should().BeEmpty();
    }

    [Fact]
    public async Task TeacherCreatesCohortAnnouncement_EnrolledStudentReceivesRealtimeNotification()
    {
        var (teacherToken, _) = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var (aytacToken, aytacId) = await LoginAsync(PragmaDbSeeder.DemoStudentEmail, CustomWebApplicationFactory.TestDefaultPassword);

        var cohortId = await FindTeacherCohortForStudentAsync(teacherToken, aytacId);

        var receivedTcs = new TaskCompletionSource<RealtimeNotificationMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var hub = CreateHubConnection(aytacToken, HttpTransportType.WebSockets);
        hub.On<RealtimeNotificationMessage>("notificationReceived", msg => receivedTcs.TrySetResult(msg));
        await hub.StartAsync();

        using var annReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/announcements")
        {
            Content = JsonContent.Create(new CreateAnnouncementDto(
                Title: "SignalR Elan Sınağı",
                Content: "Bu axşam canlı kod icmalı olacaq.",
                CohortId: cohortId,
                IsPinned: false))
        };
        annReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var annRes = await _client.SendAsync(annReq);
        annRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var notification = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        notification.Type.Should().Be("Announcement");
        notification.Title.Should().Contain("SignalR Elan Sınağı");
        notification.Message.Should().Contain("canlı kod icmalı");
        notification.Link.Should().Be($"/portal/index.html#groups/{cohortId}");
    }
}

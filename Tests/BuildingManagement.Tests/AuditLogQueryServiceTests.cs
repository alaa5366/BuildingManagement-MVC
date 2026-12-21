using BuildingManagementMvc.Services;
using Moq;

namespace BuildingManagement.Tests;

public class AuditLogQueryServiceTests
{
    [Fact]
    public async Task QueryAsync_DelegatesEveryFilterToTheAuditLogger()
    {
        var audit = new Mock<IAuditLogger>();
        var expected = new List<AuditEntryDoc> { new() { Id = "1" } };
        var from = new DateTime(2026, 1, 1);
        var to = new DateTime(2026, 2, 1);
        audit.Setup(a => a.QueryAsync("B1", "A1", "U1", from, to, "act", "warning", 10, "corr"))
            .ReturnsAsync(expected);
        var service = new AuditLogQueryService(audit.Object);

        var result = await service.QueryAsync("B1", "A1", "U1", "act", "warning", from, to, 10, "corr");

        Assert.Same(expected, result);
        audit.VerifyAll();
    }

    [Fact]
    public async Task QueryPageAsync_DelegatesPagingToTheAuditLogger()
    {
        var audit = new Mock<IAuditLogger>();
        var expected = new BuildingManagementMvc.Models.PagedResult<AuditEntryDoc>
        {
            CurrentPage = 2,
            PageSize = 25,
            TotalItems = 0
        };
        audit.Setup(a => a.QueryPageAsync("B1", null, null, null, null, null, "error", 2, 25, "corr"))
            .ReturnsAsync(expected);
        var service = new AuditLogQueryService(audit.Object);

        var result = await service.QueryPageAsync("B1", null, null, null, "error", null, null, 2, 25, "corr");

        Assert.Same(expected, result);
        audit.VerifyAll();
    }

    [Fact]
    public void LabelAr_ReturnsALabelForEveryKnownAction()
    {
        Assert.NotEmpty(AuditLogQueryService.KnownActions);
        foreach (var action in AuditLogQueryService.KnownActions)
            Assert.False(string.IsNullOrWhiteSpace(AuditLogQueryService.LabelAr(action)), action);
    }

    [Fact]
    public void LabelAr_ReturnsTheActionItself_WhenUnknown()
    {
        Assert.Equal("unknown.action", AuditLogQueryService.LabelAr("unknown.action"));
    }

    [Theory]
    [InlineData("critical", "bg-danger")]
    [InlineData("error", "bg-danger")]
    [InlineData("warning", "bg-warning text-dark")]
    [InlineData("info", "bg-info text-dark")]
    [InlineData("other", "bg-secondary")]
    public void SeverityBadgeClass_MapsEverySeverity(string severity, string expected)
    {
        Assert.Equal(expected, AuditLogQueryService.SeverityBadgeClass(severity));
    }

    [Theory]
    [InlineData("critical")]
    [InlineData("error")]
    [InlineData("warning")]
    [InlineData("info")]
    public void SeverityLabelAr_ReturnsALabelForKnownSeverities(string severity)
    {
        Assert.False(string.IsNullOrWhiteSpace(AuditLogQueryService.SeverityLabelAr(severity)));
    }

    [Fact]
    public void SeverityLabelAr_ReturnsTheSeverityItself_WhenUnknown()
    {
        Assert.Equal("other", AuditLogQueryService.SeverityLabelAr("other"));
    }
}

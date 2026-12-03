#nullable enable
using AutoFixture;
using AwesomeAssertions;
using EPR.PRN.Backend.API.Common.Dto;
using EPR.PRN.Backend.API.Common.Enums;
using EPR.PRN.Backend.API.Models;
using EPR.PRN.Backend.API.Repositories.Interfaces;
using EPR.PRN.Backend.API.Services;
using EPR.PRN.Backend.API.UnitTests.Helpers;
using EPR.PRN.Backend.Data.DataModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;

namespace EPR.PRN.Backend.API.UnitTests.Services;

[TestClass]
public class PrnYearLockTests
{
    [TestMethod]
    [DataRow("2027-01-31T23:59:59Z", false, "2026", EprnStatus.ACCEPTED, true)]
    [DataRow("2027-02-01T00:00:00Z", false, "2026", EprnStatus.ACCEPTED, false)]
    [DataRow("2027-02-01T00:00:00Z", false, null, EprnStatus.REJECTED, false)]
    [DataRow("2027-02-01T00:00:00Z", true, "2027", EprnStatus.ACCEPTED, true)]
    [DataRow("2027-02-01T00:00:00Z", true, null, EprnStatus.ACCEPTED, false)]
    [DataRow("2027-02-01T00:00:00Z", true, null, EprnStatus.REJECTED, true)]
    [DataRow("2027-01-31T23:59:59Z", true, "invalid", EprnStatus.ACCEPTED, false)]
    [DataRow("2027-02-01T00:00:00Z", true, "02027", EprnStatus.ACCEPTED, false)]
    public async Task UpdatesRespectAvailableYears(string time, bool decemberWaste, string? target, EprnStatus status, bool allowed)
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2026";
        prn.DecemberWaste = decemberWaste;
        prn.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse(time)));
        var update = new PrnUpdateStatusDto { PrnId = prn.ExternalId, Status = status, ObligationYear = target };

        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [update]);
        if (allowed) await act.Should().NotThrowAsync();
        else await act.Should().ThrowAsync<PrnYearValidationException>();
        if (!allowed) repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Never);
    }

    [TestMethod]
    [DataRow(true, EprnStatus.ACCEPTED, "2027", true)]
    [DataRow(false, EprnStatus.REJECTED, null, false)]
    public async Task GuardedUpdatesEnforceYearRules(bool decemberWaste, EprnStatus status, string? targetYear, bool allowed)
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2026";
        prn.DecemberWaste = decemberWaste;
        prn.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        repository.Setup(x => x.UpdatePrnStatusIfCurrent(prn.Id, EprnStatus.AWAITINGACCEPTANCE, status, It.IsAny<Guid>(), It.IsAny<DateTime>(), targetYear)).ReturnsAsync(1);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = status, ObligationYear = targetYear, ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE }]);

        if (allowed)
        {
            await act.Should().NotThrowAsync();
            repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Once);
        }
        else
        {
            await act.Should().ThrowAsync<PrnYearValidationException>();
            repository.Verify(x => x.UpdatePrnStatusIfCurrent(It.IsAny<int>(), It.IsAny<EprnStatus>(), It.IsAny<EprnStatus>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
        }
    }

    [TestMethod]
    public async Task InvalidStoredYearIsRejectedWithoutWriting()
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "invalid";
        prn.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = EprnStatus.ACCEPTED, ObligationYear = "2027" }]);

        await act.Should().ThrowAsync<PrnYearValidationException>();
        repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Never);
    }

    [TestMethod]
    public async Task AcceptedNoteInLockedYearCannotReturnToAwaitingAcceptance()
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2026";
        prn.PrnStatusId = (int)EprnStatus.ACCEPTED;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = EprnStatus.AWAITINGACCEPTANCE, ExpectedStatus = EprnStatus.ACCEPTED }]);

        await act.Should().ThrowAsync<PrnYearValidationException>();
        repository.Verify(x => x.UpdatePrnStatusIfCurrent(It.IsAny<int>(), It.IsAny<EprnStatus>(), It.IsAny<EprnStatus>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task AcceptedDecemberWasteCannotBeMovedToAnotherYear()
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2027";
        prn.DecemberWaste = true;
        prn.PrnStatusId = (int)EprnStatus.ACCEPTED;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-12-15T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = EprnStatus.ACCEPTED, ObligationYear = "2028" }]);

        await act.Should().ThrowAsync<PrnYearValidationException>();
        prn.ObligationYear.Should().Be("2027");
        repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Never);
    }

    [TestMethod]
    public async Task AcceptedDecemberWasteCannotBeMovedOutOfLockedYear()
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2026";
        prn.DecemberWaste = true;
        prn.PrnStatusId = (int)EprnStatus.ACCEPTED;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = EprnStatus.ACCEPTED, ObligationYear = "2027" }]);
        await act.Should().ThrowAsync<PrnYearValidationException>();
        prn.ObligationYear.Should().Be("2026");
        repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Never);
    }

    [TestMethod]
    public async Task StaleExpectedStatusReturnsConflictBeforeYearValidation()
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2026";
        prn.DecemberWaste = false;
        prn.PrnStatusId = (int)EprnStatus.REJECTED;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = EprnStatus.ACCEPTED, ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE }]);
        await act.Should().ThrowAsync<EPR.PRN.Backend.API.Helpers.ConflictException>();
    }

    [TestMethod]
    public async Task RepeatingStatusAndYearAfterDeadlineIsNoOp()
    {
        var org = Guid.NewGuid();
        var prn = new Fixture().Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        prn.ObligationYear = "2026";
        prn.PrnStatusId = (int)EprnStatus.ACCEPTED;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([prn]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        await service.UpdateStatus(org, Guid.NewGuid(), [new() { PrnId = prn.ExternalId, Status = EprnStatus.ACCEPTED, ObligationYear = "2026" }]);
        repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Never);
    }

    [TestMethod]
    public async Task InvalidNotePreventsEveryUpdateInBatch()
    {
        var org = Guid.NewGuid();
        var fixture = new Fixture();
        var first = fixture.Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        var second = fixture.Build<Eprn>().Without(x => x.PrnStatusHistories).Create();
        first.ObligationYear = "2027";
        second.ObligationYear = "2026";
        first.DecemberWaste = second.DecemberWaste = false;
        first.PrnStatusId = second.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        var repository = new Mock<IRepository>();
        repository.Setup(x => x.GetAllPrnByOrganisationId(org)).ReturnsAsync([first, second]);
        var service = new PrnService(repository.Object, Mock.Of<ILogger<PrnService>>(), Mock.Of<IConfiguration>(), new FixedTimeProvider(DateTimeOffset.Parse("2027-02-01T00:00:00Z")));
        var act = () => service.UpdateStatus(org, Guid.NewGuid(), [
            new() { PrnId = first.ExternalId, Status = EprnStatus.ACCEPTED },
            new() { PrnId = second.ExternalId, Status = EprnStatus.ACCEPTED }
        ]);
        await act.Should().ThrowAsync<PrnYearValidationException>();
        repository.Verify(x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()), Times.Never);
        first.PrnStatusId.Should().Be((int)EprnStatus.AWAITINGACCEPTANCE);
    }
}

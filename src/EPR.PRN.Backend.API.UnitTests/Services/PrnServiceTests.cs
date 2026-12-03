using System.Diagnostics.CodeAnalysis;
using AutoFixture;
using EPR.PRN.Backend.API.Common.Constants;
using EPR.PRN.Backend.API.Common.Dto;
using EPR.PRN.Backend.API.Common.Enums;
using EPR.PRN.Backend.API.Dto;
using EPR.PRN.Backend.API.Helpers;
using EPR.PRN.Backend.API.Models;
using EPR.PRN.Backend.API.Profiles;
using EPR.PRN.Backend.API.Repositories.Interfaces;
using EPR.PRN.Backend.API.Services;
using EPR.PRN.Backend.Data.DataModels;
using EprPrnIntegration.Common.Models.Rpd;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;

namespace EPR.PRN.Backend.API.UnitTests.Services;

[ExcludeFromCodeCoverage]
[TestClass]
public class PrnServiceTests
{
    private PrnService _systemUnderTest;
    private Mock<IRepository> _mockRepository;
    private Mock<ILogger<PrnService>> _mockLogger;
    private Mock<IConfiguration> _configurationMock;
    private static readonly IFixture _fixture = CreateFixture();

    // Generated updates are unconditional unless a test sets ExpectedStatus.
    private static Fixture CreateFixture()
    {
        var fixture = new Fixture();
        fixture.Customize<PrnUpdateStatusDto>(c => c.Without(x => x.ExpectedStatus).Without(x => x.ObligationYear));
        fixture.Customize<Eprn>(c => c.With(x => x.ObligationYear, "2026").With(x => x.DecemberWaste, true));
        return fixture;
    }


    [TestInitialize]
    public void Init()
    {
        _mockRepository = new Mock<IRepository>();

        _mockLogger = new Mock<ILogger<PrnService>>();
        _configurationMock = new Mock<IConfiguration>();
        _configurationMock.Setup(c => c["LogPrefix"]).Returns("[EPR.PRN.Backend]");

        _systemUnderTest = new PrnService(
            _mockRepository.Object,
            _mockLogger.Object,
            _configurationMock.Object
        );
    }

    [TestMethod]
    public async Task GetPrnForOrganisationById_WithValidId_ReturnsExpectedDto()
    {
        var prnId = Guid.NewGuid();
        var orgId = Guid.NewGuid();
        var expectedPrn = _fixture.Create<Eprn>();

        _mockRepository
            .Setup(r => r.GetPrnForOrganisationById(orgId, prnId))
            .ReturnsAsync(expectedPrn);

        var result = await _systemUnderTest.GetPrnForOrganisationById(orgId, prnId);

        result.Should().BeEquivalentTo(expectedPrn, o => o.Excluding(p => p.PrnStatusHistories));
        // casting uses the overriden asignment operator in PrnDto
        result.Should().BeEquivalentTo((PrnDto)expectedPrn);
    }

    [TestMethod]
    public async Task GetPrnForOrganisationById_WithInValidId_ReturnsNull()
    {
        var prnId = Guid.NewGuid();
        var orgId = Guid.NewGuid();

        _mockRepository
            .Setup(r => r.GetPrnForOrganisationById(orgId, prnId))
            .ReturnsAsync((Eprn)null);

        var result = await _systemUnderTest.GetPrnForOrganisationById(orgId, prnId);

        result.Should().BeNull();
    }

    [TestMethod]
    public async Task GetAllPrnByOrganisationId_WithInValidId_ReturnsNull()
    {
        var orgId = Guid.NewGuid();
        var expectedPrns = _fixture.CreateMany<Eprn>().ToList();
        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(expectedPrns);

        var result = await _systemUnderTest.GetAllPrnByOrganisationId(orgId);

        result
            .Should()
            .BeEquivalentTo(
                expectedPrns,
                o => o.Excluding(p => p.PrnStatusHistories).Excluding(p => p.SourceSystemId)
            );
    }

    [TestMethod]
    public async Task UpdateStatus_throwsNotFoundIfNoPrnRecordsForOrg()
    {
        var orgId = Guid.NewGuid();
        var prnUpdates = _fixture.CreateMany<PrnUpdateStatusDto>().ToList();

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync([]);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .ThrowAsync<NotFoundException>();
    }

    [TestMethod]
    public async Task UpdateStatus_throwsNotFoundIfPrnInUpdateDoesntExists()
    {
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>().ToList();
        var prnUpdates = _fixture.CreateMany<PrnUpdateStatusDto>().ToList();

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .ThrowAsync<NotFoundException>();
    }

    [TestMethod]
    public async Task UpdateStatus_throwsConflictExceptionIfStatusNotInAwaitingAcceptanceOrNotSame()
    {
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>().ToList();
        var prnUpdates = _fixture.CreateMany<PrnUpdateStatusDto>().ToList();

        availablePrns[0].ExternalId = prnUpdates[0].PrnId;
        availablePrns[1].ExternalId = prnUpdates[1].PrnId;
        availablePrns[2].ExternalId = prnUpdates[2].PrnId;
        availablePrns[0].PrnStatusId = (int)EprnStatus.ACCEPTED;
        prnUpdates[0].Status = EprnStatus.REJECTED;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .ThrowAsync<ConflictException>();
    }

    [TestMethod]
    public async Task UpdateStatus_ShouldNotThrowsConflictExceptionIfStatusInAwaitingAcceptanceOrSame()
    {
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>().ToList();
        var prnUpdates = _fixture.CreateMany<PrnUpdateStatusDto>().ToList();

        availablePrns[0].ExternalId = prnUpdates[0].PrnId;
        availablePrns[1].ExternalId = prnUpdates[1].PrnId;
        availablePrns[2].ExternalId = prnUpdates[2].PrnId;
        availablePrns[0].PrnStatusId = availablePrns[1].PrnStatusId = (int)EprnStatus.ACCEPTED;
        availablePrns[2].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        prnUpdates[0].Status = prnUpdates[1].Status = prnUpdates[2].Status = EprnStatus.ACCEPTED;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .NotThrowAsync<ConflictException>();
    }

    [TestMethod]
    public async Task UpdateStatus_ShouldThrowsConflictExceptionIfSamePrnIsTriedToUpdateMultiple()
    {
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>().ToList();
        var prnUpdates = _fixture.CreateMany<PrnUpdateStatusDto>().ToList();

        availablePrns[0].ExternalId = prnUpdates[0].PrnId = prnUpdates[1].PrnId;
        availablePrns[2].ExternalId = prnUpdates[2].PrnId;

        availablePrns[0].PrnStatusId =
            availablePrns[1].PrnStatusId =
            availablePrns[2].PrnStatusId =
                (int)EprnStatus.AWAITINGACCEPTANCE;

        prnUpdates[0].Status = EprnStatus.ACCEPTED;
        prnUpdates[1].Status = EprnStatus.AWAITINGACCEPTANCE;
        prnUpdates[2].Status = EprnStatus.ACCEPTED;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .ThrowAsync<ConflictException>();
    }

    [TestMethod]
    public async Task UpdateStatus_WithExpectedStatus_UpdatesOnlyWhileStillExpected()
    {
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026",
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            },
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    availablePrns[0].Id,
                    EprnStatus.AWAITINGACCEPTANCE,
                    EprnStatus.ACCEPTED,
                    userId,
                    It.IsAny<DateTime>(),
                    "2026"
                )
            )
            .ReturnsAsync(1);

        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        _mockRepository.Verify(
            x => x.AddPrnStatusHistory(It.Is<PrnStatusHistory>(h => h.ObligationYear == "2026")),
            Times.Once()
        );
        _mockRepository.Verify(
            x => x.SaveTransaction(It.IsAny<IDbContextTransaction>()),
            Times.Once()
        );
    }

    [TestMethod]
    public async Task UpdateStatus_WithExpectedStatus_ConflictsWithoutCommittingWhenPrnHasMoved()
    {
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(2).ToList();
        var prnUpdates = availablePrns
            .Select(prn => new PrnUpdateStatusDto
            {
                PrnId = prn.ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026",
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            })
            .ToList();

        availablePrns.ForEach(prn => prn.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE);

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    availablePrns[0].Id,
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(1);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    availablePrns[1].Id,
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(0);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .ThrowAsync<ConflictException>();

        _mockRepository.Verify(
            x => x.SaveTransaction(It.IsAny<IDbContextTransaction>()),
            Times.Never()
        );
    }

    [TestMethod]
    public async Task UpdateStatus_WithoutExpectedStatus_DoesNotUseTheGuardedUpdate()
    {
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ExpectedStatus = null,
            },
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);

        await _systemUnderTest.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        _mockRepository.Verify(
            x =>
                x.UpdatePrnStatusIfCurrent(
                    It.IsAny<int>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                ),
            Times.Never()
        );
    }

    [TestMethod]
    public async Task UpdateStatus_CallsUpdateToDB()
    {
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>().ToList();
        var prnUpdates = _fixture.CreateMany<PrnUpdateStatusDto>().ToList();

        availablePrns[0].ExternalId = prnUpdates[0].PrnId;
        availablePrns[1].ExternalId = prnUpdates[1].PrnId;
        availablePrns[2].ExternalId = prnUpdates[2].PrnId;

        availablePrns[0].PrnStatusId =
            availablePrns[1].PrnStatusId =
            availablePrns[2].PrnStatusId =
                (int)EprnStatus.AWAITINGACCEPTANCE;

        prnUpdates[0].Status = prnUpdates[1].Status = prnUpdates[2].Status = EprnStatus.ACCEPTED;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);

        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        availablePrns.Should().AllSatisfy(x => x.PrnStatusId.Should().Be((int)EprnStatus.ACCEPTED));
        availablePrns.Should().AllSatisfy(x => x.LastUpdatedBy.Should().Be(userId));
        availablePrns
            .Should()
            .AllSatisfy(x =>
                x.StatusUpdatedOn.Should().BeCloseTo(DateTime.UtcNow, new TimeSpan(0, 10, 0))
            );
        availablePrns
            .Should()
            .AllSatisfy(x =>
                x.StatusUpdatedOn.Should().BeCloseTo(DateTime.UtcNow, new TimeSpan(0, 10, 0))
            );
        _mockRepository.Verify(
            x => x.SaveTransaction(It.IsAny<IDbContextTransaction>()),
            Times.Once()
        );
        _mockRepository.Verify(
            x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()),
            Times.Exactly(3)
        );
    }

    [TestMethod]
    public async Task GetSyncStatuses_ReturnsList()
    {
        DateTime fromDate = DateTime.UtcNow;
        DateTime toDate = DateTime.UtcNow;
        List<PrnStatusSync> prnStatusSyncs = new List<PrnStatusSync>();
        _mockRepository
            .Setup(r => r.GetNpwdSyncStatuses(fromDate, toDate))
            .ReturnsAsync(prnStatusSyncs);

        var result = await _systemUnderTest.GetNpwdSyncStatuses(fromDate, toDate);

        result.Should().NotBeNull();
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_ReturnsRepsoneGotFromRepo()
    {
        var orgId = Guid.NewGuid();
        var request = _fixture.Create<PaginatedRequestDto>();
        var repoResponse = _fixture.Create<PaginatedResponseDto<PrnDto>>();

        _mockRepository
            .Setup(s => s.GetSearchPrnsForOrganisation(orgId, request))
            .ReturnsAsync(repoResponse);

        var result = await _systemUnderTest.GetSearchPrnsForOrganisation(orgId, request);
        result.Should().Be(repoResponse);
    }

    [TestMethod]
    public async Task GetModifiedNpwdPrnsbyDate_ReturnsModifiedPrns_WhenDataExists()
    {
        // Arrange
        var fromDate = DateTime.UtcNow.AddDays(-7);
        var toDate = DateTime.UtcNow;
        var mockPrns = new List<NpwdPrnUpdateStatus>
        {
            new()
            {
                EvidenceNo = "123",
                EvidenceStatusCode = "Modified",
                AccreditationYear = "2014",
            },
            new()
            {
                EvidenceNo = "456",
                EvidenceStatusCode = "Unchanged",
                AccreditationYear = "2014",
            },
        };

        _mockRepository
            .Setup(repo => repo.GetModifiedNpwdPrnsbyDate(fromDate, toDate))
            .ReturnsAsync(mockPrns);

        // Act
        var result = await _systemUnderTest.GetModifiedNpwdPrnsbyDate(fromDate, toDate);

        // Assert
        Assert.IsNotNull(result);
        CollectionAssert.AreEqual(mockPrns, result);
        _mockRepository.Verify(
            repo => repo.GetModifiedNpwdPrnsbyDate(fromDate, toDate),
            Times.Once
        );
    }

    [TestMethod]
    public async Task GetModifiedNpwdPrnsbyDate_ReturnsNull_WhenNoDataExists()
    {
        // Arrange
        var fromDate = DateTime.UtcNow.AddDays(-7);
        var toDate = DateTime.UtcNow;

        _mockRepository
            .Setup(repo => repo.GetModifiedNpwdPrnsbyDate(fromDate, toDate))
            .ReturnsAsync(null as List<NpwdPrnUpdateStatus>);

        // Act
        var result = await _systemUnderTest.GetModifiedNpwdPrnsbyDate(fromDate, toDate);

        // Assert
        Assert.IsNull(result);
        _mockRepository.Verify(
            repo => repo.GetModifiedNpwdPrnsbyDate(fromDate, toDate),
            Times.Once
        );
    }

    [TestMethod]
    public async Task GetModifiedPrnsbyDate_ReturnsModifiedPrns_WhenDataExists()
    {
        // Arrange
        var fromDate = DateTime.UtcNow.AddDays(-7);
        var toDate = DateTime.UtcNow;
        var mockPrns = new List<PrnUpdateStatus>
        {
            new()
            {
                PrnNumber = "123",
                PrnStatusId = 1,
                AccreditationYear = "2014",
                SourceSystemId = "SystemA",
            },
            new()
            {
                PrnNumber = "456",
                PrnStatusId = 2,
                AccreditationYear = "2014",
                SourceSystemId = "SystemB",
            },
        };

        _mockRepository
            .Setup(repo => repo.GetModifiedPrnsbyDate(fromDate, toDate))
            .ReturnsAsync(mockPrns);

        // Act
        var result = await _systemUnderTest.GetModifiedPrnsbyDate(fromDate, toDate);

        // Assert
        Assert.IsNotNull(result);
        CollectionAssert.AreEqual(mockPrns, result);
        _mockRepository.Verify(repo => repo.GetModifiedPrnsbyDate(fromDate, toDate), Times.Once);
    }

    [TestMethod]
    public async Task GetModifiedPrnsbyDate_ReturnsNull_WhenNoDataExists()
    {
        // Arrange
        var fromDate = DateTime.UtcNow.AddDays(-7);
        var toDate = DateTime.UtcNow;

        _mockRepository
            .Setup(repo => repo.GetModifiedPrnsbyDate(fromDate, toDate))
            .ReturnsAsync(null as List<PrnUpdateStatus>);

        // Act
        var result = await _systemUnderTest.GetModifiedPrnsbyDate(fromDate, toDate);

        // Assert
        Assert.IsNull(result);
        _mockRepository.Verify(repo => repo.GetModifiedPrnsbyDate(fromDate, toDate), Times.Once);
    }

    [TestMethod]
    public async Task SaveEprnDetails_SavesValidData()
    {
        _mockRepository.Setup(s => s.SavePrnDetails(It.IsAny<Eprn>())).ReturnsAsync((Eprn e) => e);
        var dto = DataGenerator.CreateValidSavePrnDetailsRequest();
        var eprn = await _systemUnderTest.SaveEprnDetails(PrnMapper.CreateMapper().Map<Eprn>(dto));
        dto.Should().BeEquivalentTo(eprn, o => o.ExcludingMissingMembers());
    }

    [TestMethod]
    [DataRow(nameof(SavePrnDetailsRequest.PrnSignatory), PrnConstants.MaxLengthPrnSignatory)]
    [DataRow(
        nameof(SavePrnDetailsRequest.PrnSignatoryPosition),
        PrnConstants.MaxLengthPrnSignatoryPosition
    )]
    [DataRow(nameof(SavePrnDetailsRequest.IssuedByOrg), PrnConstants.MaxLengthIssuedByOrg)]
    [DataRow(
        nameof(SavePrnDetailsRequest.OrganisationName),
        PrnConstants.MaxLengthOrganisationName
    )]
    [DataRow(
        nameof(SavePrnDetailsRequest.AccreditationNumber),
        PrnConstants.MaxLengthAccreditationNumber
    )]
    [DataRow(
        nameof(SavePrnDetailsRequest.ReprocessorExporterAgency),
        PrnConstants.MaxLengthReprocessorExporterAgency
    )]
    [DataRow(
        nameof(SavePrnDetailsRequest.ReprocessingSite),
        PrnConstants.MaxLengthReprocessingSite
    )]
    [DataRow(nameof(SavePrnDetailsRequest.IssuerNotes), PrnConstants.MaxLengthIssuerNotes)]
    public async Task ShouldNotTruncateFieldsWithLimits(string propertyName, int length)
    {
        _mockRepository.Setup(s => s.SavePrnDetails(It.IsAny<Eprn>())).ReturnsAsync((Eprn e) => e);
        var model = DataGenerator.CreateValidSavePrnDetailsRequest();
        model.SourceSystemId = Guid.NewGuid().ToString();
        var expected = new string('A', length);
        model.GetType().GetProperty(propertyName)!.SetValue(model, expected);

        var eprn = await _systemUnderTest.SaveEprnDetails(
            PrnMapper.CreateMapper().Map<Eprn>(model)
        );
        eprn.GetType().GetProperty(propertyName).GetValue(eprn)!.ToString().Should().Be(expected);
    }

    [TestMethod]
    [DataRow(nameof(SavePrnDetailsRequest.PrnSignatory), PrnConstants.MaxLengthPrnSignatory)]
    [DataRow(nameof(SavePrnDetailsRequest.IssuedByOrg), PrnConstants.MaxLengthIssuedByOrg)]
    [DataRow(
        nameof(SavePrnDetailsRequest.OrganisationName),
        PrnConstants.MaxLengthOrganisationName
    )]
    [DataRow(
        nameof(SavePrnDetailsRequest.AccreditationNumber),
        PrnConstants.MaxLengthAccreditationNumber
    )]
    public async Task ShouldTruncateFieldsThatExceedLimits(string propertyName, int length)
    {
        _mockRepository.Setup(s => s.SavePrnDetails(It.IsAny<Eprn>())).ReturnsAsync((Eprn e) => e);
        var model = DataGenerator.CreateValidSavePrnDetailsRequest();
        model.SourceSystemId = Guid.NewGuid().ToString();
        var expected = new string('A', length - 3) + "...";
        model.GetType().GetProperty(propertyName)!.SetValue(model, expected + 1);

        var eprn = await _systemUnderTest.SaveEprnDetails(
            PrnMapper.CreateMapper().Map<Eprn>(model)
        );
        eprn.GetType().GetProperty(propertyName).GetValue(eprn)!.ToString().Should().Be(expected);
    }

    [TestMethod]
    public async Task SavePrnDetails_ReturnsWithoutError_OnSuccessfullySave()
    {
        _mockRepository
            .Setup(s => s.SavePrnDetails(It.IsAny<Eprn>()))
            .Returns(Task.FromResult(_fixture.Create<Eprn>()));
        var dto = DataGenerator.CreateValidSaveNpwdPrnDetailsRequest();
        await _systemUnderTest.SaveNpwdPrnDetails(dto);
        _mockRepository.Verify(x => x.SavePrnDetails(It.IsAny<Eprn>()), Times.Once());
    }

    [TestMethod]
    public async Task SavePrnDetails_ThrowsException_OnRepositoryError()
    {
        _mockRepository.Setup(s => s.SavePrnDetails(It.IsAny<Eprn>())).Throws<Exception>();

        var dto = DataGenerator.CreateValidSaveNpwdPrnDetailsRequest();

        var call = () => _systemUnderTest.SaveNpwdPrnDetails(dto);
        await call.Should().ThrowAsync<Exception>();
        _mockRepository.Verify(x => x.SavePrnDetails(It.IsAny<Eprn>()), Times.Once());
    }

    [TestMethod]
    [DataRow("EA26899222", false)]
    [DataRow("EX26899222", true)]
    [DataRow("SX26899222", true)]
    public async Task SavePrnDetails_SetsIsExportCorrectly_BeforeSaving(
        string evidenceNo,
        bool expectedIsExportValue
    )
    {
        Eprn createdEntity = null;

        _mockRepository
            .Setup(s => s.SavePrnDetails(It.IsAny<Eprn>()))
            .Callback<Eprn>(x => createdEntity = x);

        var dto = DataGenerator.CreateValidSaveNpwdPrnDetailsRequest();

        // OVerride Evidence no with input argument from Test data
        dto.EvidenceNo = evidenceNo;

        await _systemUnderTest.SaveNpwdPrnDetails(dto);
        _mockRepository.Verify(x => x.SavePrnDetails(It.IsAny<Eprn>()), Times.Once());

        createdEntity.IsExport.Should().Be(expectedIsExportValue);
    }

    [TestMethod]
    public async Task SavePrnDetails_CheckIsExport_ReturningFalse()
    {
        Eprn createdEntity = null;
        string evidenceNo = string.Empty;
        bool expectedIsExportValue = false;

        _mockRepository
            .Setup(s => s.SavePrnDetails(It.IsAny<Eprn>()))
            .Callback<Eprn>(x => createdEntity = x);

        var dto = DataGenerator.CreateValidSaveNpwdPrnDetailsRequest();

        // OVerride Evidence no with input argument from Test data
        dto.EvidenceNo = evidenceNo;

        await _systemUnderTest.SaveNpwdPrnDetails(dto);
        _mockRepository.Verify(x => x.SavePrnDetails(It.IsAny<Eprn>()), Times.Once());

        createdEntity.IsExport.Should().Be(expectedIsExportValue);
    }

    [TestMethod]
    public async Task SavePrnDetails_SetsDatesCorrectly_BeforeSaving()
    {
        Eprn prn = null;
        DateTime? issuedDate = DateTime.UtcNow.AddDays(-5);
        DateTime statusUpdatedDate = DateTime.UtcNow.AddDays(-2);

        _mockRepository.Setup(s => s.SavePrnDetails(It.IsAny<Eprn>())).Callback<Eprn>(x => prn = x);

        var dto = _fixture.Create<SaveNpwdPrnDetailsRequest>();
        dto.EvidenceStatusCode = EprnStatus.AWAITINGACCEPTANCE;
        dto.IssueDate = issuedDate;
        dto.StatusDate = statusUpdatedDate;

        await _systemUnderTest.SaveNpwdPrnDetails(dto);

        prn.CreatedOn.Should().Be(default);
        prn.IssueDate.Should().Be(issuedDate);
        prn.LastUpdatedDate.Should().Be(default);
        prn.StatusUpdatedOn.Should().Be(statusUpdatedDate);
    }

    [TestMethod]
    public async Task SavePrnDetails_WhenCancelled_SetsDatesCorrectly_BeforeSaving()
    {
        Eprn prn = null;
        DateTime? issuedDate = DateTime.UtcNow.AddDays(-5);
        DateTime statusUpdatedDate = DateTime.UtcNow.AddDays(-2);

        _mockRepository.Setup(s => s.SavePrnDetails(It.IsAny<Eprn>())).Callback<Eprn>(x => prn = x);

        var dto = _fixture.Create<SaveNpwdPrnDetailsRequest>();
        dto.CancelledDate = statusUpdatedDate.AddDays(1);
        dto.EvidenceStatusCode = EprnStatus.CANCELLED;
        dto.IssueDate = issuedDate;
        dto.StatusDate = statusUpdatedDate;

        await _systemUnderTest.SaveNpwdPrnDetails(dto);

        prn.CreatedOn.Should().Be(default);
        prn.IssueDate.Should().Be(issuedDate);
        prn.LastUpdatedDate.Should().Be(default);
        prn.StatusUpdatedOn.Should().Be(statusUpdatedDate.AddDays(1));
    }

    [TestMethod]
    public async Task InsertPeprNpwdSyncPrns_throwsNotFoundIfNoPrnRecordsForEvidence()
    {
        var syncPrns = _fixture.CreateMany<InsertSyncedPrn>().ToList();

        _mockRepository
            .Setup(r => r.GetPrnsForPrnNumbers(It.IsAny<List<string>>()))
            .ReturnsAsync([]);

        await _systemUnderTest
            .Invoking(x => x.InsertPeprNpwdSyncPrns(syncPrns))
            .Should()
            .ThrowAsync<NotFoundException>();
    }

    [TestMethod]
    public async Task InsertPeprNpwdSyncPrns_CallsDBWithCorrectData()
    {
        var expectedPeprSync = new List<PEprNpwdSync>();
        var syncPrns = _fixture.CreateMany<InsertSyncedPrn>().ToList();
        var prns = _fixture.CreateMany<Eprn>().ToList();
        prns[0].PrnNumber = syncPrns[0].EvidenceNo;
        prns[1].PrnNumber = syncPrns[1].EvidenceNo;
        prns[2].PrnNumber = syncPrns[2].EvidenceNo;

        _mockRepository
            .Setup(r => r.GetPrnsForPrnNumbers(It.IsAny<List<string>>()))
            .ReturnsAsync(prns);
        _mockRepository
            .Setup(r => r.InsertPeprNpwdSyncPrns(It.IsAny<List<PEprNpwdSync>>()))
            .Callback<List<PEprNpwdSync>>(p => expectedPeprSync = p);

        await _systemUnderTest.InsertPeprNpwdSyncPrns(syncPrns);

        _mockRepository.Verify(
            x => x.InsertPeprNpwdSyncPrns(It.IsAny<List<PEprNpwdSync>>()),
            Times.Once()
        );

        expectedPeprSync.Count.Should().Be(3);
        expectedPeprSync.Select(p => p.PRNId).Should().BeEquivalentTo(prns.Select(p => p.Id));
        expectedPeprSync
            .Select(p => p.PRNStatusId)
            .Should()
            .BeEquivalentTo(syncPrns.Select(p => (int)p.EvidenceStatus));
    }

    [TestMethod]
    public async Task UpdateStatus_WithObligationYear_SetsObligationYearOnPrnAndHistory()
    {
        // Arrange
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2027"
            }
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        availablePrns[0].ObligationYear = "2026";

        PrnStatusHistory capturedHistory = null;
        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository.Setup(r => r.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()))
            .Callback<PrnStatusHistory>(h => capturedHistory = h);

        // Act
        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        // Assert
        availablePrns[0].ObligationYear.Should().Be("2027");
        capturedHistory.Should().NotBeNull();
        capturedHistory.ObligationYear.Should().Be("2027");
    }

    [TestMethod]
    public async Task UpdateStatus_WithNullObligationYear_DoesNotChangePrnObligationYear()
    {
        // Arrange
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = null
            }
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        availablePrns[0].ObligationYear = "2026";

        PrnStatusHistory capturedHistory = null;
        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository.Setup(r => r.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()))
            .Callback<PrnStatusHistory>(h => capturedHistory = h);

        // Act
        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        // Assert
        availablePrns[0].ObligationYear.Should().Be("2026");
        capturedHistory.Should().NotBeNull();
        capturedHistory.ObligationYear.Should().BeNull();
    }

    [TestMethod]
    public async Task UpdateStatus_WithEmptyObligationYear_DoesNotChangePrnObligationYear()
    {
        // Arrange
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = ""
            }
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        availablePrns[0].ObligationYear = "2026";

        PrnStatusHistory capturedHistory = null;
        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository.Setup(r => r.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()))
            .Callback<PrnStatusHistory>(h => capturedHistory = h);

        // Act
        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        // Assert
        availablePrns[0].ObligationYear.Should().Be("2026");
        capturedHistory.Should().NotBeNull();
        capturedHistory.ObligationYear.Should().Be("");
    }

    [TestMethod]
    public async Task UpdateStatus_MultipleUpdates_SetsObligationYearCorrectlyPerPrn()
    {
        // Arrange
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(3).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2027"
            },
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[1].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = null
            },
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[2].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026"
            }
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        availablePrns[0].ObligationYear = "2026";
        availablePrns[1].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        availablePrns[1].ObligationYear = "2026";
        availablePrns[2].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        availablePrns[2].ObligationYear = "2026";

        var capturedHistories = new List<PrnStatusHistory>();
        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository.Setup(r => r.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()))
            .Callback<PrnStatusHistory>(h => capturedHistories.Add(h));

        // Act
        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        // Assert
        availablePrns[0].ObligationYear.Should().Be("2027");
        availablePrns[1].ObligationYear.Should().Be("2026");
        availablePrns[2].ObligationYear.Should().Be("2026");

        capturedHistories.Count.Should().Be(3);
        capturedHistories[0].ObligationYear.Should().Be("2027");
        capturedHistories[1].ObligationYear.Should().BeNull();
        capturedHistories[2].ObligationYear.Should().Be("2026");
    }
    [TestMethod]
    public async Task UpdateStatus_WithExpectedStatusAndEmptyObligationYear_PassesNullYearToRepositoryAndHistory()
    {
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = string.Empty,
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            },
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    availablePrns[0].Id,
                    EprnStatus.AWAITINGACCEPTANCE,
                    EprnStatus.ACCEPTED,
                    userId,
                    It.IsAny<DateTime>(),
                    null
                )
            )
            .ReturnsAsync(1);

        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        _mockRepository.Verify(
            x => x.AddPrnStatusHistory(It.Is<PrnStatusHistory>(h => h.ObligationYear == null)),
            Times.Once()
        );
    }

    [TestMethod]
    public async Task UpdateStatus_WithExpectedStatus_HistoryUsesTheSameTimestampAndUserAsTheUpdate()
    {
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026",
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            },
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        DateTime? updateDate = null;
        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    It.IsAny<int>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                )
            )
            .Callback<int, EprnStatus, EprnStatus, Guid, DateTime, string>((_, _, _, _, date, _) => updateDate = date)
            .ReturnsAsync(1);

        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        updateDate.Should().NotBeNull();
        _mockRepository.Verify(
            x =>
                x.AddPrnStatusHistory(
                    It.Is<PrnStatusHistory>(h =>
                        h.CreatedOn == updateDate
                        && h.CreatedByUser == userId
                        && h.PrnStatusIdFk == (int)EprnStatus.ACCEPTED
                        && h.PrnIdFk == availablePrns[0].Id
                    )
                ),
            Times.Once()
        );
    }

    [TestMethod]
    public async Task UpdateStatus_WithExpectedStatusThatNoLongerMatches_ConflictNamesThePrnAndExpectedStatus()
    {
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026",
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            },
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    It.IsAny<int>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(0);

        var act = () => _systemUnderTest.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        await act.Should()
            .ThrowAsync<ConflictException>()
            .WithMessage($"{availablePrns[0].ExternalId} is no longer AWAITINGACCEPTANCE*");
    }

    [TestMethod]
    public async Task UpdateStatus_MixedBatch_GuardsOnlyThePrnThatHasExpectedStatus()
    {
        var orgId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(2).ToList();
        var guarded = availablePrns[0];
        var unguarded = availablePrns[1];
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = guarded.ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026",
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            },
            new PrnUpdateStatusDto
            {
                PrnId = unguarded.ExternalId,
                Status = EprnStatus.REJECTED,
                ExpectedStatus = null,
            },
        };

        guarded.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        unguarded.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    guarded.Id,
                    EprnStatus.AWAITINGACCEPTANCE,
                    EprnStatus.ACCEPTED,
                    userId,
                    It.IsAny<DateTime>(),
                    "2026"
                )
            )
            .ReturnsAsync(1);

        await _systemUnderTest.UpdateStatus(orgId, userId, prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        _mockRepository.Verify(
            x =>
                x.UpdatePrnStatusIfCurrent(
                    It.IsAny<int>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                ),
            Times.Once()
        );
        _mockRepository.Verify(
            x => x.AddPrnStatusHistory(It.Is<PrnStatusHistory>(h => h.PrnIdFk == unguarded.Id)),
            Times.Once()
        );
        _mockRepository.Verify(
            x => x.SaveTransaction(It.IsAny<IDbContextTransaction>()),
            Times.Once()
        );
    }

    [TestMethod]
    public async Task UpdateStatus_WithExpectedStatusWhenPrnAlreadyHasTheTargetStatus_StillConflicts()
    {
        // An explicit expected status must still be checked when the target status already matches.
        var orgId = Guid.NewGuid();
        var availablePrns = _fixture.CreateMany<Eprn>(1).ToList();
        var prnUpdates = new List<PrnUpdateStatusDto>
        {
            new PrnUpdateStatusDto
            {
                PrnId = availablePrns[0].ExternalId,
                Status = EprnStatus.ACCEPTED,
                ObligationYear = "2026",
                ExpectedStatus = EprnStatus.AWAITINGACCEPTANCE,
            },
        };

        availablePrns[0].PrnStatusId = (int)EprnStatus.ACCEPTED;

        _mockRepository.Setup(r => r.GetAllPrnByOrganisationId(orgId)).ReturnsAsync(availablePrns);
        _mockRepository
            .Setup(r =>
                r.UpdatePrnStatusIfCurrent(
                    It.IsAny<int>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<EprnStatus>(),
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(0);

        await _systemUnderTest
            .Invoking(x => x.UpdateStatus(orgId, Guid.NewGuid(), prnUpdates, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)))
            .Should()
            .ThrowAsync<ConflictException>();

        _mockRepository.Verify(
            x => x.AddPrnStatusHistory(It.IsAny<PrnStatusHistory>()),
            Times.Never()
        );
    }
}

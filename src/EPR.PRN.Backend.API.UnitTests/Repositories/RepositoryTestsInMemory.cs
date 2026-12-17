using AutoFixture;
using EPR.PRN.Backend.API.Common.Constants;
using EPR.PRN.Backend.API.Common.Dto;
using EPR.PRN.Backend.API.Common.Enums;
using EPR.PRN.Backend.API.Dto;
using EPR.PRN.Backend.API.Repositories;
using EPR.PRN.Backend.API.UnitTests.Helpers;
using EPR.PRN.Backend.Data;
using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.Repositories;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;

namespace EPR.PRN.Backend.API.UnitTests.Repositories;

[TestClass]
public class RepositoryTestsInMemory
{
    private Mock<ILogger<Repository>> _mockLogger;
    private Mock<IConfiguration> _configurationMock;

    private EprContext _context;
    private Repository _repository;
    private readonly Fixture _fixture = new();

    [TestInitialize]
    public void Setup()
    {
        var options = new DbContextOptionsBuilder<EprContext>()
            .UseInMemoryDatabase(databaseName: "TestDatabase")
            .Options;
        _context = new EprContext(options);
        _mockLogger = new Mock<ILogger<Repository>>();
        _configurationMock = new Mock<IConfiguration>();
        _configurationMock.Setup(c => c["LogPrefix"]).Returns("[EPR.PRN.Backend]");

        _repository = new Repository(_context, _mockLogger.Object, _configurationMock.Object);
        var orgId = Guid.NewGuid();
        var eprns = new List<Eprn>
        {
            CreateEprn(
                orgId,
                "searchTerm1",
                "Org1",
                "OrgName1",
                "Material1",
                "ProducerAgency1",
                "ReprocessorExporterAgency1",
                "IssuerReference1",
                "AccreditationNumber1",
                "ReprocessingSite1",
                2023,
                2023,
                "PackagingProducer1"
            ),
            CreateEprn(
                orgId,
                "searchTerm2",
                "Org2",
                "OrgName2",
                "Material2",
                "ProducerAgency2",
                "ReprocessorExporterAgency2",
                "IssuerReference2",
                "AccreditationNumber2",
                "ReprocessingSite2",
                2023,
                2023,
                "PackagingProducer2"
            ),
        };
        _context.Prn.AddRange(eprns);
        _context.SaveChanges();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_WithSearchTerm_FiltersResults()
    {
        // Arrange
        var orgId = (await _context.Prn.FirstAsync(CancellationToken.None)).OrganisationId;
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = "searchTerm",
        };
        // Act
        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);
        // Assert
        Assert.IsNotNull(result);
        Assert.HasCount(2, result.Items);
        Assert.IsTrue(result.Items.Any(i => i.PrnNumber.Contains("searchTerm")));
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_MapsAllProjectedFields()
    {
        var sourcePrn = await _context.Prn.FirstAsync(CancellationToken.None);
        sourcePrn.TonnageValue = 100;
        sourcePrn.PrnStatusId = (int)EprnStatus.ACCEPTED;
        sourcePrn.PrnSignatory = "Signatory";
        sourcePrn.PrnSignatoryPosition = "Director";
        sourcePrn.IssueDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        sourcePrn.ProcessToBeUsed = "R3";
        sourcePrn.IssuerNotes = "Issuer notes";
        sourcePrn.DecemberWaste = true;
        sourcePrn.CreatedOn = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        sourcePrn.LastUpdatedDate = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        sourcePrn.StatusUpdatedOn = new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        sourcePrn.IsExport = true;
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(
            sourcePrn.OrganisationId,
            new PaginatedRequestDto { Page = 1, PageSize = 10 }
        );
        var prn = result.Items.Single(x => x.ExternalId == sourcePrn.ExternalId);

        prn.ExternalId.Should().Be(sourcePrn.ExternalId);
        prn.PrnNumber.Should().Be(sourcePrn.PrnNumber);
        prn.OrganisationId.Should().Be(sourcePrn.OrganisationId);
        prn.MaterialName.Should().Be(sourcePrn.MaterialName);
        prn.OrganisationName.Should().Be(sourcePrn.OrganisationName);
        prn.CreatedOn.Should().Be(sourcePrn.CreatedOn);
        prn.TonnageValue.Should().Be(sourcePrn.TonnageValue);
        prn.PrnStatusId.Should().Be(sourcePrn.PrnStatusId);
        prn.PrnStatus.Should().Be((EprnStatus)sourcePrn.PrnStatusId);
        prn.PrnSignatory.Should().Be(sourcePrn.PrnSignatory);
        prn.PrnSignatoryPosition.Should().Be(sourcePrn.PrnSignatoryPosition);
        prn.IssuedByOrg.Should().Be(sourcePrn.IssuedByOrg);
        prn.IssueDate.Should().Be(sourcePrn.IssueDate);
        prn.ProcessToBeUsed.Should().Be(sourcePrn.ProcessToBeUsed);
        prn.IssuerNotes.Should().Be(sourcePrn.IssuerNotes);
        prn.DecemberWaste.Should().Be(sourcePrn.DecemberWaste);
        prn.AccreditationNumber.Should().Be(sourcePrn.AccreditationNumber);
        prn.ReprocessingSite.Should().Be(sourcePrn.ReprocessingSite);
        prn.AccreditationYear.Should().Be(sourcePrn.AccreditationYear);
        prn.ObligationYear.Should().Be(sourcePrn.ObligationYear);
        prn.LastUpdatedDate.Should().Be(sourcePrn.LastUpdatedDate);
        prn.StatusUpdatedOn.Should().Be(sourcePrn.StatusUpdatedOn);
        prn.IsExport.Should().Be(sourcePrn.IsExport);
        prn.ReprocessorExporterAgency.Should().Be(sourcePrn.ReprocessorExporterAgency);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Returns_CorrectResults()
    {
        var orgId = (await _context.Prn.FirstAsync(CancellationToken.None)).OrganisationId;
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = "searchTerm1",
        };
        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);
        Assert.HasCount(1, result.Items);
        Assert.AreEqual("searchTerm1", result.Items[0].PrnNumber);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Returns_Empty_When_NoMatch()
    {
        var orgId = (await _context.Prn.FirstAsync(CancellationToken.None)).OrganisationId;
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = "nonexistent",
        };
        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);
        Assert.HasCount(0, result.Items);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Paginates_Correctly()
    {
        var orgId = (await _context.Prn.FirstAsync(CancellationToken.None)).OrganisationId;
        var request = new PaginatedRequestDto { Page = 1, PageSize = 1 };
        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);
        Assert.HasCount(1, result.Items);
        Assert.AreEqual(2, result.TotalItems);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Filters_By_SearchTerm()
    {
        var orgId = (await _context.Prn.FirstAsync(CancellationToken.None)).OrganisationId;
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = "Org2",
        };
        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);
        Assert.HasCount(1, result.Items);
        Assert.AreEqual("Org2", result.Items[0].IssuedByOrg);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_ReturnsEmptyResponse_WhenNoResults()
    {
        // Arrange
        var orgId = Guid.NewGuid(); // Use a new GUID to ensure no matching records
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = null,
            SortBy = null,
        };
        // Act
        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);
        // Assert
        Assert.IsNotNull(result);
        Assert.HasCount(0, result.Items);
        Assert.AreEqual(0, result.TotalItems);
        Assert.AreEqual(request.Page, result.CurrentPage);
        Assert.AreEqual(request.PageSize, result.PageSize);
        Assert.AreEqual(request.Search, result.SearchTerm);
        Assert.AreEqual(request.FilterBy, result.FilterBy);
        Assert.AreEqual(request.SortBy, result.SortBy);
    }

    [TestMethod]
    [DataRow(PrnConstants.Filters.AcceptedAll, EprnStatus.ACCEPTED, PrnConstants.Materials.Wood)]
    [DataRow(PrnConstants.Filters.CancelledAll, EprnStatus.CANCELLED, PrnConstants.Materials.Wood)]
    [DataRow(PrnConstants.Filters.RejectedAll, EprnStatus.REJECTED, PrnConstants.Materials.Wood)]
    [DataRow(
        PrnConstants.Filters.AwaitingAll,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.Wood
    )]
    [DataRow(
        PrnConstants.Filters.AwaitingAluminium,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.Aluminium
    )]
    [DataRow(
        PrnConstants.Filters.AwaitingGlassOther,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.GlassOther
    )]
    [DataRow(
        PrnConstants.Filters.AwaitingGlassMelt,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.GlassMelt
    )]
    [DataRow(
        PrnConstants.Filters.AwaitngPaperFiber,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.PaperFiber
    )]
    [DataRow(
        PrnConstants.Filters.AwaitngPaperFiber,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.Fibre
    )]
    [DataRow(
        PrnConstants.Filters.AwaitngPlastic,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.Plastic
    )]
    [DataRow(
        PrnConstants.Filters.AwaitngSteel,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.Steel
    )]
    [DataRow(
        PrnConstants.Filters.AwaitngWood,
        EprnStatus.AWAITINGACCEPTANCE,
        PrnConstants.Materials.Wood
    )]
    public async Task GetSearchPrnsForOrganisation_Filter_Result_AsPerPassedFilterParameter(
        string filterBy,
        EprnStatus status,
        string material
    )
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = filterBy,
            SortBy = null,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.MaterialName, material)
            .With(x => x.PrnStatusId, 10)
            .CreateMany()
            .ToArray();

        //Assign passed status to first element and only this should present on result
        data[0].PrnStatusId = (int)status;

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(1);
        result
            .Items.Should()
            .ContainSingle()
            .Which.Should()
            .Match<PrnDto>(x =>
                x.ExternalId == data[0].ExternalId && x.PrnNumber == data[0].PrnNumber
            );
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Filter_Result_ReturnAll_IfFilterByISAnthingThanAboveListed()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = null,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .CreateMany()
            .ToArray();

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(data.Length);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Sort_Result_AsPerTonnage()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = PrnConstants.Sorts.TonnageAsc,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.TonnageValue, 100)
            .CreateMany()
            .ToArray();

        data[0].TonnageValue = 200;

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[2].ExternalId.Should().Be(data[0].ExternalId);

        //Asserting desc
        request.SortBy = PrnConstants.Sorts.TonnageDesc;
        result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[0].ExternalId.Should().Be(data[0].ExternalId);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Sort_Result_AsPerMaterial()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = PrnConstants.Sorts.MaterialAsc,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.MaterialName, "Plastic")
            .CreateMany()
            .ToArray();

        data[0].MaterialName = PrnConstants.Materials.Aluminium;

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[0].ExternalId.Should().Be(data[0].ExternalId);

        //Asserting desc
        request.SortBy = PrnConstants.Sorts.MaterialDesc;
        result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[2].ExternalId.Should().Be(data[0].ExternalId);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Sort_Result_AsIssueDate()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = PrnConstants.Sorts.IssueDateDesc,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.IssueDate, DateTime.UtcNow.AddHours(-3))
            .CreateMany()
            .ToArray();

        data[0].IssueDate = DateTime.UtcNow;

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[0].ExternalId.Should().Be(data[0].ExternalId);

        //Asserting desc
        request.SortBy = PrnConstants.Sorts.IssueDateAsc;
        result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[2].ExternalId.Should().Be(data[0].ExternalId);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Sort_Result_AsIssuedBy()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = PrnConstants.Sorts.IssuedByDesc,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.IssuedByOrg, "Alpa")
            .CreateMany()
            .ToArray();

        data[0].IssuedByOrg = "Beta";

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[0].ExternalId.Should().Be(data[0].ExternalId);

        //Asserting desc
        request.SortBy = PrnConstants.Sorts.IssuedByAsc;
        result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[2].ExternalId.Should().Be(data[0].ExternalId);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Sort_Result_AsDecemberWaste()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = PrnConstants.Sorts.DescemberWasteDesc,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.DecemberWaste, false)
            .CreateMany()
            .ToArray();

        data[2].DecemberWaste = true;

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[0].ExternalId.Should().Be(data[2].ExternalId);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_Sort_Result_AsIssueDate_IfNoSortByPassed()
    {
        var request = new PaginatedRequestDto
        {
            Page = 1,
            PageSize = 10,
            Search = null,
            FilterBy = "NO filter",
            SortBy = null,
        };

        var orgId = Guid.NewGuid();

        var data = _fixture
            .Build<Eprn>()
            .With(x => x.OrganisationId, orgId)
            .Without(x => x.Id)
            .With(x => x.IssueDate, DateTime.UtcNow.AddHours(-3))
            .CreateMany()
            .ToArray();

        data[2].IssueDate = DateTime.UtcNow;

        _context.Prn.AddRange(data);
        await _context.SaveChangesAsync(CancellationToken.None);

        var result = await _repository.GetSearchPrnsForOrganisation(orgId, request);

        result.TotalItems.Should().Be(3);
        result.Items[0].ExternalId.Should().Be(data[2].ExternalId);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_WithAcceptableIntoYear_FiltersBeforePaging()
    {
        var orgId = Guid.NewGuid();
        var repository = new Repository(
            _context,
            _mockLogger.Object,
            _configurationMock.Object,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero))
        );
        _context.Prn.AddRange(
            CreateAwaitingEprn(orgId, "STD-2026", 2026, false),
            CreateAwaitingEprn(orgId, "STD-2025", 2025, false),
            CreateAwaitingEprn(orgId, "DEC-2026", 2026, true),
            CreateAwaitingEprn(orgId, "DEC-2025", 2025, true)
        );
        _context.SaveChanges();

        var for2026 = await repository.GetSearchPrnsForOrganisation(
            orgId,
            new PaginatedRequestDto
            {
                Page = 2,
                PageSize = 2,
                FilterBy = "awaiting-all",
                SortBy = "tonnage-asc",
                AcceptableIntoYear = 2026,
            }
        );
        var for2027 = await repository.GetSearchPrnsForOrganisation(
            orgId,
            new PaginatedRequestDto
            {
                Page = 1,
                PageSize = 20,
                FilterBy = "awaiting-all",
                AcceptableIntoYear = 2027,
            }
        );

        for2026.TotalItems.Should().Be(3);
        for2026.Items.Should().HaveCount(1);
        for2027.TotalItems.Should().Be(1);
        for2027.Items.Select(x => x.PrnNumber).Should().Equal("DEC-2026");
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_WithoutAcceptableIntoYear_DoesNotFilterByYear()
    {
        var orgId = Guid.NewGuid();
        _context.Prn.AddRange(
            CreateAwaitingEprn(orgId, "STD-2026", 2026, false),
            CreateAwaitingEprn(orgId, "STD-2020", 2020, false)
        );
        _context.SaveChanges();

        var result = await _repository.GetSearchPrnsForOrganisation(
            orgId,
            new PaginatedRequestDto { Page = 1, PageSize = 20, FilterBy = "awaiting-all" }
        );

        result.TotalItems.Should().Be(2);
    }

    // Notes: STD-n is a standard note and DEC-n a December waste note with obligation year n, all awaiting acceptance.
    // The expected lists are written out by hand from the rule's documented behaviour, not computed by the rule.
    [TestMethod]
    [DataRow("2026-11-15T12:00:00Z", 2026, "STD-2026,DEC-2025,DEC-2026")]
    [DataRow("2026-11-15T12:00:00Z", 2027, "")]
    [DataRow("2026-12-15T12:00:00Z", 2026, "STD-2026,DEC-2025,DEC-2026")]
    [DataRow("2026-12-15T12:00:00Z", 2027, "DEC-2026")]
    [DataRow("2027-01-31T12:00:00Z", 2026, "STD-2026,DEC-2025,DEC-2026")]
    [DataRow("2027-01-31T12:00:00Z", 2027, "DEC-2026")]
    [DataRow("2027-02-01T12:00:00Z", 2026, "")]
    [DataRow("2027-02-01T12:00:00Z", 2027, "STD-2027,DEC-2026,DEC-2027")]
    [DataRow("2027-12-15T12:00:00Z", 2027, "STD-2027,DEC-2026,DEC-2027")]
    [DataRow("2027-12-15T12:00:00Z", 2028, "DEC-2027")]
    public async Task AcceptableIntoYear_ListAndCount_AgreeForEveryNoteTypeAndYear(
        string now,
        int year,
        string expectedNotes
    )
    {
        var orgId = Guid.NewGuid();
        var timeProvider = new FixedTimeProvider(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));
        var repository = new Repository(_context, _mockLogger.Object, _configurationMock.Object, timeProvider);
        var prnRepository = new PrnRepository(_context, timeProvider);
        foreach (var obligationYear in new[] { 2025, 2026, 2027 })
        {
            _context.Prn.Add(CreateAwaitingEprn(orgId, $"STD-{obligationYear}", obligationYear, false));
            _context.Prn.Add(CreateAwaitingEprn(orgId, $"DEC-{obligationYear}", obligationYear, true));
        }
        _context.SaveChanges();
        var expected = expectedNotes.Length == 0 ? [] : expectedNotes.Split(',');

        var list = await repository.GetSearchPrnsForOrganisation(
            orgId,
            new PaginatedRequestDto
            {
                Page = 1,
                PageSize = 20,
                FilterBy = "awaiting-all",
                AcceptableIntoYear = year,
            }
        );
        var count = await prnRepository.GetAwaitingAcceptanceCount(orgId, year);

        list.Items.Select(x => x.PrnNumber).Should().BeEquivalentTo(expected);
        list.TotalItems.Should().Be(expected.Length);
        count.Should().Be(list.TotalItems);
    }

    [TestMethod]
    public async Task GetSearchPrnsForOrganisation_WithObligationYear_FiltersBeforePagingAndKeepsAllStatuses()
    {
        var orgId = Guid.NewGuid();
        var accepted = CreateAwaitingEprn(orgId, "ACCEPTED-2026", 2026, false);
        accepted.PrnStatusId = (int)EprnStatus.ACCEPTED;
        var rejected = CreateAwaitingEprn(orgId, "REJECTED-2026", 2026, true);
        rejected.PrnStatusId = (int)EprnStatus.REJECTED;
        var decemberWaste = CreateAwaitingEprn(orgId, "DECEMBER-2027", 2027, true);
        decemberWaste.IssueDate = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);
        _context.Prn.AddRange(
            accepted,
            rejected,
            CreateAwaitingEprn(orgId, "AWAITING-2026", 2026, false),
            CreateAwaitingEprn(orgId, "PREVIOUS-2025", 2025, false),
            decemberWaste
        );
        await _context.SaveChangesAsync();
        var first = await _repository.GetSearchPrnsForOrganisation(orgId,
            new PaginatedRequestDto { ObligationYear = 2026, Page = 1, PageSize = 2 });
        var second = await _repository.GetSearchPrnsForOrganisation(orgId,
            new PaginatedRequestDto { ObligationYear = 2026, Page = 2, PageSize = 2 });
        first.TotalItems.Should().Be(3);
        second.TotalItems.Should().Be(3);
        first.Items.Should().HaveCount(2);
        second.Items.Should().ContainSingle();
        first.Items.Concat(second.Items).Select(prn => prn.PrnNumber)
            .Should().BeEquivalentTo("ACCEPTED-2026", "REJECTED-2026", "AWAITING-2026");
        first.TypeAhead.Should().NotContain("DECEMBER-2027");
        var unfiltered = await _repository.GetSearchPrnsForOrganisation(orgId,
            new PaginatedRequestDto { PageSize = 10 });
        unfiltered.TotalItems.Should().Be(5);
    }

    [TestMethod]
    public async Task ExportStreamsOnlyAssignedNotesForTheOrganisationInRequestedFieldOrder()
    {
        var org = Guid.NewGuid();
        _context.Prn.AddRange(
            CreateAwaitingEprn(org, "B", 2026, false),
            CreateAwaitingEprn(org, "A", 2026, false),
            CreateAwaitingEprn(org, "DEC", 2027, true),
            CreateAwaitingEprn(Guid.NewGuid(), "OTHER", 2026, false)
        );
        await _context.SaveChangesAsync();
        foreach (var note in _context.Prn.Where(n => n.OrganisationId == org))
            note.IssueDate = DateTime.UnixEpoch;
        await _context.SaveChangesAsync();
        string[] fields = ["prnStatus", "prnNumber", "organisationId"];
        var rows = new List<object[]>();
        await foreach (var row in _repository.ExportPrns(org, 2026, fields, null, CancellationToken.None))
            rows.Add(row);

        rows.Should().HaveCount(3);
        rows[0].Should().Equal(fields);
        rows[1].Should().Equal("AWAITINGACCEPTANCE", "A", org);
        rows[2].Should().Equal("AWAITINGACCEPTANCE", "B", org);
    }

    [TestMethod]
    public async Task ExportSortsByUnselectedFieldsAndProjectsOnlyRequestedValues()
    {
        var org = Guid.NewGuid();
        var a = CreateAwaitingEprn(org, "A", 2026, false);
        var b = CreateAwaitingEprn(org, "B", 2026, false);
        a.TonnageValue = b.TonnageValue = 10;
        _context.Prn.AddRange(a, b);
        await _context.SaveChangesAsync();
        var rows = new List<object[]>();
        await foreach (var row in _repository.ExportPrns(org, 2026, ["externalId"], "tonnageValue[asc],prnNumber[desc]", CancellationToken.None))
            rows.Add(row);
        rows[1].Should().Equal(b.ExternalId);
        rows[2].Should().Equal(a.ExternalId);
    }

    [TestMethod]
    [DataRow("IssueDate[desc]")]
    [DataRow("issueDate[desc],issueDate[asc]")]
    [DataRow("issueDate[DESC]")]
    [DataRow("issueDate")]
    [DataRow("signature[asc]")]
    public void ExportRejectsUnsupportedSort(string sort) => PrnExport.Valid(["prnNumber"], sort).Should().BeFalse();

    [TestMethod]
    public async Task ExportReturnsOnlyTheHeaderForAnEmptyYear()
    {
        string[] fields = ["prnNumber"];
        var rows = new List<object[]>();
        await foreach (var row in _repository.ExportPrns(Guid.NewGuid(), 2026, fields, null, CancellationToken.None))
            rows.Add(row);
        rows.Should().ContainSingle().Which.Should().Equal(fields);
    }

    [TestMethod]
    public async Task ExportReturnsTypedValuesAndNullsForAllSupportedFields()
    {
        var org = Guid.NewGuid();
        var note = CreateAwaitingEprn(org, "PRN", 2026, true);
        _context.Prn.Add(note);
        await _context.SaveChangesAsync();
        string[] fields = ["organisationId", "obligationYear", "prnNumber", "isExport", "prnStatus", "issuedByOrg",
            "organisationName", "accreditationNumber", "issueDate", "decemberWaste", "materialName", "processToBeUsed",
            "tonnageValue", "statusUpdatedOn", "lastUpdatedDate", "issuerNotes"];
        PrnExport.Valid(fields).Should().BeTrue();
        var rows = new List<object[]>();
        await foreach (var row in _repository.ExportPrns(org, 2026, fields, null, CancellationToken.None))
            rows.Add(row);
        rows[1].Should().Equal(org, "2026", "PRN", note.IsExport, "AWAITINGACCEPTANCE", note.IssuedByOrg,
            note.OrganisationName, note.AccreditationNumber, note.IssueDate, true, note.MaterialName, note.ProcessToBeUsed,
            note.TonnageValue, note.StatusUpdatedOn, note.LastUpdatedDate, note.IssuerNotes);
    }

    private static Eprn CreateAwaitingEprn(Guid orgId, string prnNumber, int obligationYear, bool decemberWaste)
    {
        var eprn = CreateEprn(
            orgId,
            prnNumber,
            "Issuer",
            "OrgName",
            "Plastic",
            "ProducerAgency",
            "ReprocessorExporterAgency",
            "IssuerReference",
            "AccreditationNumber",
            "ReprocessingSite",
            obligationYear,
            obligationYear,
            "PackagingProducer"
        );
        eprn.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;
        eprn.DecemberWaste = decemberWaste;
        eprn.TonnageValue = obligationYear + (decemberWaste ? 1 : 0);

        return eprn;
    }

    private static Eprn CreateEprn(
        Guid orgId,
        string prnNumber,
        string issuedByOrg,
        string organisationName,
        string materialName,
        string producerAgency,
        string reprocessorExporterAgency,
        string issuerReference,
        string accreditationNumber,
        string reprocessingSite,
        int accreditationYear,
        int obligationYear,
        string packagingProducer
    )
    {
        return new Eprn
        {
            OrganisationId = orgId,
            PrnNumber = prnNumber,
            IssuedByOrg = issuedByOrg,
            ExternalId = Guid.NewGuid(),
            OrganisationName = organisationName,
            MaterialName = materialName,
            ProducerAgency = producerAgency,
            ReprocessorExporterAgency = reprocessorExporterAgency,
            IssuerReference = issuerReference,
            AccreditationNumber = accreditationNumber,
            ReprocessingSite = reprocessingSite,
            AccreditationYear = accreditationYear.ToString(),
            ObligationYear = obligationYear.ToString(),
            PackagingProducer = packagingProducer,
            IssueDate = DateTime.Now,
            CreatedOn = DateTime.Now,
        };
    }

    private static Eprn CreateEprnEntityFromDto(SaveNpwdPrnDetailsRequest prn)
    {
        if (prn == null)
            return null;

        Eprn prnEntity = new()
        {
            AccreditationNumber = prn.AccreditationNo!,
            AccreditationYear = prn.AccreditationYear.ToString()!,
            DecemberWaste = prn.DecemberWaste!.Value,
            PrnNumber = prn.EvidenceNo!,
            PrnStatusId = (int)prn.EvidenceStatusCode!.Value,
            TonnageValue = prn.EvidenceTonnes!.Value,
            IssueDate = prn.IssueDate!.Value,
            IssuedByOrg = prn.IssuedByOrgName!,
            MaterialName = prn.EvidenceMaterial!,
            OrganisationName = prn.IssuedToOrgName!,
            OrganisationId = prn.IssuedToEPRId!.Value,
            IssuerNotes = prn.IssuerNotes,
            IssuerReference = prn.IssuerRef!,
            ObligationYear = prn.ObligationYear.ToString()!,
            PackagingProducer = string.Empty, // Not defined in NPWD to PRN mapping requirements
            PrnSignatory = prn.PrnSignatory,
            PrnSignatoryPosition = prn.PrnSignatoryPosition,
            ProducerAgency = prn.ProducerAgency!,
            ProcessToBeUsed = prn.RecoveryProcessCode,
            ReprocessingSite = prn.ReprocessorAgency,
            StatusUpdatedOn = prn.StatusDate,
            LastUpdatedDate = prn.StatusDate!.Value,
            ExternalId = Guid.Empty,
            ReprocessorExporterAgency = string.Empty, // Not defined in NPWD to PRN mapping requirements
            Signature = null, // Not defined in NPWD to PRN mapping requirements
        };

        return prnEntity;
    }

    [TestMethod]
    public async Task SavePrnDetails_SavesPrnAndHistory_Correctly()
    {
        var dto = new SaveNpwdPrnDetailsRequest()
        {
            AccreditationNo = "ABC",
            AccreditationYear = 2018,
            CancelledDate = DateTime.UtcNow.AddDays(-1),
            DecemberWaste = true,
            EvidenceMaterial = "Aluminium",
            EvidenceNo = Guid.NewGuid().ToString(),
            EvidenceStatusCode = EprnStatus.AWAITINGACCEPTANCE,
            EvidenceTonnes = 5000,
            IssueDate = DateTime.UtcNow.AddDays(-5),
            IssuedByNPWDCode = "NPWD367742",
            IssuedByOrgName = "ANB",
            IssuedToEPRId = Guid.NewGuid(),
            IssuedToNPWDCode = "NPWD557742",
            IssuedToOrgName = "ZNZ",
            IssuerNotes = "no notes",
            IssuerRef = "ANB-1123",
            MaterialOperationCode = "R-PLA",
            ObligationYear = 2025,
            PrnSignatory = "Pat Anderson",
            PrnSignatoryPosition = "Director",
            ProducerAgency = "TTL",
            RecoveryProcessCode = "N11",
            ReprocessorAgency = "BEX",
            StatusDate = DateTime.UtcNow,
        };

        var entity = CreateEprnEntityFromDto(dto);

        await _repository.SavePrnDetails(entity);

        var savedEnt = await _context.Prn.FirstOrDefaultAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );
        savedEnt.Should().NotBeNull();

        var savedHistory = await _context.PrnStatusHistory.FirstOrDefaultAsync(
            x => x.PrnIdFk == savedEnt.Id,
            CancellationToken.None
        );
        savedHistory.Should().NotBeNull();
    }

    [TestMethod]
    public async Task SavePrnDetails_UpdatePrn_Correctly()
    {
        var dto = new SaveNpwdPrnDetailsRequest()
        {
            AccreditationNo = "ABC",
            AccreditationYear = 2018,
            CancelledDate = DateTime.UtcNow.AddDays(-1),
            DecemberWaste = true,
            EvidenceMaterial = "Aluminium",
            EvidenceNo = Guid.NewGuid().ToString(),
            EvidenceStatusCode = EprnStatus.AWAITINGACCEPTANCE,
            EvidenceTonnes = 5000,
            IssueDate = DateTime.UtcNow.AddDays(-5),
            IssuedByNPWDCode = "NPWD367742",
            IssuedByOrgName = "ANB",
            IssuedToEPRId = Guid.NewGuid(),
            IssuedToNPWDCode = "NPWD557742",
            IssuedToOrgName = "ZNZ",
            IssuerNotes = "no notes",
            IssuerRef = "ANB-1123",
            MaterialOperationCode = "R-PLA",
            ObligationYear = 2025,
            PrnSignatory = "Pat Anderson",
            PrnSignatoryPosition = "Director",
            ProducerAgency = "TTL",
            RecoveryProcessCode = "N11",
            ReprocessorAgency = "BEX",
            StatusDate = DateTime.UtcNow,
        };

        var entity = CreateEprnEntityFromDto(dto);

        await _repository.SavePrnDetails(entity);

        var savedEnt = await _context.Prn.FirstOrDefaultAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );

        //updating
        var updatingEntity = CreateEprnEntityFromDto(dto);
        updatingEntity.MaterialName = "UpdatingMaterial";

        await _repository.SavePrnDetails(updatingEntity);

        var updatedEntity = await _context.Prn.FirstOrDefaultAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );

        savedEnt.ExternalId.Should().Be(updatedEntity.ExternalId);
        updatedEntity.MaterialName.Should().Be("UpdatingMaterial");
    }

    [TestMethod]
    public async Task SavePrnDetails_InsertsNewPrn_WithCorrectCreateAndUpdateDates()
    {
        var dto = new SaveNpwdPrnDetailsRequest()
        {
            AccreditationNo = "ABC",
            AccreditationYear = 2018,
            CancelledDate = DateTime.UtcNow.AddDays(-1),
            DecemberWaste = true,
            EvidenceMaterial = "Aluminium",
            EvidenceNo = Guid.NewGuid().ToString(),
            EvidenceStatusCode = EprnStatus.AWAITINGACCEPTANCE,
            EvidenceTonnes = 5000,
            IssueDate = DateTime.UtcNow.AddDays(-5),
            IssuedByNPWDCode = "NPWD367742",
            IssuedByOrgName = "ANB",
            IssuedToEPRId = Guid.NewGuid(),
            IssuedToNPWDCode = "NPWD557742",
            IssuedToOrgName = "ZNZ",
            IssuerNotes = "no notes",
            IssuerRef = "ANB-1123",
            MaterialOperationCode = "R-PLA",
            ObligationYear = 2025,
            PrnSignatory = "Pat Anderson",
            PrnSignatoryPosition = "Director",
            ProducerAgency = "TTL",
            RecoveryProcessCode = "N11",
            ReprocessorAgency = "BEX",
            StatusDate = DateTime.UtcNow.AddDays(-5),
        };

        var entity = CreateEprnEntityFromDto(dto);

        await _repository.SavePrnDetails(entity);

        var newPrn = await _context.Prn.SingleAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );
        newPrn.Should().NotBeNull();
        newPrn.CreatedOn.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));
        newPrn.LastUpdatedDate.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));
    }

    [TestMethod]
    public async Task SavePrnDetails_UpdatesPrn_WithCorrectCreateAndUpdateDates()
    {
        var dto = new SaveNpwdPrnDetailsRequest()
        {
            AccreditationNo = "ABC",
            AccreditationYear = 2018,
            CancelledDate = DateTime.UtcNow.AddDays(-1),
            DecemberWaste = true,
            EvidenceMaterial = "Aluminium",
            EvidenceNo = Guid.NewGuid().ToString(),
            EvidenceStatusCode = EprnStatus.AWAITINGACCEPTANCE,
            EvidenceTonnes = 5000,
            IssueDate = DateTime.UtcNow.AddDays(-5),
            IssuedByNPWDCode = "NPWD367742",
            IssuedByOrgName = "ANB",
            IssuedToEPRId = Guid.NewGuid(),
            IssuedToNPWDCode = "NPWD557742",
            IssuedToOrgName = "ZNZ",
            IssuerNotes = "no notes",
            IssuerRef = "ANB-1123",
            MaterialOperationCode = "R-PLA",
            ObligationYear = 2025,
            PrnSignatory = "Pat Anderson",
            PrnSignatoryPosition = "Director",
            ProducerAgency = "TTL",
            RecoveryProcessCode = "N11",
            ReprocessorAgency = "BEX",
            StatusDate = DateTime.UtcNow.AddDays(-5),
        };

        var entity = CreateEprnEntityFromDto(dto);
        await _repository.SavePrnDetails(entity);

        var newPrn = await _context.Prn.SingleAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );
        DateTime createdDate = newPrn.CreatedOn;
        DateTime updatedDate = newPrn.LastUpdatedDate;
        await _repository.SavePrnDetails(newPrn);

        var updatedPrn = await _context.Prn.SingleAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );
        updatedPrn.CreatedOn.Should().Be(createdDate);
        updatedPrn.LastUpdatedDate.Should().BeAfter(updatedDate);
    }

    [TestMethod]
    [DataRow(EprnStatus.ACCEPTED)]
    [DataRow(EprnStatus.CANCELLED)]
    [DataRow(EprnStatus.REJECTED)]
    public async Task SavePrnDetails_WhenIncomingPrnIsAwaitingAcceptance_UpdatesPrn_WithOriginalStatus(
        EprnStatus eOldStatus
    )
    {
        // Arrange
        var dto = new SaveNpwdPrnDetailsRequest()
        {
            AccreditationNo = "ABC",
            AccreditationYear = 2018,
            CancelledDate = DateTime.UtcNow.AddDays(-1),
            DecemberWaste = true,
            EvidenceMaterial = "Aluminium",
            EvidenceNo = Guid.NewGuid().ToString(),
            EvidenceStatusCode = eOldStatus,
            EvidenceTonnes = 5000,
            IssueDate = DateTime.UtcNow.AddDays(-5),
            IssuedByNPWDCode = "NPWD367742",
            IssuedByOrgName = "ANB",
            IssuedToEPRId = Guid.NewGuid(),
            IssuedToNPWDCode = "NPWD557742",
            IssuedToOrgName = "ZNZ",
            IssuerNotes = "no notes",
            IssuerRef = "ANB-1123",
            MaterialOperationCode = "R-PLA",
            ObligationYear = 2025,
            PrnSignatory = "Pat Anderson",
            PrnSignatoryPosition = "Director",
            ProducerAgency = "TTL",
            RecoveryProcessCode = "N11",
            ReprocessorAgency = "BEX",
            StatusDate = DateTime.UtcNow.AddDays(-5),
        };

        var entity = CreateEprnEntityFromDto(dto);
        await _repository.SavePrnDetails(entity);
        await _context.SaveChangesAsync(CancellationToken.None);

        var awaitingAcceptancePrn = await _context
            .Prn.AsNoTracking()
            .SingleAsync(x => x.PrnNumber == dto.EvidenceNo, CancellationToken.None);
        awaitingAcceptancePrn.PrnStatusId = (int)EprnStatus.AWAITINGACCEPTANCE;

        // Act
        await _repository.SavePrnDetails(awaitingAcceptancePrn);

        // Assert
        var updatedPrn = await _context.Prn.SingleAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );
        updatedPrn.PrnStatusId.Should().Be((int)eOldStatus);

        _mockLogger.Verify(
            logger =>
                logger.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>(
                        (v, t) => $"{v}".ToString().StartsWith("Resetting status history on")
                    ),
                    null,
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()
                ),
            Times.Once
        );
    }

    [TestMethod]
    [DataRow(EprnStatus.ACCEPTED)]
    [DataRow(EprnStatus.CANCELLED)]
    [DataRow(EprnStatus.REJECTED)]
    [DataRow(EprnStatus.AWAITINGACCEPTANCE)]
    public async Task SavePrnDetails_WhenExistingPrnIsAwaitingAcceptance_UpdatesPrn_WithNewStatus(
        EprnStatus eNewStatus
    )
    {
        // Arrange
        var dto = new SaveNpwdPrnDetailsRequest()
        {
            AccreditationNo = "ABC",
            AccreditationYear = 2018,
            CancelledDate = DateTime.UtcNow.AddDays(-1),
            DecemberWaste = true,
            EvidenceMaterial = "Aluminium",
            EvidenceNo = Guid.NewGuid().ToString(),
            EvidenceStatusCode = EprnStatus.AWAITINGACCEPTANCE,
            EvidenceTonnes = 5000,
            IssueDate = DateTime.UtcNow.AddDays(-5),
            IssuedByNPWDCode = "NPWD367742",
            IssuedByOrgName = "ANB",
            IssuedToEPRId = Guid.NewGuid(),
            IssuedToNPWDCode = "NPWD557742",
            IssuedToOrgName = "ZNZ",
            IssuerNotes = "no notes",
            IssuerRef = "ANB-1123",
            MaterialOperationCode = "R-PLA",
            ObligationYear = 2025,
            PrnSignatory = "Pat Anderson",
            PrnSignatoryPosition = "Director",
            ProducerAgency = "TTL",
            RecoveryProcessCode = "N11",
            ReprocessorAgency = "BEX",
            StatusDate = DateTime.UtcNow.AddDays(-5),
        };

        var entity = CreateEprnEntityFromDto(dto);
        await _repository.SavePrnDetails(entity);
        await _context.SaveChangesAsync(CancellationToken.None);

        var newPrn = await _context
            .Prn.AsNoTracking()
            .SingleAsync(x => x.PrnNumber == dto.EvidenceNo, CancellationToken.None);
        newPrn.PrnStatusId = (int)eNewStatus;

        // Act
        await _repository.SavePrnDetails(newPrn);

        // Assert
        var updatedPrn = await _context.Prn.SingleAsync(
            x => x.PrnNumber == dto.EvidenceNo,
            CancellationToken.None
        );
        updatedPrn.PrnStatusId.Should().Be((int)eNewStatus);

        _mockLogger.Verify(
            logger =>
                logger.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>(
                        (v, t) => $"{v}".ToString().StartsWith("Resetting status history on")
                    ),
                    null,
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()
                ),
            Times.Never
        );
    }
}

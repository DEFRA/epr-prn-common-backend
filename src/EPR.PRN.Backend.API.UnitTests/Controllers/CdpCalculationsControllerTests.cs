using System.Net;
using System.Net.Http.Json;
using EPR.PRN.Backend.API.UnitTests.Helpers;
using EPR.PRN.Backend.API.Dto;
using EPR.PRN.Backend.Data;
using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EPR.PRN.Backend.API.UnitTests.Controllers;

[TestClass]
public class CdpCalculationsControllerTests
{
    private const string Url = "/api/v1/prn/obligationcalculations/cdp";
    private readonly CdpCalculationRequest request = new(Guid.NewGuid(), "ComplianceScheme", 2026,
        new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.FromHours(1)),
        [new(Guid.NewGuid(), [new("PL", 100, 42), new("GL", 90, 30)]), new(Guid.NewGuid(), [new("PL", 20, 8)])]);

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private EprContext db;
    private WebApplicationFactory<Startup> factory;

    [TestInitialize]
    public void Setup()
    {
        connection.Open();
        var options = new DbContextOptionsBuilder<EprContext>().UseSqlite(connection).Options;
        db = new EprContext(options);
        db.Database.EnsureCreated();
        factory = new WebApplicationFactory<Startup>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<EprContext>>();
                services.AddSingleton(options);
            });
        });
    }

    [TestCleanup]
    public void Cleanup()
    {
        factory.Dispose();
        db.Dispose();
        connection.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ReplacesOnlySelectedSubmitterYearAndTable(bool master)
    {
        using var client = CreateClient(master);
        using var otherClient = CreateClient(!master);
        var earlier = request with { CalculatedOn = request.CalculatedOn.AddDays(-1) };
        await Post(otherClient, request with { CalculatedOn = request.CalculatedOn.AddDays(1) });
        await Post(client, earlier);
        var originalIds = Rows(master).Select(x => x.Id).ToArray();
        await Post(client, earlier with { ObligationYear = 2025 });
        await Post(client, earlier with { SubmitterId = Guid.NewGuid() });
        await Post(client, request);

        var rows = Rows(master);
        Assert.AreEqual(12, rows.Count);
        CollectionAssert.AreEquivalent(originalIds, rows.Where(x => x.IsDeleted).Select(x => x.Id).ToArray());
        Assert.IsTrue(rows.Where(x => x.IsDeleted).All(x => x.SubmitterId == request.SubmitterId &&
            x.Year == 2026 && x.CalculatedOn == earlier.CalculatedOn.UtcDateTime));
        var current = rows.Where(x => !x.IsDeleted && x.Year == 2026 && x.SubmitterId == request.SubmitterId).ToList();
        Assert.AreEqual(3, current.Count);
        Assert.IsTrue(current.All(x => x.SubmitterTypeId == 1 && x.CalculatedOn == request.CalculatedOn.UtcDateTime));
        CollectionAssert.AreEquivalent(new[]
        {
            (request.Producers[0].OrganisationId, 1, 100, 42),
            (request.Producers[0].OrganisationId, 6, 90, 30),
            (request.Producers[1].OrganisationId, 1, 20, 8)
        }, current.Select(x => (x.OrganisationId, x.MaterialId, x.Tonnage, x.MaterialObligationValue)).ToArray());
        Assert.AreEqual(3, Rows(!master).Count);
        Assert.IsFalse(Rows(!master).Any(x => x.IsDeleted));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task IgnoresOlderDeliveries(bool master)
    {
        using var client = CreateClient(master);
        await Post(client, request);
        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddMinutes(-1) });
        Assert.AreEqual(3, Rows(master).Count);
        Assert.IsTrue(Rows(master).All(x => !x.IsDeleted && x.CalculatedOn == request.CalculatedOn.UtcDateTime));

        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddHours(3), SubmitterType = "DirectRegistrant" });
        Assert.AreEqual(3, Rows(master).Count(x => !x.IsDeleted && x.SubmitterTypeId == 2));
        Assert.AreEqual(0, Rows(!master).Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RejectsProducersWithoutMaterialsAndPreservesCurrentCalculations(bool master)
    {
        using var client = CreateClient(master);
        await Post(client, request);
        var later = request with { CalculatedOn = request.CalculatedOn.AddHours(1) };

        await Post(client, later with { Producers = [new(Guid.NewGuid(), [])] }, HttpStatusCode.BadRequest);

        Assert.AreEqual(3, Rows(master).Count);
        Assert.IsTrue(Rows(master).All(x => !x.IsDeleted && x.CalculatedOn == request.CalculatedOn.UtcDateTime));
        Assert.AreEqual(0, Rows(!master).Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task EmptyProducersLeavesNoCurrentRows(bool master)
    {
        using var client = CreateClient(master);
        await Post(client, request);
        var originalIds = Rows(master).Select(x => x.Id).ToArray();

        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddMinutes(-1), Producers = [] });
        Assert.IsFalse(Rows(master).Any(x => x.IsDeleted));

        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddHours(1), Producers = [] });
        var rows = Rows(master);
        CollectionAssert.AreEquivalent(originalIds, rows.Select(x => x.Id).ToArray());
        Assert.IsTrue(rows.All(x => x.IsDeleted));
        Assert.AreEqual(0, Rows(!master).Count);
    }

    [TestMethod]
    public async Task InvalidRequestsLeaveExistingRowsUntouched()
    {
        using var client = CreateClient(false);
        await Post(client, request);
        await Post(client, new { request.SubmitterType, request.ObligationYear, request.CalculatedOn, request.Producers },
            HttpStatusCode.BadRequest);
        await Post(client, request with { SubmitterType = "Unknown" }, HttpStatusCode.BadRequest);
        await Post(client, request with { SubmitterType = "1" }, HttpStatusCode.BadRequest);
        await Post(client, request with { Producers = [request.Producers[0], new(Guid.NewGuid(), [new("XX", 1, 1)])] },
            HttpStatusCode.BadRequest);
        await Post(client, request with { Producers = [request.Producers[0], request.Producers[0]] }, HttpStatusCode.BadRequest);
        await Post(client, request with { Producers = null }, HttpStatusCode.BadRequest);
        Assert.AreEqual(3, Rows(false).Count);
        Assert.IsFalse(Rows(false).Any(x => x.IsDeleted));
        Assert.AreEqual(0, Rows(true).Count);
    }

    [TestMethod]
    public async Task FailedInsertRollsBackSoftDelete()
    {
        using var client = CreateClient(false);
        await Post(client, request);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER FailInsert BEFORE INSERT ON ObligationCalculationsShadow
            BEGIN SELECT RAISE(ABORT, 'test insert failure'); END;
            """);

        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddMinutes(1) },
            HttpStatusCode.InternalServerError);
        Assert.AreEqual(3, Rows(false).Count);
        Assert.IsTrue(Rows(false).All(x => !x.IsDeleted && x.CalculatedOn == request.CalculatedOn.UtcDateTime));
    }

    [TestMethod]
    public async Task BeforeCutoverExistingWriterAndReadersContinueUsingMainTable()
    {
        using var client = CreateClient(false);
        using var scope = factory.Services.CreateScope();
        var existing = scope.ServiceProvider.GetRequiredService<IObligationCalculationRepository>();
        var original = ExistingRow(request.CalculatedOn.UtcDateTime.AddMinutes(-1), 10);
        await existing.UpsertObligationCalculationsForSubmitterYearAsync(request.SubmitterId, request.ObligationYear, [original]);

        await Post(client, request);
        var current = await existing.GetCalculationRecords(request.SubmitterId, request.ObligationYear);
        Assert.AreEqual(original.Id, current.Single().Id);

        var replacement = ExistingRow(request.CalculatedOn.UtcDateTime.AddMinutes(1), 20);
        await existing.UpsertObligationCalculationsForSubmitterYearAsync(request.SubmitterId, request.ObligationYear, [replacement]);
        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddMinutes(2) });

        current = await existing.GetObligationCalculationBySubmitterIdAndYear(request.SubmitterId, request.ObligationYear);
        Assert.AreEqual(replacement.Id, current.Single().Id);
        Assert.AreEqual(2, Rows(true).Count);
        Assert.IsTrue(Rows(true).Single(x => x.Id == original.Id).IsDeleted);
        Assert.AreEqual(3, Rows(false).Count(x => x.IsDeleted));
        Assert.AreEqual(3, Rows(false).Count(x => !x.IsDeleted));
    }

    [TestMethod]
    public async Task AfterCutoverUsesLatestExistingMaterialTimeAndRetainsOriginalRows()
    {
        using var client = CreateClient(true);
        using var scope = factory.Services.CreateScope();
        var existing = scope.ServiceProvider.GetRequiredService<IObligationCalculationRepository>();
        // The existing strategies timestamp their materials independently.
        var plastic = ExistingRow(request.CalculatedOn.UtcDateTime.AddSeconds(-1), 10);
        var glass = ExistingRow(request.CalculatedOn.UtcDateTime.AddSeconds(1), 20);
        glass.MaterialId = 6;
        await existing.UpsertObligationCalculationsForSubmitterYearAsync(request.SubmitterId, request.ObligationYear, [plastic, glass]);

        await Post(client, request);
        Assert.AreEqual(2, Rows(true).Count);
        Assert.IsFalse(Rows(true).Any(x => x.IsDeleted));

        await Post(client, request with { CalculatedOn = request.CalculatedOn.AddMinutes(1) });
        var rows = Rows(true);
        Assert.AreEqual(5, rows.Count);
        foreach (var original in new[] { plastic, glass })
        {
            var retained = rows.Single(x => x.Id == original.Id);
            Assert.IsTrue(retained.IsDeleted);
            Assert.AreEqual(original.CalculatedOn, retained.CalculatedOn);
            Assert.AreEqual(original.MaterialObligationValue, retained.MaterialObligationValue);
        }

        var current = await existing.GetCalculationRecords(request.SubmitterId, request.ObligationYear);
        Assert.AreEqual(3, current.Count);
        Assert.IsTrue(current.All(x => x.CalculatedOn == request.CalculatedOn.UtcDateTime.AddMinutes(1)));
        Assert.AreEqual(0, Rows(false).Count);
    }

    private ObligationCalculation ExistingRow(DateTime calculatedOn, int obligation) => new()
    {
        SubmitterId = request.SubmitterId,
        SubmitterTypeId = 1,
        Year = request.ObligationYear,
        OrganisationId = request.Producers[0].OrganisationId,
        MaterialId = 1,
        Tonnage = 100,
        MaterialObligationValue = obligation,
        CalculatedOn = calculatedOn
    };

    [TestMethod]
    [DataRow("2027-01-31T23:59:59Z", null, false)]
    [DataRow("2027-02-01T00:00:00Z", null, true)]
    [DataRow("2027-02-02T12:00:00Z", null, true)]
    [DataRow("2027-02-01T00:00:00Z", "2027-02-01T12:30:00Z", false)]
    [DataRow("2027-01-01T12:29:59Z", "2027-01-01T12:30:00Z", false)]
    [DataRow("2027-01-01T12:30:00Z", "2027-01-01T12:30:00Z", true)]
    public async Task RoutesByUtcTimeOfWrite(string now, string cutover, bool master)
    {
        using var client = CreateClient(DateTimeOffset.Parse(now), cutover);
        await Post(client, request);

        Assert.AreEqual(3, Rows(master).Count);
        Assert.AreEqual(0, Rows(!master).Count);
    }

    private HttpClient CreateClient(bool master) =>
        CreateClient(new DateTimeOffset(2027, master ? 2 : 1, 1, 0, 0, 0, TimeSpan.Zero));

    private HttpClient CreateClient(DateTimeOffset now, string cutover = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(now)));
            if (cutover != null)
            {
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string>
                {
                    ["PrnObligationCalculation:CdpCutoverUtc"] = cutover
                }));
            }
        }).CreateClient();

    private List<ObligationCalculationRow> Rows(bool master) => master
        ? [.. db.ObligationCalculations.AsNoTracking()]
        : [.. db.ObligationCalculationsShadow.AsNoTracking()];

    private static async Task Post(HttpClient client, object body, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await client.PostAsJsonAsync(Url, body);
        Assert.AreEqual(expected, response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}

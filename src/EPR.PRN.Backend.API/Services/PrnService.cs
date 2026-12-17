#nullable disable

namespace EPR.PRN.Backend.API.Services;

using System.Collections.Generic;
using EPR.PRN.Backend.API.Common.Constants;
using EPR.PRN.Backend.API.Common.Dto;
using EPR.PRN.Backend.API.Common.Enums;
using EPR.PRN.Backend.API.Dto;
using EPR.PRN.Backend.API.Helpers;
using EPR.PRN.Backend.API.Mappers;
using EPR.PRN.Backend.API.Models;
using EPR.PRN.Backend.API.Repositories.Interfaces;
using EPR.PRN.Backend.API.Services.Interfaces;
using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.Helpers;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

public class PrnService(
    IRepository repository,
    ILogger<PrnService> logger,
    IConfiguration configuration,
    TimeProvider timeProvider = null
) : IPrnService
{
    private readonly string logPrefix = string.IsNullOrEmpty(configuration["LogPrefix"])
        ? "[EPR.PRN.Backend]"
        : configuration["LogPrefix"];

    public async Task<PrnDto> GetPrnForOrganisationById(Guid orgId, Guid prnId)
    {
        logger.LogInformation(
            "{Logprefix}: PrnService - GetPrnForOrganisationById: request for organisation {Organisation} and Prns to Update {PrnId}",
            logPrefix,
            orgId,
            prnId
        );
        var prns = await repository.GetPrnForOrganisationById(orgId, prnId);
        logger.LogInformation(
            "{Logprefix}: PrnService - GetPrnForOrganisationById: Prns fetched {Prns}",
            logPrefix,
            JsonConvert.SerializeObject(prns)
        );

        return prns == null ? null : (PrnDto)prns;
    }

    public async Task<List<PrnDto>> GetAllPrnByOrganisationId(Guid orgId)
    {
        logger.LogInformation(
            "{Logprefix}: PrnService - GetAllPrnByOrganisationId: request for user organisation {Organisation}",
            logPrefix,
            orgId
        );
        var prns = (await repository.GetAllPrnByOrganisationId(orgId))
            .Select(x => (PrnDto)x)
            .ToList();
        logger.LogInformation(
            "{Logprefix}: PrnService - GetAllPrnByOrganisationId: Prns fetched {Prns}",
            logPrefix,
            JsonConvert.SerializeObject(prns)
        );

        return prns;
    }

    public async Task<List<PrnUpdateStatus>> GetModifiedPrnsbyDate(
        DateTime fromDate,
        DateTime toDate
    )
    {
        return await repository.GetModifiedPrnsbyDate(fromDate, toDate);
    }

    public IAsyncEnumerable<object[]> ExportPrns(Guid orgId, int year, string[] fields, string sort, CancellationToken cancellationToken) =>
        repository.ExportPrns(orgId, year, fields, sort, cancellationToken);

    public async Task<PaginatedResponseDto<PrnDto>> GetSearchPrnsForOrganisation(
        Guid orgId,
        PaginatedRequestDto request
    )
    {
        logger.LogInformation(
            "{Logprefix}: PrnService - GetSearchPrnsForOrganisation: search request for user organisation {Organisation} with criteria {Request}",
            logPrefix,
            orgId,
            JsonConvert.SerializeObject(request)
        );
        var prns = await repository.GetSearchPrnsForOrganisation(orgId, request);
        logger.LogInformation(
            "{Logprefix}: PrnService - GetSearchPrnsForOrganisation: returned {ReturnedCount} of {TotalItems} PRNs on page {Page}",
            logPrefix,
            prns.Items?.Count ?? 0,
            prns.TotalItems,
            prns.CurrentPage
        );

        return prns;
    }

    public async Task UpdateStatus(Guid orgId, Guid userId, List<PrnUpdateStatusDto> prnUpdates)
    {
        var requestTime = (timeProvider ?? TimeProvider.System).GetUtcNow();
        logger.LogInformation(
            "{Logprefix}: PrnService - UpdateStatus: request for user {User}, organisation {Organisation} and Prns to Update {PrnId}",
            logPrefix,
            userId,
            orgId,
            prnUpdates
        );
        // A PRN may appear only once in a batch. Two entries for one PRN would be applied to the
        // same tracked entity in turn, so reject the whole batch before any write.
        if (prnUpdates.Select(x => x.PrnId).Distinct().Count() != prnUpdates.Count)
        {
            logger.LogError(
                "{Logprefix}: PrnService - UpdateStatus: Rejected a batch that names a PRN more than once",
                logPrefix
            );
            throw new ConflictException("A batch cannot name the same PRN more than once. No PRNs were updated.");
        }

        using var transaction = repository.BeginTransaction();

        logger.LogInformation(
            "{Logprefix}: PrnService - UpdateStatus: get all Prns for organisation {Organisation}",
            logPrefix,
            orgId
        );
        var prns = await repository.GetAllPrnByOrganisationId(orgId);

        if (prns.Count == 0)
        {
            logger.LogError(
                "{Logprefix}: PrnService - UpdateStatus: No Prns Found for organisation {OrgId}",
                logPrefix,
                orgId
            );
            throw new NotFoundException($"No record present for organisation {orgId}");
        }
        logger.LogInformation(
            "{Logprefix}: PrnService - UpdateStatus: Prns found for organisation {Organisation} : {Prns}",
            logPrefix,
            orgId,
            JsonConvert.SerializeObject(prns)
        );

        var prnsById = prns.ToDictionary(prn => prn.ExternalId);
        var nonExistingPrns = prnUpdates
            .Select(x => x.PrnId)
            .Where(id => !prnsById.ContainsKey(id))
            .ToList();
        logger.LogInformation(
            "{Logprefix}: PrnService - UpdateStatus: Filter non Existing Prns from Prns to update. {NonExistingPrns}",
            logPrefix,
            nonExistingPrns
        );

        if (nonExistingPrns.Any())
        {
            logger.LogError(
                "{Logprefix}: PrnService - UpdateStatus: No Non existing Prns Found to update",
                logPrefix
            );
            throw new NotFoundException(
                $"{string.Join(",", nonExistingPrns)} Prns doesn't exists in system"
            );
        }

        var updates = prnUpdates
            .Select(update => (Update: update, Prn: prnsById[update.PrnId]))
            .ToList();

        // Validate the whole batch before sending any status updates to the database.
        foreach (var (update, prn) in updates)
        {
            ValidateStatusUpdate(update, prn, requestTime);
        }

        foreach (var (update, prn) in updates)
        {
            if (update.Status is EprnStatus.ACCEPTED or EprnStatus.REJECTED
                && prn.PrnStatusId == (int)update.Status
                && (string.IsNullOrEmpty(update.ObligationYear) || update.ObligationYear == prn.ObligationYear))
            {
                continue;
            }

            if (update.ExpectedStatus is { } expectedStatus)
            {
                await UpdatePrnIfCurrent(userId, update, prn, expectedStatus);
            }
            else
            {
                UpdatePrn(userId, update, prn);
            }
        }

        await repository.SaveTransaction(transaction);
    }

    private static void ValidateStatusUpdate(PrnUpdateStatusDto update, Eprn prn, DateTimeOffset now)
    {
        if (update.ExpectedStatus is { } expected && prn.PrnStatusId != (int)expected)
        {
            throw new ConflictException($"{update.PrnId} is no longer {expected} and cannot be updated. Please refresh and try again");
        }

        if (update.ExpectedStatus is null
            && prn.PrnStatusId != (int)EprnStatus.AWAITINGACCEPTANCE
            && prn.PrnStatusId != (int)update.Status)
        {
            throw new ConflictException($"{update.PrnId} cannot be accepted or rejected please refresh and try again");
        }

        ValidateYear(prn, update, now);
    }

    private static void ValidateYear(Eprn prn, PrnUpdateStatusDto update, DateTimeOffset now)
    {
        ValidateReopeningYear(prn, update, now);

        if (update.Status is not (EprnStatus.ACCEPTED or EprnStatus.REJECTED))
        {
            return;
        }

        if (prn.PrnStatusId == (int)update.Status
            && (string.IsNullOrEmpty(update.ObligationYear) || update.ObligationYear == prn.ObligationYear))
        {
            return;
        }

        if (prn.PrnStatusId == (int)EprnStatus.ACCEPTED && update.Status == EprnStatus.ACCEPTED)
        {
            throw new PrnYearValidationException("The obligation year of an accepted PRN cannot be changed.");
        }

        if (!int.TryParse(prn.ObligationYear, NumberStyles.None, CultureInfo.InvariantCulture, out var noteYear))
        {
            throw new PrnYearValidationException("The PRN has an invalid obligation year.");
        }

        if (prn.PrnStatusId != (int)EprnStatus.AWAITINGACCEPTANCE
            && noteYear < AcceptanceYearRule.ComplianceYear(now))
        {
            throw new PrnYearValidationException("The PRN belongs to a locked obligation year.");
        }

        ValidateEligibleYear(prn, update, now, noteYear);
    }

    private static void ValidateReopeningYear(Eprn prn, PrnUpdateStatusDto update, DateTimeOffset now)
    {
        if (update.Status == EprnStatus.AWAITINGACCEPTANCE
            && prn.PrnStatusId != (int)EprnStatus.AWAITINGACCEPTANCE
            && (!int.TryParse(prn.ObligationYear, NumberStyles.None, CultureInfo.InvariantCulture, out var existingYear)
                || existingYear < AcceptanceYearRule.ComplianceYear(now)))
        {
            throw new PrnYearValidationException("The PRN belongs to a locked or invalid obligation year.");
        }
    }

    private static void ValidateEligibleYear(Eprn prn, PrnUpdateStatusDto update, DateTimeOffset now, int noteYear)
    {
        var available = AcceptanceYearRule.AvailableYears(noteYear, prn.DecemberWaste, now);
        if (update.Status == EprnStatus.REJECTED && string.IsNullOrEmpty(update.ObligationYear) && available.Count > 0)
        {
            return;
        }

        var target = string.IsNullOrEmpty(update.ObligationYear) ? prn.ObligationYear : update.ObligationYear;
        if (!int.TryParse(target, NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            || target != year.ToString(CultureInfo.InvariantCulture) || !available.Contains(year))
        {
            throw new PrnYearValidationException("The PRN cannot be accepted or rejected for the requested obligation year.");
        }
    }

    /// <summary>
    /// This is for RREPW
    /// </summary>
    public async Task<Eprn> SaveEprnDetails(Eprn prn)
    {
        try
        {
            var (truncatedEprn, truncatedFields) = prn.CreateCopyWithTruncatedStrings();
            if (truncatedFields.Count != 0)
            {
                logger.LogWarning(
                    "{Logprefix}: PRN {PrnNumber} {SourceSystemId} The following fields were truncated due to exceeding max length: {TruncatedFields}",
                    logPrefix,
                    prn.PrnNumber,
                    prn.SourceSystemId,
                    string.Join(", ", truncatedFields)
                );
            }
            return await repository.SavePrnDetails(truncatedEprn);
        }
        catch (Exception ex)
        {
            logger.LogError(
                exception: ex,
                "{Logprefix}: Error Message: {Message}",
                logPrefix,
                ex.Message
            );
            throw new OperationCanceledException(
                "Error encountered when attempting to map and save PRN requst. Please see the logs for details."
            );
        }
    }

    // The status check and the write are one statement in the repository, so a PRN
    // that has moved on since the caller read it is never overwritten.
    private async Task UpdatePrnIfCurrent(
        Guid userId,
        PrnUpdateStatusDto prnUpdate,
        Eprn prn,
        EprnStatus expectedStatus
    )
    {
        var updateDate = DateTime.UtcNow;
        var obligationYear = string.IsNullOrEmpty(prnUpdate.ObligationYear)
            ? null
            : prnUpdate.ObligationYear;

        var updated = await repository.UpdatePrnStatusIfCurrent(
            prn.Id,
            expectedStatus,
            prnUpdate.Status,
            userId,
            updateDate,
            obligationYear
        );

        if (updated == 0)
        {
            logger.LogError(
                "{Logprefix}: PrnService - UpdateStatus: Conflict with {Prn}, it is no longer {ExpectedStatus}",
                logPrefix,
                prnUpdate.PrnId,
                expectedStatus
            );
            throw new ConflictException(
                $"{prnUpdate.PrnId} is no longer {expectedStatus} and cannot be updated. Please refresh and try again"
            );
        }

        repository.AddPrnStatusHistory(
            new PrnStatusHistory()
            {
                PrnIdFk = prn.Id,
                PrnStatusIdFk = (int)prnUpdate.Status,
                CreatedOn = updateDate,
                CreatedByUser = userId,
                ObligationYear = obligationYear,
            }
        );
    }

    private void UpdatePrn(Guid userId, PrnUpdateStatusDto prnUpdate, Eprn prn)
    {
        var updateDate = DateTime.UtcNow;
        var prnStatusHistory = new PrnStatusHistory()
        {
            PrnIdFk = prn.Id,
            PrnStatusIdFk = (int)prnUpdate.Status,
            CreatedOn = updateDate,
            CreatedByUser = userId,
            ObligationYear = prnUpdate.ObligationYear,
        };

        repository.AddPrnStatusHistory(prnStatusHistory);
        logger.LogInformation(
            "{Logprefix}: PrnService - UpdateStatus: Added Prn Status History. {PrnStatusHistory}",
            logPrefix,
            JsonConvert.SerializeObject(prnStatusHistory)
        );

        prn.PrnStatusId = (int)prnUpdate.Status;
        prn.LastUpdatedBy = userId;
        prn.LastUpdatedDate = updateDate;
        prn.StatusUpdatedOn = updateDate;

        if (!string.IsNullOrEmpty(prnUpdate.ObligationYear))
        {
            prn.ObligationYear = prnUpdate.ObligationYear;
        }
    }

    #region Npwd Specific
    public async Task InsertPeprNpwdSyncPrns(List<InsertSyncedPrn> syncedPrns)
    {
        List<Eprn> prns = await repository.GetPrnsForPrnNumbers(
            syncedPrns.Select(p => p.EvidenceNo).ToList()
        );
        var nonExistingPrns = syncedPrns
            .Select(x => x.EvidenceNo)
            .Except(prns.Select(x => x.PrnNumber));

        if (nonExistingPrns.Any())
        {
            logger.LogError(
                "{Logprefix}: PrnService - InsertPeprNpwdSyncPrns: No Non existing Prns Found",
                logPrefix
            );
            throw new NotFoundException(
                $"{string.Join(",", nonExistingPrns)} Prns doesn't exists in system"
            );
        }

        var currentDateTime = DateTime.UtcNow;

        var peprNpwdSyncs = syncedPrns
            .Join(
                prns,
                l => l.EvidenceNo,
                r => r.PrnNumber,
                (l, r) =>
                    new PEprNpwdSync
                    {
                        PRNId = r.Id,
                        PRNStatusId = (int)l.EvidenceStatus,
                        CreatedOn = currentDateTime,
                    }
            )
            .ToList();

        await repository.InsertPeprNpwdSyncPrns(peprNpwdSyncs);
        logger.LogInformation(
            "{Logprefix}: PrnService - InsertPeprNpwdSyncPrns: sync record inserted",
            logPrefix
        );
    }

    public async Task<List<PrnStatusSync>> GetNpwdSyncStatuses(DateTime fromDate, DateTime toDate)
    {
        return await repository.GetNpwdSyncStatuses(fromDate, toDate);
    }

    /// <summary>
    /// This is for NPWD and will be phased out when that system is phased out
    /// </summary>
    public async Task SaveNpwdPrnDetails(SaveNpwdPrnDetailsRequest prn)
    {
        try
        {
            await repository.SavePrnDetails(prn.ConvertToEprn());
        }
        catch (Exception ex)
        {
            logger.LogError(
                exception: ex,
                "{Logprefix}: Error Message: {Message}",
                logPrefix,
                ex.Message
            );
            throw new OperationCanceledException(
                "Error encountered when attempting to map and save PRN requst. Please see the logs for details."
            );
        }
    }

    public async Task<List<NpwdPrnUpdateStatus>> GetModifiedNpwdPrnsbyDate(
        DateTime fromDate,
        DateTime toDate
    )
    {
        return await repository.GetModifiedNpwdPrnsbyDate(fromDate, toDate);
    }
    #endregion
}

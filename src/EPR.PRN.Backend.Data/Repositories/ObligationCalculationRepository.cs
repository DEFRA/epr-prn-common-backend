using System.Data;
using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.DTO;
using EPR.PRN.Backend.Data.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EPR.PRN.Backend.Data.Repositories;

public class ObligationCalculationRepository(EprContext context, ILogger<ObligationCalculationRepository> logger, IObligationCalculationUpdater updater) : IObligationCalculationRepository
{
    private readonly string logPrefix = "[EPR.PRN.Backend.Data.Repositories]";

    public async Task<List<ObligationCalculation>> GetObligationCalculationBySubmitterIdAndYear(Guid submitterId, int year)
    {
        logger.LogInformation("{Logprefix}: ObligationCalculationRepository - GetObligationCalculationBySubmitterIdAndYear: SubmitterId: {SubmitterId}, Year: {Year}", logPrefix, submitterId, year);
        return await context.ObligationCalculations
                            .AsNoTracking()
                            .Where(oc => oc.SubmitterId == submitterId && oc.Year == year && !oc.IsDeleted)
                            .ToListAsync();
    }

    public async Task<List<ObligationCalculation>> GetCalculationRecords(Guid submitterId, int year)
    {
        return await context.ObligationCalculations
            .AsNoTracking()
            .Where(x => x.SubmitterId == submitterId && x.Year == year && !x.IsDeleted)
            .Include(x => x.Material)
            .Include(x => x.ObligationCalculationOrganisationSubmitterType)
            .ToListAsync();
    }

	public async Task UpsertObligationCalculationsForSubmitterYearAsync(Guid submitterId, int year, List<ObligationCalculation> calculations)
	{
		logger.LogInformation("{Logprefix}: ExecuteSoftDeleteAndCalculationsAsync - BeginTransactionAsync", logPrefix);
		await using var transaction = await context.Database.BeginTransactionAsync();

		try
		{
			logger.LogInformation("{Logprefix}: ObligationCalculationRepository - SoftDeleteBySubmitterAndYearAsync: SubmitterId: {SubmitterId}, Year: {Year}", logPrefix, submitterId, year);
			await updater.SoftDeleteBySubmitterAndYearAsync(submitterId, year);

			logger.LogInformation("{Logprefix}: ExecuteSoftDeleteAndCalculationsAsync - ObligationCalculations.AddRangeAsync", logPrefix);
			await context.ObligationCalculations.AddRangeAsync(calculations);

			logger.LogInformation("{Logprefix}: ExecuteSoftDeleteAndCalculationsAsync - SaveChangesAsync", logPrefix);
			await context.SaveChangesAsync();

			await transaction.CommitAsync();
			logger.LogInformation("{Logprefix}: ExecuteSoftDeleteAndCalculationsAsync - Transaction Committed", logPrefix);
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "{Logprefix}: ExecuteSoftDeleteAndCalculationsAsync - Exception occurred, rolling back - {Message}", logPrefix, ex.Message);
			await transaction.RollbackAsync();
			throw;
		}
	}

    public Task SaveSubmissionAsync(ObligationCalculationSubmission calculation, bool writeToMaster, CancellationToken cancellationToken) =>
        writeToMaster
            ? ReplaceAsync(context.ObligationCalculations, calculation, cancellationToken)
            : ReplaceAsync(context.ObligationCalculationsShadow, calculation, cancellationToken);

    private async Task ReplaceAsync<TRow>(
        DbSet<TRow> table, ObligationCalculationSubmission calculation, CancellationToken cancellationToken)
        where TRow : ObligationCalculationRow, new()
    {
        // Keep the ordering check and replacement together, including when no rows exist yet.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var rows = table.Where(row => row.SubmitterId == calculation.SubmitterId && row.Year == calculation.Year && !row.IsDeleted);

        if (await rows.AnyAsync(row => row.CalculatedOn > calculation.CalculatedOn, cancellationToken))
        {
            return;
        }

        await rows.ExecuteUpdateAsync(update => update.SetProperty(row => row.IsDeleted, true), cancellationToken);

        table.AddRange(calculation.Lines.Select(line => new TRow
        {
            SubmitterId = calculation.SubmitterId,
            SubmitterTypeId = calculation.SubmitterTypeId,
            Year = calculation.Year,
            CalculatedOn = calculation.CalculatedOn,
            OrganisationId = line.OrganisationId,
            MaterialId = line.MaterialId,
            Tonnage = line.Tonnage,
            MaterialObligationValue = line.MaterialObligationValue
        }));

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

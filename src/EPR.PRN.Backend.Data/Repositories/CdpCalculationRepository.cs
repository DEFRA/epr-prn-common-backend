using System.Data;
using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.DTO;
using EPR.PRN.Backend.Data.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EPR.PRN.Backend.Data.Repositories;

public class CdpCalculationRepository(EprContext context) : ICdpCalculationRepository
{
    public Task SaveAsync(CdpCalculation calculation, bool writeToMaster, CancellationToken cancellationToken) =>
        writeToMaster
            ? ReplaceAsync(context.ObligationCalculations, calculation, writeToMaster, cancellationToken)
            : ReplaceAsync(context.ObligationCalculationsShadow, calculation, writeToMaster, cancellationToken);

    private async Task ReplaceAsync<TRow>(
        DbSet<TRow> table, CdpCalculation calculation, bool writeToMaster, CancellationToken cancellationToken)
        where TRow : ObligationCalculationRow, new()
    {
        // Keep the ordering check and replacement together, including when no rows exist yet.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var rows = table.Where(row => row.SubmitterId == calculation.SubmitterId && row.Year == calculation.Year && !row.IsDeleted);
        var empty = await context.EmptyCdpCalculations.SingleOrDefaultAsync(
            x => x.SubmitterId == calculation.SubmitterId && x.Year == calculation.Year && x.WriteToMaster == writeToMaster,
            cancellationToken);

        if (empty?.CalculatedOn > calculation.CalculatedOn ||
            await rows.AnyAsync(row => row.CalculatedOn > calculation.CalculatedOn, cancellationToken))
        {
            return;
        }

        await rows.ExecuteUpdateAsync(update => update.SetProperty(row => row.IsDeleted, true), cancellationToken);
        if (calculation.Lines.Count == 0)
        {
            empty ??= context.EmptyCdpCalculations.Add(new EmptyCdpCalculation
            {
                SubmitterId = calculation.SubmitterId,
                Year = calculation.Year,
                WriteToMaster = writeToMaster
            }).Entity;
            empty.CalculatedOn = calculation.CalculatedOn;
        }
        else
        {
            if (empty != null)
            {
                context.EmptyCdpCalculations.Remove(empty);
            }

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
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

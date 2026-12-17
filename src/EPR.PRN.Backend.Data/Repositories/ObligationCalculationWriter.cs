using System.Data;
using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.DTO;
using EPR.PRN.Backend.Data.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EPR.PRN.Backend.Data.Repositories;

public class ObligationCalculationWriter(EprContext context) : IObligationCalculationWriter
{
    public Task SaveAsync(ObligationCalculationSubmission calculation, bool writeToMaster, CancellationToken cancellationToken) =>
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

using EPR.PRN.Backend.Data.DTO;

namespace EPR.PRN.Backend.Data.Interfaces;

public interface IObligationCalculationWriter
{
    Task SaveAsync(ObligationCalculationSubmission calculation, bool writeToMaster, CancellationToken cancellationToken);
}

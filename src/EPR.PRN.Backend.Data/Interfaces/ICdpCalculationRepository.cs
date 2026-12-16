using EPR.PRN.Backend.Data.DTO;

namespace EPR.PRN.Backend.Data.Interfaces;

public interface ICdpCalculationRepository
{
    Task SaveAsync(CdpCalculation calculation, bool writeToMaster, CancellationToken cancellationToken);
}

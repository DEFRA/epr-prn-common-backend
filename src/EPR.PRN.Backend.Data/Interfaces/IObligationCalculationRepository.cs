using EPR.PRN.Backend.Data.DataModels;
using EPR.PRN.Backend.Data.DTO;

namespace EPR.PRN.Backend.Data.Interfaces
{
    public interface IObligationCalculationRepository
    {
        Task<List<ObligationCalculation>> GetObligationCalculationBySubmitterIdAndYear(Guid submitterId, int year);
        Task<List<ObligationCalculation>> GetCalculationRecords(Guid submitterId, int year);

        Task UpsertObligationCalculationsForSubmitterYearAsync(Guid submitterId, int year, List<ObligationCalculation> calculations);

        Task SaveSubmissionAsync(ObligationCalculationSubmission calculation, bool writeToMaster, CancellationToken cancellationToken);
    }
}
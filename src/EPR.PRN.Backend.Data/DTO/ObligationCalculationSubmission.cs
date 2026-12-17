namespace EPR.PRN.Backend.Data.DTO;

public record ObligationCalculationSubmission(
    Guid SubmitterId,
    int SubmitterTypeId,
    int Year,
    DateTime CalculatedOn,
    IReadOnlyList<ObligationCalculationLine> Lines);

public record ObligationCalculationLine(Guid OrganisationId, int MaterialId, int Tonnage, int MaterialObligationValue);

namespace EPR.PRN.Backend.Data.DTO;

public record CdpCalculation(
    Guid SubmitterId,
    int SubmitterTypeId,
    int Year,
    DateTime CalculatedOn,
    IReadOnlyList<CdpCalculationLine> Lines);

public record CdpCalculationLine(Guid OrganisationId, int MaterialId, int Tonnage, int MaterialObligationValue);

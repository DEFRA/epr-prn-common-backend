using System.Text.Json.Serialization;

namespace EPR.PRN.Backend.API.Dto;

public record CdpCalculationRequest(
    Guid SubmitterId,
    string SubmitterType,
    int ObligationYear,
    DateTimeOffset CalculatedOn,
    List<CdpProducer> Producers);

public record CdpProducer(Guid OrganisationId, List<CdpMaterial> Materials);

public record CdpMaterial(
    string MaterialCode,
    [property: JsonRequired] int Tonnage,
    [property: JsonRequired] int MaterialObligationValue);

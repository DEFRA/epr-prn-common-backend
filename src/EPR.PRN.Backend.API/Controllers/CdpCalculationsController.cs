using SubmitterType = EPR.PRN.Backend.API.Common.Enums.ObligationCalculationOrganisationSubmitterTypeName;
using EPR.PRN.Backend.API.Dto;
using EPR.PRN.Backend.Data.DTO;
using EPR.PRN.Backend.Data.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EPR.PRN.Backend.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/prn/obligationcalculations/cdp")]
public class CdpCalculationsController(
    IMaterialRepository materials,
    IObligationCalculationOrganisationSubmitterTypeRepository submitterTypes,
    IObligationCalculationRepository calculations,
    IConfiguration configuration,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Save(CdpCalculationRequest request, CancellationToken cancellationToken)
    {
        if (request.SubmitterId == Guid.Empty || request.ObligationYear <= 0 ||
            request.CalculatedOn == default || request.Producers is not { Count: > 0 })
        {
            return BadRequest("Submitter ID, obligation year, calculated-on time and at least one producer are required.");
        }

        if (!Enum.GetNames<SubmitterType>().Contains(request.SubmitterType, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest("Unknown submitter type.");
        }

        var type = Enum.Parse<SubmitterType>(request.SubmitterType, true);
        var materialIds = (await materials.GetAllMaterials()).ToDictionary(m => m.MaterialCode, m => m.Id);
        var lines = new List<ObligationCalculationLine>();
        var error = MapLines(request.Producers, materialIds, lines);
        if (error != null)
        {
            return BadRequest(error);
        }

        var typeId = await submitterTypes.GetSubmitterTypeIdByTypeName(type);
        var calculation = new ObligationCalculationSubmission(request.SubmitterId, typeId, request.ObligationYear,
            request.CalculatedOn.UtcDateTime, lines);
        var cutover = configuration.GetValue("PrnObligationCalculation:CdpCutoverUtc",
            new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero));
        var writeToMaster = timeProvider.GetUtcNow() >= cutover;
        await calculations.SaveSubmissionAsync(calculation, writeToMaster, cancellationToken);
        return NoContent();
    }

    private static string? MapLines(IEnumerable<CdpProducer> producers, Dictionary<string, int> materialIds,
        List<ObligationCalculationLine> lines)
    {
        var seen = new HashSet<(Guid, int)>();
        foreach (var producer in producers)
        {
            if (producer == null || producer.OrganisationId == Guid.Empty || producer.Materials is not { Count: > 0 })
            {
                return "Each producer requires an organisation ID and materials.";
            }

            foreach (var material in producer.Materials)
            {
                if (material?.MaterialCode == null || !materialIds.TryGetValue(material.MaterialCode, out var id))
                {
                    return "Unknown material code.";
                }

                if (!seen.Add((producer.OrganisationId, id)))
                {
                    return "Duplicate producer and material.";
                }

                lines.Add(new(producer.OrganisationId, id, material.Tonnage, material.MaterialObligationValue));
            }
        }

        return null;
    }
}

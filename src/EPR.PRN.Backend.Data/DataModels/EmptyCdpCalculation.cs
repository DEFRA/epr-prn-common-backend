using Microsoft.EntityFrameworkCore;

namespace EPR.PRN.Backend.Data.DataModels;

// An empty replacement has no calculation row to carry its timestamp.
[PrimaryKey(nameof(SubmitterId), nameof(Year), nameof(WriteToMaster))]
public class EmptyCdpCalculation
{
    public Guid SubmitterId { get; set; }
    public int Year { get; set; }
    public bool WriteToMaster { get; set; }
    public DateTime CalculatedOn { get; set; }
}

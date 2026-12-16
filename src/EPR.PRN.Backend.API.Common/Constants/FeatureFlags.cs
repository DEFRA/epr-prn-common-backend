using System.Diagnostics.CodeAnalysis;

namespace EPR.PRN.Backend.API.Common.Constants;

[ExcludeFromCodeCoverage]
public static class FeatureFlags
{
    public const string ReprocessorExporter = "ReprocessorExporter";
    public const string EnableAccreditation = "EnableAccreditation";
    public const string WriteCdpObligationsToMasterTable = "WriteCdpObligationsToMasterTable";
}
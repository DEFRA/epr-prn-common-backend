namespace EPR.PRN.Backend.API.Dto;

public static class PrnExport
{
    private static readonly HashSet<string> Allowed =
    [
        "organisationId",
        "obligationYear",
        "prnNumber",
        "isExport",
        "prnStatus",
        "issuedByOrg",
        "organisationName",
        "accreditationNumber",
        "issueDate",
        "decemberWaste",
        "materialName",
        "processToBeUsed",
        "tonnageValue",
        "statusUpdatedOn",
        "lastUpdatedDate",
        "issuerNotes",
    ];

    public static bool Valid(string[] fields) =>
        fields.Length > 0 && fields.All(Allowed.Contains) && fields.Distinct().Count() == fields.Length;
}

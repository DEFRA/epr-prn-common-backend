using System.Linq.Expressions;
using EPR.PRN.Backend.Data.DataModels;

namespace EPR.PRN.Backend.API.Dto;

public static class PrnExport
{
    // Explicit public contract. Never expose an entity property just because it exists.
    private static readonly Dictionary<string, string> Columns = new()
    {
        ["externalId"] = nameof(Eprn.ExternalId),
        ["prnNumber"] = nameof(Eprn.PrnNumber),
        ["organisationId"] = nameof(Eprn.OrganisationId),
        ["organisationName"] = nameof(Eprn.OrganisationName),
        ["reprocessorExporterAgency"] = nameof(Eprn.ReprocessorExporterAgency),
        ["prnStatusId"] = nameof(Eprn.PrnStatusId),
        ["prnStatus"] = nameof(Eprn.PrnStatusId),
        ["tonnageValue"] = nameof(Eprn.TonnageValue),
        ["materialName"] = nameof(Eprn.MaterialName),
        ["issuerNotes"] = nameof(Eprn.IssuerNotes),
        ["prnSignatory"] = nameof(Eprn.PrnSignatory),
        ["prnSignatoryPosition"] = nameof(Eprn.PrnSignatoryPosition),
        ["issueDate"] = nameof(Eprn.IssueDate),
        ["processToBeUsed"] = nameof(Eprn.ProcessToBeUsed),
        ["decemberWaste"] = nameof(Eprn.DecemberWaste),
        ["issuedByOrg"] = nameof(Eprn.IssuedByOrg),
        ["accreditationNumber"] = nameof(Eprn.AccreditationNumber),
        ["reprocessingSite"] = nameof(Eprn.ReprocessingSite),
        ["accreditationYear"] = nameof(Eprn.AccreditationYear),
        ["obligationYear"] = nameof(Eprn.ObligationYear),
        ["createdOn"] = nameof(Eprn.CreatedOn),
        ["lastUpdatedDate"] = nameof(Eprn.LastUpdatedDate),
        ["statusUpdatedOn"] = nameof(Eprn.StatusUpdatedOn),
        ["isExport"] = nameof(Eprn.IsExport),
    };

    private static readonly HashSet<string> Sortable =
    [
        "issueDate",
        "prnNumber",
        "tonnageValue",
        "issuedByOrg",
        "organisationName",
        "accreditationNumber",
        "decemberWaste",
        "obligationYear",
        "accreditationYear",
        "createdOn",
        "lastUpdatedDate",
    ];

    public static bool Valid(string[] fields, string? sort = null)
    {
        if (fields.Length == 0 || !fields.All(Columns.ContainsKey) || fields.Distinct().Count() != fields.Length)
            return false;

        if (sort is null)
            return true;

        var seen = new HashSet<string>();
        foreach (var term in sort.Split(','))
        {
            var start = term.IndexOf('[');
            if (start <= 0 || term[start..] is not ("[asc]" or "[desc]") ||
                !Sortable.Contains(term[..start]) || !seen.Add(term[..start]))
                return false;
        }

        return true;
    }

    public static IQueryable<object?[]> Project(IQueryable<Eprn> notes, string[] fields, string? sort)
    {
        var note = Expression.Parameter(typeof(Eprn), "note");
        var first = true;
        foreach (var term in (sort ?? "issueDate[desc],prnNumber[asc]").Split(','))
        {
            var key = Expression.Property(note, Columns[term[..term.IndexOf('[')]]);
            var descending = term.EndsWith("[desc]", StringComparison.Ordinal);
            var method = first
                ? (descending ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy))
                : (descending ? nameof(Queryable.ThenByDescending) : nameof(Queryable.ThenBy));
            notes = notes.Provider.CreateQuery<Eprn>(Expression.Call(
                typeof(Queryable), method, [typeof(Eprn), key.Type], notes.Expression,
                Expression.Quote(Expression.Lambda(key, note))));
            first = false;
        }

        var ordered = ((IOrderedQueryable<Eprn>)notes).ThenBy(p => p.Id);
        var values = fields.Select(field => Expression.Convert(Expression.Property(note, Columns[field]), typeof(object)));
        var projection = Expression.Lambda<Func<Eprn, object?[]>>(Expression.NewArrayInit(typeof(object), values), note);

        return ordered.Select(projection);
    }
}

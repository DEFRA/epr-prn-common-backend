namespace EPR.PRN.Backend.API.Repositories.Interfaces
{
    using EPR.PRN.Backend.API.Common.Dto;
    using EPR.PRN.Backend.API.Common.Enums;
    using EPR.PRN.Backend.API.Dto;
    using EPR.PRN.Backend.Data.DataModels;
    using Microsoft.EntityFrameworkCore.Storage;

    public interface IRepository
    {
        Task<List<Eprn>> GetAllPrnByOrganisationId(Guid orgId);
        Task<Eprn?> GetPrnForOrganisationById(Guid orgId, Guid prnId);
        public IDbContextTransaction BeginTransaction();
        public Task SaveTransaction(IDbContextTransaction transaction);
        void AddPrnStatusHistory(PrnStatusHistory prnStatusHistory);
        Task<int> UpdatePrnStatusIfCurrent(
            int prnId,
            EprnStatus expectedStatus,
            EprnStatus status,
            Guid userId,
            DateTime updateDate,
            string? obligationYear
        );
        IAsyncEnumerable<object?[]> ExportPrns(Guid orgId, int year, string[] fields, string? sort, CancellationToken cancellationToken);

        Task<PaginatedResponseDto<PrnDto>> GetSearchPrnsForOrganisation(
            Guid orgId,
            PaginatedRequestDto request
        );
        Task<List<PrnUpdateStatus>> GetModifiedPrnsbyDate(DateTime fromDate, DateTime toDate);
        Task<Eprn> SavePrnDetails(Eprn entity);
        Task<List<Eprn>> GetPrnsForPrnNumbers(List<string> prnNumbers);

        #region Npwd Specified
        Task<List<NpwdPrnUpdateStatus>> GetModifiedNpwdPrnsbyDate(
            DateTime fromDate,
            DateTime toDate
        );
        Task<List<PrnStatusSync>> GetNpwdSyncStatuses(DateTime fromDate, DateTime toDate);
        Task InsertPeprNpwdSyncPrns(List<PEprNpwdSync> syncedPrns);
        #endregion
    }
}

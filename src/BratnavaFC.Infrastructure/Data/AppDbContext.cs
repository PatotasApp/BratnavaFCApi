using System;
using System.Threading;
using System.Threading.Tasks;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Entities.Billing;
using BratnavaFC.Infrastructure.Data.Configurations;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<MatchEntity> Matches => Set<MatchEntity>();
    public DbSet<MatchPlayerEntity> MatchPlayers => Set<MatchPlayerEntity>();
    public DbSet<VoteEntity> Votes => Set<VoteEntity>();
    public DbSet<TeamColorEntity> TeamColors => Set<TeamColorEntity>();
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<GroupEntity> Groups => Set<GroupEntity>();
    public DbSet<GroupAdminEntity> GroupAdmins => Set<GroupAdminEntity>();
    public DbSet<GroupFinanceiroEntity> GroupFinanceiros => Set<GroupFinanceiroEntity>();
    public DbSet<PlayerEntity> Players => Set<PlayerEntity>();
    public DbSet<GroupSettingsEntity> GroupSettings => Set<GroupSettingsEntity>();
    public DbSet<GoalEntity> Goals => Set<GoalEntity>();
    public DbSet<GroupInviteEntity> GroupInvites => Set<GroupInviteEntity>();
    public DbSet<GroupJoinRequestEntity> GroupJoinRequests => Set<GroupJoinRequestEntity>();
    public DbSet<MatchApplicationEntity> MatchApplications => Set<MatchApplicationEntity>();
    public DbSet<MatchOpeningEntity> MatchOpenings => Set<MatchOpeningEntity>();
    public DbSet<ParticipationActionHistoryEntity> ParticipationActionHistory => Set<ParticipationActionHistoryEntity>();
    public DbSet<CalendarCategoryEntity> CalendarCategories => Set<CalendarCategoryEntity>();
    public DbSet<CalendarEventEntity> CalendarEvents => Set<CalendarEventEntity>();
    public DbSet<MonthlyPaymentEntity> MonthlyPayments => Set<MonthlyPaymentEntity>();
    public DbSet<ExtraChargeEntity> ExtraCharges => Set<ExtraChargeEntity>();
    public DbSet<ExtraChargePaymentEntity> ExtraChargePayments => Set<ExtraChargePaymentEntity>();
    public DbSet<PollEntity> Polls => Set<PollEntity>();
    public DbSet<PollOptionEntity> PollOptions => Set<PollOptionEntity>();
    public DbSet<PollVoteEntity> PollVotes => Set<PollVoteEntity>();
    public DbSet<PollOptionImageEntity> PollOptionImages => Set<PollOptionImageEntity>();
    public DbSet<PollGuestEntity> PollGuests => Set<PollGuestEntity>();
    public DbSet<PushTokenEntity> PushTokens => Set<PushTokenEntity>();
    public DbSet<UserAbsenceEntity> UserAbsences => Set<UserAbsenceEntity>();
    public DbSet<ReplayClipEntity> ReplayClips => Set<ReplayClipEntity>();
    public DbSet<ReplayLikeEntity> ReplayLikes => Set<ReplayLikeEntity>();
    public DbSet<ReplayClipScorerEntity> ReplayClipScorers => Set<ReplayClipScorerEntity>();
    public DbSet<PuskasPollEntity> PuskasPolls => Set<PuskasPollEntity>();
    public DbSet<PuskasVoteEntity> PuskasVotes => Set<PuskasVoteEntity>();
    public DbSet<ReplayFavoriteEntity> ReplayFavorites => Set<ReplayFavoriteEntity>();
    public DbSet<ReplayEventOutboxEntity> ReplayEventOutbox => Set<ReplayEventOutboxEntity>();
    public DbSet<MatchBetEntity> MatchBets => Set<MatchBetEntity>();
    public DbSet<MatchBetSelectionEntity> MatchBetSelections => Set<MatchBetSelectionEntity>();
    public DbSet<UserBetBalanceEntity> UserBetBalances => Set<UserBetBalanceEntity>();
    public DbSet<ScheduledNotificationJobEntity> ScheduledNotificationJobs => Set<ScheduledNotificationJobEntity>();
    public DbSet<UserNotificationEntity> UserNotifications => Set<UserNotificationEntity>();
    public DbSet<ContentReportEntity> ContentReports => Set<ContentReportEntity>();
    public DbSet<UserBlockEntity> UserBlocks => Set<UserBlockEntity>();
    public DbSet<GroupSpreadsheetEntity> GroupSpreadsheets => Set<GroupSpreadsheetEntity>();
    public DbSet<CrmLeadEntity> CrmLeads => Set<CrmLeadEntity>();
    public DbSet<CrmLeadActivityEntity> CrmLeadActivities => Set<CrmLeadActivityEntity>();
    public DbSet<PlatformUserActivityEntity> PlatformUserActivity => Set<PlatformUserActivityEntity>();
    public DbSet<PlatformAccountDeletionEntity> PlatformAccountDeletions => Set<PlatformAccountDeletionEntity>();
    public DbSet<PlatformAnalyticsCoverageEntity> PlatformAnalyticsCoverage => Set<PlatformAnalyticsCoverageEntity>();
    public DbSet<GroupTransactionEntity> GroupTransactions => Set<GroupTransactionEntity>();
    public DbSet<PlayerMatchStatContributionEntity> PlayerMatchStatContributions => Set<PlayerMatchStatContributionEntity>();
    public DbSet<PlayerStatProjectionEntity> PlayerStatProjections => Set<PlayerStatProjectionEntity>();
    public DbSet<SeasonTitleEntity> SeasonTitles => Set<SeasonTitleEntity>();
    public DbSet<SeasonEntity> Seasons => Set<SeasonEntity>();
    public DbSet<ChampionshipEntity> Championships => Set<ChampionshipEntity>();
    public DbSet<ChampionshipTeamEntity> ChampionshipTeams => Set<ChampionshipTeamEntity>();
    public DbSet<ChampionshipPlayerEntity> ChampionshipPlayers => Set<ChampionshipPlayerEntity>();
    public DbSet<ChampionshipVoteEntity> ChampionshipVotes => Set<ChampionshipVoteEntity>();
    public DbSet<ChampionshipBetEntity> ChampionshipBets => Set<ChampionshipBetEntity>();
    public DbSet<ChampionshipBetSelectionEntity> ChampionshipBetSelections => Set<ChampionshipBetSelectionEntity>();
    public DbSet<ChampionshipGameEventEntity> ChampionshipGameEvents => Set<ChampionshipGameEventEntity>();
    public DbSet<BillingSettingsEntity> BillingSettings => Set<BillingSettingsEntity>();
    public DbSet<BillingProductEntity> BillingProducts => Set<BillingProductEntity>();
    public DbSet<GroupBillingEntity> GroupBillings => Set<GroupBillingEntity>();
    public DbSet<BillingTrialGrantEntity> BillingTrialGrants => Set<BillingTrialGrantEntity>();
    public DbSet<BillingPurchaseEntity> BillingPurchases => Set<BillingPurchaseEntity>();
    public DbSet<BillingAdjustmentEntity> BillingAdjustments => Set<BillingAdjustmentEntity>();
    public DbSet<StoreEventEntity> StoreEvents => Set<StoreEventEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new CrmLeadConfiguration());
        modelBuilder.ApplyConfiguration(new CrmLeadActivityConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformUserActivityConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformAccountDeletionConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformAnalyticsCoverageConfiguration());
        // ── Notifications ────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new UserNotificationEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ReplayClipScorerEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PuskasPollEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PuskasVoteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ContentReportEntityConfiguration());
        modelBuilder.ApplyConfiguration(new UserBlockEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupSpreadsheetEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ScheduledNotificationJobEntityConfiguration());

        // ── Replay ───────────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new ReplayEventOutboxEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ReplayClipEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ReplayLikeEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ReplayFavoriteEntityConfiguration());

        // ── Match ────────────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new MatchEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MatchApplicationEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MatchOpeningEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MatchPlayerEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ParticipationActionHistoryEntityConfiguration());
        modelBuilder.ApplyConfiguration(new VoteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GoalEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TeamColorEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlayerMatchStatContributionEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlayerStatProjectionEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SeasonTitleEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SeasonEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipTeamEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipPlayerEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipVoteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipBetEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipBetSelectionEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ChampionshipGameEventEntityConfiguration());

        // ── Users / Groups ───────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new PlayerEntityConfiguration());
        modelBuilder.ApplyConfiguration(new UserEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupAdminEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupFinanceiroEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupSettingsEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupInviteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupJoinRequestEntityConfiguration());
        modelBuilder.ApplyConfiguration(new UserAbsenceEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PushTokenEntityConfiguration());

        // ── Calendar ─────────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new CalendarCategoryEntityConfiguration());
        modelBuilder.ApplyConfiguration(new CalendarEventEntityConfiguration());

        // ── Polls ────────────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new PollEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PollOptionEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PollOptionImageEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PollVoteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PollGuestEntityConfiguration());

        // ── Payments ─────────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new MonthlyPaymentEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ExtraChargeEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ExtraChargePaymentEntityConfiguration());

        // ── Bet ──────────────────────────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new MatchBetEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MatchBetSelectionEntityConfiguration());
        modelBuilder.ApplyConfiguration(new UserBetBalanceEntityConfiguration());

        // ── Financial Transactions ───────────────────────────────────────────
        modelBuilder.ApplyConfiguration(new GroupTransactionEntityConfiguration());

        // ── Cobrança da patota (lojas) ───────────────────────────────────────
        modelBuilder.ApplyConfiguration(new BillingSettingsEntityConfiguration());
        modelBuilder.ApplyConfiguration(new BillingProductEntityConfiguration());
        modelBuilder.ApplyConfiguration(new GroupBillingEntityConfiguration());
        modelBuilder.ApplyConfiguration(new BillingTrialGrantEntityConfiguration());
        modelBuilder.ApplyConfiguration(new BillingPurchaseEntityConfiguration());
        modelBuilder.ApplyConfiguration(new BillingAdjustmentEntityConfiguration());
        modelBuilder.ApplyConfiguration(new StoreEventEntityConfiguration());
    }

    public override int SaveChanges()
    {
        return SaveChanges(true);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CaptureUniformSnapshotsAsync(false, CancellationToken.None).GetAwaiter().GetResult();
        ApplyTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return SaveChangesAsync(true, cancellationToken);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await CaptureUniformSnapshotsAsync(true, cancellationToken);
        ApplyTimestamps();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private async Task CaptureUniformSnapshotsAsync(bool useAsync, CancellationToken ct)
    {
        var matches = ChangeTracker.Entries<MatchEntity>()
            .Where(e => e.State == EntityState.Added || (e.State == EntityState.Modified &&
                (e.Property(x => x.TeamAColorId).IsModified || e.Property(x => x.TeamBColorId).IsModified)))
            .ToList();
        var teams = ChangeTracker.Entries<ChampionshipTeamEntity>()
            .Where(e => e.State == EntityState.Added || (e.State == EntityState.Modified && e.Property(x => x.ColorId).IsModified))
            .ToList();
        if (matches.Count == 0 && teams.Count == 0) return;
        var ids = matches.SelectMany(e => new[] { e.Entity.TeamAColorId, e.Entity.TeamBColorId })
            .Concat(teams.Select(e => e.Entity.ColorId)).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToArray();
        var query = TeamColors.AsNoTracking().Where(c => ids.Contains(c.Id));
        var colors = useAsync ? await query.ToListAsync(ct) : query.ToList();
        var byId = colors.ToDictionary(c => c.Id);
        foreach (var color in ChangeTracker.Entries<TeamColorEntity>().Where(e => e.State != EntityState.Deleted))
            if (ids.Contains(color.Entity.Id)) byId[color.Entity.Id] = color.Entity;
        TeamColorEntity? Find(Guid? id) => id.HasValue ? byId.GetValueOrDefault(id.Value) : null;
        foreach (var entry in matches)
        {
            if (entry.State == EntityState.Added || entry.Property(x => x.TeamAColorId).IsModified)
                entry.Entity.CaptureTeamColorSnapshot(true, Find(entry.Entity.TeamAColorId));
            if (entry.State == EntityState.Added || entry.Property(x => x.TeamBColorId).IsModified)
                entry.Entity.CaptureTeamColorSnapshot(false, Find(entry.Entity.TeamBColorId));
        }
        foreach (var entry in teams) entry.Entity.CaptureColorSnapshot(Find(entry.Entity.ColorId));
    }

    private void ApplyTimestamps()
    {
        var utcNow = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                // O construtor de BaseEntity já inicializa CreateDate; só preenche se estiver zerado,
                // preservando valores definidos explicitamente (ex.: seeds e testes).
                var createDate = entry.Property(nameof(BaseEntity.CreateDate));
                if (createDate.CurrentValue is not DateTime dt || dt == default)
                    createDate.CurrentValue = utcNow;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(nameof(BaseEntity.CreateDate)).IsModified = false;
                entry.Property(nameof(BaseEntity.UpdateDate)).CurrentValue = utcNow;
            }
        }
    }
}

using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace RosterSensei.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<AppUser>, IDataProtectionKeyContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Team> Teams { get; set; }
    public DbSet<Match> Matches { get; set; }
    public DbSet<Opponent> Opponents { get; set; }
    public DbSet<OpponentName> OpponentNames { get; set; }
    public DbSet<MatchMap> MatchMaps { get; set; }
    public DbSet<MatchCoach> MatchCoaches { get; set; }
    public DbSet<MatchDemoImport> MatchDemoImports { get; set; }
    public DbSet<TeamMember> TeamMembers { get; set; }
    public DbSet<TeamInvite> TeamInvites { get; set; }
    public DbSet<TeamEvent> TeamEvents { get; set; }
    public DbSet<TeamEventType> TeamEventTypes { get; set; }
    public DbSet<TeamOffDay> TeamOffDays { get; set; }
    public DbSet<TeamCalendarFeed> TeamCalendarFeeds { get; set; }
    public DbSet<MapRating> MapRatings { get; set; }
    public DbSet<Strat> Strats { get; set; }
    public DbSet<StratNote> StratNotes { get; set; }
    public DbSet<StratRoundType> StratRoundTypes { get; set; }
    public DbSet<StratPosition> StratPositions { get; set; }
    public DbSet<StratAssignment> StratAssignments { get; set; }
    public DbSet<UsedSteamSignIn> UsedSteamSignIns { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<UserAvailability> UserAvailabilities { get; set; }
    public DbSet<AvailabilityOverride> AvailabilityOverrides { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<AvailabilityNudge> AvailabilityNudges { get; set; }
    public DbSet<NotificationSettings> NotificationSettings { get; set; }
    public DbSet<CalendarSubscription> CalendarSubscriptions { get; set; }
    public DbSet<Feedback> Feedback { get; set; }
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }


    private const string CaseInsensitiveCollation = "case_insensitive";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All DateTime values are stored in UTC. Reading them back as DateTimeKind.Utc makes the API
        // serialize them with a trailing "Z", so the browser converts them to the user's local time.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    // Internal, not private: the compiled model (CompiledModel/) creates it too.
    internal sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Postgres compares text case-sensitively. Event type names use this collation so the unique index
        // treats "Scrim" and "scrim" as the same name, matching the check in TeamEventTypeService.
        var postgres = Database.IsNpgsql();
        if (postgres)
            builder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu", deterministic: false);

        // A Steam account can be linked to one user at most, even when two users link it at the same time.
        builder.Entity<AppUser>(user =>
        {
            user.Property(u => u.SteamId)
                .HasMaxLength(17)
                .IsUnicode(false);

            user.HasIndex(u => u.SteamId)
                .IsUnique()
                .HasFilter("\"SteamId\" IS NOT NULL");

            user.Property(u => u.SteamVerified).HasDefaultValue(false);

            user.Property(u => u.SteamPersonaName).HasMaxLength(64);
            user.Property(u => u.SteamAvatarUrl).HasMaxLength(512).IsUnicode(false);
            // The background refresh looks for linked accounts that are due.
            user.HasIndex(u => u.SteamProfileRefreshDueAt);

            // One account per email, even when two sign-ups with the same email arrive at the same time.
            // Identity's own check runs before the insert, so on its own it can't stop that race.
            user.HasIndex(u => u.NormalizedEmail)
                .HasDatabaseName("EmailIndex")
                .IsUnique()
                .HasFilter("\"NormalizedEmail\" IS NOT NULL");
        });

        // Finished Steam sign-ins. The primary key lets each one be used once, across all API instances.
        builder.Entity<UsedSteamSignIn>(used =>
        {
            used.HasKey(s => s.Id);
            used.Property(s => s.Id).HasMaxLength(32).IsUnicode(false);
            used.HasIndex(s => s.ExpiresAt);
        });

        // Refresh tokens of signed-in sessions, looked up by hash. Deleting the user signs them out everywhere.
        builder.Entity<RefreshToken>(token =>
        {
            token.HasKey(t => t.Id);
            token.Property(t => t.UserId).IsRequired().HasMaxLength(450);
            token.Property(t => t.TokenHash).IsRequired().HasMaxLength(64).IsUnicode(false);
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasIndex(t => t.FamilyId);
            token.HasIndex(t => t.UserId);
            token.HasIndex(t => t.ExpiresAt);
            token.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TeamMember>()
            .HasKey(tm => new { tm.UserId, tm.TeamId });

        // Plain index for the Team foreign key, kept alongside the filtered one below.
        builder.Entity<TeamMember>()
            .HasIndex(tm => tm.TeamId);

        // At most one Captain per team, enforced by the database as well as the service.
        builder.Entity<TeamMember>()
            .HasIndex(tm => tm.TeamId, "IX_TeamMembers_OneCaptainPerTeam")
            .IsUnique()
            .HasFilter("\"Role\" = 1");

        builder.Entity<TeamInvite>(invite =>
        {
            invite.Property(i => i.AcceptedByUserId)
                .HasMaxLength(450);

            invite.Property(i => i.TokenHash)
                .HasMaxLength(64)
                .IsUnicode(false);

            invite.HasIndex(i => i.TeamId);

            // A link is looked up by its token hash, and two links can never share one.
            invite.HasIndex(i => i.TokenHash)
                .IsUnique()
                .HasFilter("\"TokenHash\" IS NOT NULL");
        });

        builder.Entity<TeamMember>()
            .HasOne<AppUser>()
            .WithMany(u => u.TeamMemberships)
            .HasForeignKey(tm => tm.UserId);

        builder.Entity<TeamMember>()
            .HasOne(tm => tm.Team)
            .WithMany(t => t.Members)
            .HasForeignKey(tm => tm.TeamId);

        // Participations point at the Identity user, the only user model.
        builder.Entity<MatchParticipation>(participation =>
        {
            participation.HasOne<AppUser>()
                .WithMany(u => u.MatchParticipations)
                .HasForeignKey(p => p.UserId);

            participation.Property(p => p.Role)
                .HasMaxLength(30);

            // 0.01 to 99.99.
            participation.Property(p => p.Rating)
                .HasPrecision(4, 2);

            // ADR up to 999.9, HS% up to 100.
            participation.Property(p => p.Adr)
                .HasPrecision(4, 1);
            participation.Property(p => p.HeadshotPercentage)
                .HasPrecision(4, 1);

            // A player is in a match's lineup at most once. Also the range that a lineup
            // replacement locks, so two replacements of the same lineup run one after the other.
            participation.HasIndex(p => new { p.MatchId, p.UserId })
                .IsUnique();
        });

        builder.Entity<Match>()
            .HasOne(m => m.Team)
            .WithMany(t => t.Matches)
            .HasForeignKey(m => m.TeamId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Match>()
            .HasOne(m => m.Opponent)
            .WithMany(o => o.Matches)
            .HasForeignKey(m => m.OpponentId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Opponent>(opponent =>
        {
            opponent.HasOne(o => o.Team)
                .WithMany()
                .HasForeignKey(o => o.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            opponent.Property(o => o.Name).IsRequired().HasMaxLength(OpponentLimits.MaxNameLength);
            opponent.Property(o => o.Notes).HasMaxLength(OpponentLimits.MaxNotesLength);
            opponent.Property(o => o.Version).IsConcurrencyToken();
        });

        builder.Entity<OpponentName>(name =>
        {
            name.HasOne(n => n.Opponent)
                .WithMany(o => o.Names)
                .HasForeignKey(n => n.OpponentId)
                .OnDelete(DeleteBehavior.Cascade);

            name.Property(n => n.Name).IsRequired().HasMaxLength(OpponentLimits.MaxNameLength);
            name.Property(n => n.Key).IsRequired().HasMaxLength(OpponentLimits.MaxNameLength);

            // A name means one opponent, even when two matches against a new one are saved at the same time.
            name.HasIndex(n => new { n.TeamId, n.Key })
                .IsUnique();
        });

        // EF adds "AND Version = @original" to every UPDATE, so a concurrent edit makes the save fail.
        builder.Entity<Match>()
            .Property(m => m.Version)
            .IsConcurrencyToken();

        builder.Entity<TeamEvent>(e =>
        {
            e.HasOne(te => te.Team)
                .WithMany()
                .HasForeignKey(te => te.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(te => te.Title)
                .IsRequired()
                .HasMaxLength(100);

            e.Property(te => te.Description)
                .HasMaxLength(1000);

            e.Property(te => te.CreatedByUserId)
                .IsRequired()
                .HasMaxLength(450);

            e.HasIndex(te => new { te.TeamId, te.StartTime });

            // Hex SHA-256. Both databases let any number of rows share a NULL, so hand-made events don't clash.
            e.Property(te => te.ImportKey)
                .HasMaxLength(64);
            e.HasIndex(te => new { te.TeamId, te.ImportKey })
                .IsUnique();

            // Removing a link with "keep its events" just clears this.
            e.HasOne(te => te.Feed)
                .WithMany()
                .HasForeignKey(te => te.FeedId)
                .OnDelete(DeleteBehavior.SetNull);

            // A deleted match leaves its calendar event in place.
            e.HasOne(te => te.Match)
                .WithMany()
                .HasForeignKey(te => te.MatchId)
                .OnDelete(DeleteBehavior.SetNull);

            // A type can't be deleted while events still use it; the service moves them to "Other" first.
            e.HasOne(te => te.EventType)
                .WithMany()
                .HasForeignKey(te => te.EventTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // EF adds "AND Version = @original" to every UPDATE, so a concurrent edit makes the save fail.
            e.Property(te => te.Version)
                .IsConcurrencyToken();
        });

        builder.Entity<TeamEventType>(type =>
        {
            type.HasOne(t => t.Team)
                .WithMany(t => t.EventTypes)
                .HasForeignKey(t => t.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            var name = type.Property(t => t.Name)
                .IsRequired()
                .HasMaxLength(50);
            if (postgres)
                name.UseCollation(CaseInsensitiveCollation);

            type.Property(t => t.Color)
                .IsRequired()
                .HasMaxLength(7);

            // Each premade type at most once per team, so a team has exactly one "Other" even when two
            // requests add a premade type at the same time.
            type.HasIndex(t => new { t.TeamId, t.Preset }, "IX_TeamEventTypes_OnePresetPerTeam")
                .IsUnique()
                .HasFilter("\"Preset\" IS NOT NULL");

            type.HasIndex(t => new { t.TeamId, t.Name })
                .IsUnique();
        });

        builder.Entity<TeamCalendarFeed>(feed =>
        {
            feed.HasOne(f => f.Team)
                .WithMany()
                .HasForeignKey(f => f.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            // Like events, a link moves to "Other" before its type is removed.
            feed.HasOne(f => f.EventType)
                .WithMany()
                .HasForeignKey(f => f.EventTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            feed.Property(f => f.Name).IsRequired().HasMaxLength(50);
            feed.Property(f => f.ProtectedUrl).IsRequired().HasMaxLength(4000);
            feed.Property(f => f.UrlHint).IsRequired().HasMaxLength(255);
            feed.Property(f => f.TimeZone).IsRequired().HasMaxLength(64);
            feed.Property(f => f.LastError).HasMaxLength(300);
            feed.Property(f => f.CreatedByUserId).IsRequired().HasMaxLength(450);

            feed.HasIndex(f => f.TeamId);
        });

        builder.Entity<TeamOffDay>(day =>
        {
            day.HasOne(d => d.Team)
                .WithMany()
                .HasForeignKey(d => d.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            day.Property(d => d.CreatedByUserId)
                .IsRequired()
                .HasMaxLength(450);

            day.HasIndex(d => new { d.TeamId, d.Date })
                .IsUnique();
        });

        // Belongs to the user, so deleting the account takes it with them. Teams read it through their members.
        builder.Entity<UserAvailability>(availability =>
        {
            availability.HasKey(a => a.UserId);
            availability.Property(a => a.UserId).HasMaxLength(450);

            availability.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            availability.Property(a => a.TimeZone)
                .IsRequired()
                .HasMaxLength(AvailabilitySlots.MaxTimeZoneLength)
                .IsUnicode(false);

            availability.Property(a => a.WeeklySlots)
                .IsRequired()
                .HasMaxLength(AvailabilitySlots.PerWeek)
                .IsUnicode(false)
                .IsFixedLength();
        });

        builder.Entity<AvailabilityOverride>(day =>
        {
            day.HasOne(o => o.Availability)
                .WithMany(a => a.Overrides)
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            day.Property(o => o.UserId).HasMaxLength(450);

            day.Property(o => o.Slots)
                .IsRequired()
                .HasMaxLength(AvailabilitySlots.PerDay)
                .IsUnicode(false)
                .IsFixedLength();

            // One override per user and date, even when two saves of the same date arrive at once.
            day.HasIndex(o => new { o.UserId, o.Date })
                .IsUnique();
        });

        // Belongs to the user; a team's notifications go with the team.
        builder.Entity<Notification>(notification =>
        {
            notification.Property(n => n.UserId).IsRequired().HasMaxLength(450);
            notification.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            notification.HasOne(n => n.Team)
                .WithMany()
                .HasForeignKey(n => n.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            notification.Property(n => n.Data)
                .IsRequired()
                .HasMaxLength(NotificationLimits.MaxDataLength);

            notification.Property(n => n.Key)
                .HasMaxLength(NotificationLimits.MaxKeyLength)
                .IsUnicode(false);

            // The bell lists a user's newest first.
            notification.HasIndex(n => new { n.UserId, n.CreatedAt });

            // A keyed notification exists at most once per user, even when two API instances send it at once.
            notification.HasIndex(n => new { n.UserId, n.Key })
                .IsUnique()
                .HasFilter("\"Key\" IS NOT NULL");

            // For the cleanup of old ones.
            notification.HasIndex(n => n.CreatedAt);
        });

        // One row per user who changed their notification settings. Goes with the user.
        builder.Entity<NotificationSettings>(settings =>
        {
            settings.HasKey(s => s.UserId);
            settings.Property(s => s.UserId).HasMaxLength(450);
            settings.HasOne<AppUser>()
                .WithOne()
                .HasForeignKey<NotificationSettings>(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // A player's private calendar link. One per user, goes with the user.
        builder.Entity<CalendarSubscription>(subscription =>
        {
            subscription.HasKey(s => s.UserId);
            subscription.Property(s => s.UserId).HasMaxLength(450);
            subscription.HasOne<AppUser>()
                .WithOne()
                .HasForeignKey<CalendarSubscription>(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // A SHA-256 as hex.
            subscription.Property(s => s.TokenHash).IsRequired().HasMaxLength(64);
            subscription.HasIndex(s => s.TokenHash).IsUnique();
            subscription.Property(s => s.ProtectedToken).IsRequired().HasMaxLength(1000);
        });

        // Deleting an account keeps the user row, so AccountDataService deletes the feedback itself; the cascade
        // only runs if the row is ever removed.
        builder.Entity<Feedback>(feedback =>
        {
            feedback.Property(f => f.UserId).IsRequired().HasMaxLength(450);
            feedback.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            feedback.Property(f => f.Message)
                .IsRequired()
                .HasMaxLength(FeedbackLimits.MaxMessageLength);

            feedback.Property(f => f.Page).HasMaxLength(FeedbackLimits.MaxPageLength);

            // The daily limit counts a user's recent ones.
            feedback.HasIndex(f => new { f.UserId, f.CreatedAt });
            // The inbox lists the newest first.
            feedback.HasIndex(f => f.CreatedAt);
        });

        builder.Entity<AvailabilityNudge>(nudge =>
        {
            nudge.HasKey(n => new { n.TeamId, n.WeekStart });

            nudge.HasOne(n => n.Team)
                .WithMany()
                .HasForeignKey(n => n.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            // Not a foreign key: whoever sent it may leave the team or delete their account.
            nudge.Property(n => n.SentByUserId).IsRequired().HasMaxLength(450);
        });

        builder.Entity<Strat>(strat =>
        {
            strat.HasOne(s => s.Team)
                .WithMany()
                .HasForeignKey(s => s.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            strat.Property(s => s.MapName).IsRequired().HasMaxLength(30);
            strat.Property(s => s.RoundType).IsRequired().HasMaxLength(StratLimits.MaxRoundTypeLength);
            strat.Property(s => s.Name).IsRequired().HasMaxLength(StratLimits.MaxNameLength);
            strat.Property(s => s.Position1).HasMaxLength(StratLimits.MaxPositionTextLength);
            strat.Property(s => s.Position2).HasMaxLength(StratLimits.MaxPositionTextLength);
            strat.Property(s => s.Position3).HasMaxLength(StratLimits.MaxPositionTextLength);
            strat.Property(s => s.Position4).HasMaxLength(StratLimits.MaxPositionTextLength);
            strat.Property(s => s.Position5).HasMaxLength(StratLimits.MaxPositionTextLength);
            strat.Property(s => s.Description).HasMaxLength(StratLimits.MaxDescriptionLength);
            strat.Property(s => s.Link).HasMaxLength(StratLimits.MaxLinkLength);
            strat.Property(s => s.Version).IsConcurrencyToken();

            // The tab loads the whole team's stratbook at once.
            strat.HasIndex(s => s.TeamId);
        });

        builder.Entity<StratNote>(note =>
        {
            note.HasOne(n => n.Strat)
                .WithMany(s => s.Notes)
                .HasForeignKey(n => n.StratId)
                .OnDelete(DeleteBehavior.Cascade);

            note.Property(n => n.AuthorId).IsRequired().HasMaxLength(450);
            note.Property(n => n.Text).IsRequired().HasMaxLength(StratLimits.MaxNoteLength);

            // Download my data looks notes up by who wrote them.
            note.HasIndex(n => n.AuthorId);
        });

        builder.Entity<StratRoundType>(type =>
        {
            type.HasOne(t => t.Team)
                .WithMany()
                .HasForeignKey(t => t.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            var name = type.Property(t => t.Name)
                .IsRequired()
                .HasMaxLength(StratLimits.MaxRoundTypeLength);
            if (postgres)
                name.UseCollation(CaseInsensitiveCollation);

            type.HasIndex(t => new { t.TeamId, t.Name })
                .IsUnique();
        });

        builder.Entity<StratPosition>(position =>
        {
            position.HasKey(p => new { p.TeamId, p.Side, p.Slot });

            position.HasOne(p => p.Team)
                .WithMany()
                .HasForeignKey(p => p.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            position.Property(p => p.Name).IsRequired().HasMaxLength(StratLimits.MaxPositionNameLength);
        });

        builder.Entity<StratAssignment>(assignment =>
        {
            assignment.HasKey(a => new { a.TeamId, a.Side, a.Slot });

            // Belongs to the membership, like a map rating.
            assignment.HasOne(a => a.Member)
                .WithMany()
                .HasForeignKey(a => new { a.UserId, a.TeamId })
                .OnDelete(DeleteBehavior.Cascade);

            assignment.Property(a => a.UserId).HasMaxLength(450);

            // One position per player on each side.
            assignment.HasIndex(a => new { a.UserId, a.TeamId, a.Side })
                .IsUnique();
        });

        builder.Entity<MapRating>(rating =>
        {
            // Belongs to the membership, not the team or the user directly: leaving, being removed and
            // deleting the team all take the member's ratings with them, and a rating can't be saved for
            // someone who isn't (or is no longer) on the team, even when they leave mid-request.
            rating.HasOne(r => r.Member)
                .WithMany()
                .HasForeignKey(r => new { r.UserId, r.TeamId })
                .OnDelete(DeleteBehavior.Cascade);

            rating.Property(r => r.UserId)
                .HasMaxLength(450);

            rating.Property(r => r.MapName)
                .IsRequired()
                .HasMaxLength(30);

            // 1.0 to 10.0.
            rating.Property(r => r.Rating)
                .HasPrecision(3, 1);

            // One rating per member, map and side, even when two saves of a first rating arrive at once.
            // Also covers the foreign key to the membership.
            rating.HasIndex(r => new { r.UserId, r.TeamId, r.MapName, r.Side })
                .IsUnique();

            // The tab loads the whole team's ratings at once.
            rating.HasIndex(r => r.TeamId);
        });

        builder.Entity<MatchMap>(map =>
        {
            map.HasOne(mm => mm.Match)
                .WithMany(m => m.Maps)
                .HasForeignKey(mm => mm.MatchId)
                .OnDelete(DeleteBehavior.Cascade);

            map.Property(mm => mm.MapName)
                .IsRequired()
                .HasMaxLength(50);

            map.HasIndex(mm => new { mm.MatchId, mm.Order })
                .IsUnique();
        });

        builder.Entity<MatchCoach>(coach =>
        {
            coach.HasOne(c => c.Match)
                .WithMany(m => m.Coaches)
                .HasForeignKey(c => c.MatchId)
                .OnDelete(DeleteBehavior.Cascade);

            coach.Property(c => c.UserId).HasMaxLength(450);
            coach.Property(c => c.Name).HasMaxLength(MatchCoachLimits.MaxNameLength);
            coach.Property(c => c.SteamId).HasMaxLength(20);

            // Not a foreign key: a coach who deletes their account stays in the match's history by name.
            coach.HasIndex(c => new { c.MatchId, c.UserId })
                .IsUnique()
                .HasFilter("\"UserId\" IS NOT NULL");
            coach.HasIndex(c => new { c.MatchId, c.SteamId })
                .IsUnique()
                .HasFilter("\"SteamId\" IS NOT NULL");
        });

        builder.Entity<MatchDemoImport>(import =>
        {
            import.HasOne(i => i.Match)
                .WithMany(m => m.DemoImports)
                .HasForeignKey(i => i.MatchId)
                .OnDelete(DeleteBehavior.Cascade);

            import.Property(i => i.MapName).IsRequired().HasMaxLength(50);
            import.Property(i => i.Fingerprint).IsRequired().HasMaxLength(64);
            import.Property(i => i.ParserVersion).IsRequired().HasMaxLength(50);
            import.Property(i => i.ImportedByUserId).IsRequired().HasMaxLength(450);

            // One demo per map of a match.
            import.HasIndex(i => new { i.MatchId, i.MapOrder })
                .IsUnique();
            // The same demo can't be imported twice by one team, even by two people at once.
            import.HasIndex(i => new { i.TeamId, i.Fingerprint })
                .IsUnique();
            // For the update guard's "newest patch imported so far".
            import.HasIndex(i => i.PatchVersion);
        });

        builder.Entity<DemoPlayerStats>(stats =>
        {
            stats.HasOne(s => s.MatchDemoImport)
                .WithMany(i => i.Players)
                .HasForeignKey(s => s.MatchDemoImportId)
                .OnDelete(DeleteBehavior.Cascade);

            stats.Property(s => s.UserId).IsRequired().HasMaxLength(450);
            stats.Property(s => s.SteamId).IsRequired().HasMaxLength(20);

            stats.HasIndex(s => new { s.MatchDemoImportId, s.UserId })
                .IsUnique();
        });

        builder.Entity<DemoRound>(round =>
        {
            round.ToTable("DemoRounds");

            round.HasOne(r => r.MatchDemoImport)
                .WithMany(i => i.RoundLog)
                .HasForeignKey(r => r.MatchDemoImportId)
                .OnDelete(DeleteBehavior.Cascade);

            round.HasIndex(r => new { r.MatchDemoImportId, r.Number })
                .IsUnique();
        });

        builder.Entity<Team>(team =>
        {
            team.Property(t => t.Name)
                .IsRequired()
                .HasMaxLength(100);

            // Ownership lives on the team, so a team always has exactly one Owner.
            team.Property(t => t.OwnerId)
                .IsRequired()
                .HasMaxLength(450);

            team.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(t => t.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

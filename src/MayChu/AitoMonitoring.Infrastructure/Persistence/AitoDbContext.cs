using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.Persistence;

public sealed class AitoDbContext(DbContextOptions<AitoDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<SourceIdentity> SourceIdentities => Set<SourceIdentity>();
    public DbSet<SignalSource> SignalSources => Set<SignalSource>();
    public DbSet<QuantityDefinition> QuantityDefinitions => Set<QuantityDefinition>();
    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<SourceMappingVersion> SourceMappingVersions => Set<SourceMappingVersion>();
    public DbSet<IngestBatchJournal> IngestBatchJournals => Set<IngestBatchJournal>();
    public DbSet<IngestSample> IngestSamples => Set<IngestSample>();
    public DbSet<IngestSampleConflict> IngestSampleConflicts => Set<IngestSampleConflict>();
    public DbSet<IngestOutbox> IngestOutbox => Set<IngestOutbox>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasPostgresExtension("postgis");
        b.HasPostgresExtension("btree_gist");

        b.Entity<Customer>(e =>
        {
            e.ToTable("customer", "core");
            e.HasKey(x => x.CustomerId);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<Project>(e =>
        {
            e.ToTable("project", "core");
            e.HasKey(x => x.ProjectId);
            e.HasIndex(x => new { x.CustomerId, x.Code }).IsUnique();
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SourceIdentity>(e =>
        {
            e.ToTable("source_identity", "core");
            e.HasKey(x => x.SourceIdentityId);
            e.HasIndex(x => x.SecretHash).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SignalSource>(e =>
        {
            e.ToTable("signal_source", "core", t => t.HasCheckConstraint("ck_signal_source_kind", "kind IN ('VIA_CHANNEL','DIRECT')"));
            e.HasKey(x => x.SignalSourceId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<QuantityDefinition>(e =>
        {
            e.ToTable("quantity_definition", "core");
            e.HasKey(x => x.QuantityId);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<Measurement>(e =>
        {
            e.ToTable("measurement", "core");
            e.HasKey(x => x.MeasurementId);
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<QuantityDefinition>().WithMany().HasForeignKey(x => x.QuantityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SourceMappingVersion>(e =>
        {
            e.ToTable("source_mapping_version", "core", t =>
                t.HasCheckConstraint("ck_source_mapping_interval", "effective_to IS NULL OR effective_to > effective_from"));
            e.HasKey(x => x.MappingVersionId);
            e.HasIndex(x => new { x.SignalSourceId, x.EffectiveFrom });
            e.HasOne<SignalSource>().WithMany().HasForeignKey(x => x.SignalSourceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Restrict);
            // Ràng buộc loại trừ chồng lấn (R-01/QA-06) được tạo bằng SQL trong migration (EF không mô hình hóa EXCLUDE).
        });

        b.Entity<IngestBatchJournal>(e =>
        {
            e.ToTable("batch_journal", "ingest");
            e.HasKey(x => x.BatchId);
            e.HasIndex(x => new { x.SourceIdentityId, x.AcceptedAt });
            e.Property(x => x.PayloadHash).HasMaxLength(64).IsFixedLength();
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.Property(x => x.Receipt).HasColumnType("jsonb");
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IngestSample>(e =>
        {
            e.ToTable("sample_ledger", "ingest", t => t.HasCheckConstraint("ck_sample_status", "status IN ('ACCEPTED','QUARANTINED')"));
            e.HasKey(x => x.SampleId);
            e.HasIndex(x => new { x.SourceIdentityId, x.SourceSampleId, x.SignalSourceId, x.MeasurementId })
                .IsUnique().HasDatabaseName("ux_sample_identity");
            e.HasIndex(x => new { x.ProjectId, x.MeasuredAt });
            e.Property(x => x.PayloadHash).HasMaxLength(64).IsFixedLength();
            e.HasOne<IngestBatchJournal>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IngestSampleConflict>(e =>
        {
            e.ToTable("sample_conflict", "ingest");
            e.HasKey(x => x.ConflictId);
            e.HasOne<IngestBatchJournal>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IngestOutbox>(e =>
        {
            e.ToTable("outbox", "ingest");
            e.HasKey(x => x.JobId);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasOne<IngestBatchJournal>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

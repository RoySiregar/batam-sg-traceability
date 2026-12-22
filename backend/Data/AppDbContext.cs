using BatamSg.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace BatamSg.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<BatchItem> BatchItems => Set<BatchItem>();
    public DbSet<BatchCheckpoint> BatchCheckpoints => Set<BatchCheckpoint>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Batch>(entity =>
        {
            entity.ToTable("batches");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.BatchId).IsUnique();
            entity.Property(x => x.BatchId).HasMaxLength(66).IsRequired();
            entity.Property(x => x.BatchCode).HasMaxLength(100).IsRequired();
            entity.Property(x => x.SupplierName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.BuyerName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Origin).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Destination).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Product).HasMaxLength(200).IsRequired();
            entity.Property(x => x.MetadataJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.DocHash).HasMaxLength(66).IsRequired();
            entity.Property(x => x.MerkleRoot).HasMaxLength(66).IsRequired();
            entity.Property(x => x.CertificateFileName).HasMaxLength(260);
            entity.Property(x => x.CertificateHash).HasMaxLength(66).IsRequired();
            entity.Property(x => x.CertificateStoragePath).HasMaxLength(500);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.AnchorStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.OnChainTxHash).HasMaxLength(100);
            entity.HasMany(x => x.Items)
                .WithOne(x => x.BatchRecord)
                .HasForeignKey(x => x.BatchRecordId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.Checkpoints)
                .WithOne(x => x.BatchRecord)
                .HasForeignKey(x => x.BatchRecordId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BatchItem>(entity =>
        {
            entity.ToTable("batch_items");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.BatchRecordId, x.ItemIndex }).IsUnique();
            entity.Property(x => x.Sku).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Unit).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CanonicalJson).HasColumnType("text").IsRequired();
            entity.Property(x => x.ItemHash).HasMaxLength(66).IsRequired();
        });

        modelBuilder.Entity<BatchCheckpoint>(entity =>
        {
            entity.ToTable("batch_checkpoints");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.BatchRecordId);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.MerkleRoot).HasMaxLength(66).IsRequired();
            entity.Property(x => x.DocHash).HasMaxLength(66).IsRequired();
            entity.Property(x => x.Actor).HasMaxLength(42).IsRequired();
            entity.Property(x => x.Signature).HasColumnType("text").IsRequired();
            entity.Property(x => x.AnchorStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.TxHash).HasMaxLength(100);
        });

        modelBuilder.Entity<OutboxEvent>(entity =>
        {
            entity.ToTable("outbox_events");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.AggregateId).HasColumnName("aggregate_id").HasMaxLength(66).IsRequired();
            entity.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(64).IsRequired();
            entity.Property(x => x.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Attempts).HasColumnName("attempts").IsRequired();
            entity.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at").IsRequired();
            entity.Property(x => x.LockedUntil).HasColumnName("locked_until");
            entity.Property(x => x.LastError).HasColumnName("last_error").HasColumnType("text");
            entity.Property(x => x.TxHash).HasColumnName("tx_hash").HasMaxLength(100);
            entity.Property(x => x.BatchCheckpointId).HasColumnName("batch_checkpoint_id");
            entity.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.Property(x => x.ProcessedAt).HasColumnName("processed_at");
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
        });
    }
}

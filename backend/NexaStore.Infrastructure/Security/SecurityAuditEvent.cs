using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NexaStore.Infrastructure.Persistence;

namespace NexaStore.Infrastructure.Security
{
    public sealed class SecurityAuditEvent
    {
        public SecurityAuditEvent()
        {

        }
        public SecurityAuditEvent(string category, string action, string outcome, string actorId, string actorRole, Guid? customerId, string? resourceType,
            string? resourceId, string correlationId, string details, DateTimeOffset occurredAt)
        {
            Id = Guid.NewGuid();
            Category = category;
            Action = action;
            Outcome = outcome;
            ActorId = actorId;
            ActorRole = actorRole;
            CustomerId = customerId;
            ResourceType = resourceType;
            ResourceId = resourceId;
            CorrelationId = correlationId;
            Details = details;
            OccurredAt = occurredAt;
        }
        public Guid Id { get; private set; }
        public string Category { get; private set; } = string.Empty;
        public string Action { get; private set; } = string.Empty;
        public string Outcome { get; private set; } = string.Empty;
        public string ActorId { get; private set; } = string.Empty;
        public string ActorRole { get; private set; } = string.Empty;
        public Guid? CustomerId { get; private set; }
        public string? ResourceType { get; private set; }
        public string? ResourceId { get; private set; }
        public string CorrelationId { get; private set; } = string.Empty;
        public string Details { get; private set; } = "{}";
        public DateTimeOffset OccurredAt { get; private set; }
    }

    internal sealed class SecurityAuditEventConfiguration : IEntityTypeConfiguration<SecurityAuditEvent>
    {
        public void Configure(EntityTypeBuilder<SecurityAuditEvent> builder)
        {
            builder.ToTable("security_audit_events");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Id).ValueGeneratedNever();
            builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
            builder.Property(x => x.Action).HasMaxLength(120).IsRequired();
            builder.Property(x => x.Outcome).HasMaxLength(40).IsRequired();
            builder.Property(x => x.ActorId).HasMaxLength(200).IsRequired();
            builder.Property(x => x.ActorRole).HasMaxLength(80).IsRequired();
            builder.Property(x => x.ResourceType).HasMaxLength(80);
            builder.Property(x => x.ResourceId).HasMaxLength(200);
            builder.Property(x => x.CorrelationId).HasMaxLength(100).IsRequired();
            builder.Property(x => x.Details).HasColumnType("jsonb").IsRequired();
            builder.HasIndex(x => x.OccurredAt);
            builder.HasIndex(x => new { x.Category, x.Action, x.Outcome });
            builder.HasIndex(x => x.CorrelationId);
        }
    }
    public sealed class SecurityAuditService(NexaStoreDbContext db, TimeProvider timeProvider)
    {
        public async Task WriteAsync(string category, string action, string outcome, string actorId, string actorRole,
            Guid? customerId, string? resourceType, string? resourceId, string correlationId, string detailsJson, CancellationToken token)
        {
            db.SecurityAuditEvents.Add(new(category, action, outcome, Limit(actorId, 200)!, Limit(actorRole, 80)!, customerId,
                Limit(resourceType, 80), Limit(resourceId, 200), Limit(correlationId, 100)!, detailsJson, timeProvider.GetUtcNow()));
            await db.SaveChangesAsync(token);
        }
        public async Task<List<SecurityAuditEvent>> ListAsync(int take, CancellationToken token)
        {
            var limit = Math.Clamp(take, 1, 200);
            var query = db.SecurityAuditEvents.AsNoTracking();
            return db.Database.ProviderName?.Contains("Sqlite", StringComparison.Ordinal) == true
                ? (await query.ToListAsync(token)).OrderByDescending(x => x.OccurredAt).Take(limit).ToList()
                : await query.OrderByDescending(x => x.OccurredAt).Take(limit).ToListAsync(token);
        }
        private static string? Limit(string? value, int size) => value is null ? null : value[..Math.Min(value.Length, size)];
    }
}
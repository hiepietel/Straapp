using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Straapp.Domain.Sync;

namespace Straapp.Persistence.Configurations;

internal sealed class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    public void Configure(EntityTypeBuilder<SyncRun> builder)
    {
        builder.HasKey(r => r.Id);
        builder.Property(r => r.State).HasConversion<string>();
        builder.Property(r => r.Source).HasConversion<string>();
        builder.Property(r => r.Message).HasMaxLength(SyncRun.MaxMessageLength);
    }
}

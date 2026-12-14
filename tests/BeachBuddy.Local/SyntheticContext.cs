using BeachBuddy.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.Local;

// The application override only inserts personal seed rows. Keep entity conventions and omit that data.
internal sealed class SyntheticContext(DbContextOptions<BeachBuddyContext> options) : BeachBuddyContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlite())
        {
            // SQLite cannot order DateTimeOffset. All synthetic request dates are UTC.
            modelBuilder.Entity<BeachBuddy.Entities.RequestedItem>().Property(i => i.CreatedDateTime)
                .HasConversion(d => d.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
        }
    }
}

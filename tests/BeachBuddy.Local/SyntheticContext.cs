using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BeachBuddy.Local;

// The application override only inserts personal seed rows. Keep entity conventions and omit that data.
internal sealed class SyntheticContext(DbContextOptions<BeachBuddyContext> options) : BeachBuddyContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlite()) ConfigureRequestDates(modelBuilder);
    }

    // SQLite cannot compare DateTimeOffset. Keep both synthetic migration schemas on UTC ticks.
    internal static void ConfigureRequestDates(ModelBuilder modelBuilder)
    {
        var ticks = new ValueConverter<DateTimeOffset, long>(
            date => date.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero));
        var requests = modelBuilder.Entity<RequestedItem>();
        requests.Property(i => i.CreatedDateTime).HasConversion(ticks);
        requests.Property(i => i.CompletedDateTime).HasConversion(ticks);
    }
}

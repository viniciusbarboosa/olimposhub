using Microsoft.EntityFrameworkCore;
using OlimposHub.Domain.Entities;

namespace OlimposHub.Infrastructure.Persistence;

public class OlimposDbContext(DbContextOptions<OlimposDbContext> options) : DbContext(options)
{
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OlimposDbContext).Assembly);
    }
}

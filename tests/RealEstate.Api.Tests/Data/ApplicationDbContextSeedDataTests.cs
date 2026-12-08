using System.Reflection;
using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;

namespace RealEstate.Api.Tests.Data;

// Catches a real incident (2026-12-08): BusinessTypeCriteria.Notes seed data for 2 new rows
// (added for the brand-cannibalization feature) exceeded the column's own HasMaxLength(500)
// constraint. Neither `dotnet build` nor `dotnet ef migrations has-pending-model-changes` catches
// this — both check schema/model shape, not seed VALUES against the constraints the model itself
// declares — so it only surfaced when Postgres actually ran the INSERT, which crashed the app on
// startup (Program.cs calls Migrate() at boot) in both dev and prod. This checks every HasData
// seed row, for every entity in the model, against every string property's configured MaxLength —
// not just BusinessTypeCriteria.Notes — so the same mistake on any other seeded entity/column
// fails `dotnet test` instead of a deploy.
public class ApplicationDbContextSeedDataTests
{
    private static ApplicationDbContext MakeContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase("seed-data-validation-only")
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public void SeedData_NeverExceedsItsOwnColumnMaxLength()
    {
        using var context = MakeContext();
        var violations = new List<string>();

        // GetSeedData throws on context.Model (the compiled, "read-optimized" runtime model has
        // seed data stripped out — it isn't needed to serve ordinary queries). Building a fresh
        // ModelBuilder and invoking OnModelCreating directly (it's protected, hence reflection)
        // gives the pre-finalization mutable model, where HasData's rows are still present.
        var modelBuilder = new ModelBuilder();
        var onModelCreating = typeof(ApplicationDbContext).GetMethod("OnModelCreating", BindingFlags.NonPublic | BindingFlags.Instance)!;
        onModelCreating.Invoke(context, [modelBuilder]);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var maxLengthByProperty = entityType.GetProperties()
                .Where(p => p.ClrType == typeof(string) && p.GetMaxLength() is not null)
                .ToDictionary(p => p.Name, p => p.GetMaxLength()!.Value);
            if (maxLengthByProperty.Count == 0) continue;

            foreach (var seedRow in entityType.GetSeedData())
            {
                foreach (var (propertyName, maxLength) in maxLengthByProperty)
                {
                    if (seedRow.TryGetValue(propertyName, out var value) && value is string s && s.Length > maxLength)
                    {
                        violations.Add($"{entityType.ClrType.Name}.{propertyName}: {s.Length} chars, column max is {maxLength} — \"{s[..Math.Min(60, s.Length)]}...\"");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Seed data exceeds its own column's MaxLength:\n" + string.Join("\n", violations));
    }
}

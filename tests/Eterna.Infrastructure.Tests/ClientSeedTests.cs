using Eterna.Application.Abstractions;
using Eterna.Infrastructure.Persistence;
using Eterna.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;

namespace Eterna.Infrastructure.Tests;

public sealed class ClientSeedTests
{
    [Fact]
    public async Task EnsureSeededAsync_inserts_six_canonical_clients_and_does_not_update_unchanged_records()
    {
        var options = new DbContextOptionsBuilder<EternaDbContext>()
            .UseInMemoryDatabase($"ClientSeed_Idempotent_{Guid.NewGuid():N}")
            .Options;

        var initialTime = new DateTimeOffset(2026, 9, 17, 8, 0, 0, TimeSpan.Zero);
        var clock = new MutableClock(initialTime);

        await using (var context = new EternaDbContext(options))
        {
            await ClientSeed.EnsureSeededAsync(context, clock);
        }

        await using (var context = new EternaDbContext(options))
        {
            var seeded = await context.Clients
                .OrderBy(client => client.DisplayOrder)
                .ToListAsync();

            Assert.Equal(6, seeded.Count);
            Assert.Equal(
                ["cudds", "nabila-hayel", "atiiq", "iron-grip", "reehan-bahaa", "aftertale"],
                seeded.Select(client => client.Slug).ToArray());
            Assert.All(seeded, client =>
            {
                Assert.Equal(initialTime, client.CreatedAt);
                Assert.Equal(initialTime, client.UpdatedAt);
                Assert.True(client.IsActive);
            });
        }

        // Re-seeding at a later timestamp must not mutate UpdatedAt when no fields changed.
        var secondTime = initialTime.AddHours(6);
        clock.UtcNow = secondTime;

        await using (var context = new EternaDbContext(options))
        {
            await ClientSeed.EnsureSeededAsync(context, clock);
        }

        await using (var context = new EternaDbContext(options))
        {
            var afterSecondSeed = await context.Clients
                .OrderBy(client => client.DisplayOrder)
                .ToListAsync();

            Assert.Equal(6, afterSecondSeed.Count);
            Assert.All(afterSecondSeed, client => Assert.Equal(initialTime, client.UpdatedAt));
        }

        // Mutating a single client causes only that client to be updated on the next seed pass.
        var thirdTime = initialTime.AddHours(12);
        clock.UtcNow = thirdTime;

        await using (var context = new EternaDbContext(options))
        {
            var cudds = await context.Clients.SingleAsync(client => client.Id == ClientSeed.CuddsId);
            cudds.Industry = "Outdated Industry";
            await context.SaveChangesAsync();
        }

        await using (var context = new EternaDbContext(options))
        {
            await ClientSeed.EnsureSeededAsync(context, clock);
        }

        await using (var context = new EternaDbContext(options))
        {
            var afterThirdSeed = await context.Clients
                .OrderBy(client => client.DisplayOrder)
                .ToListAsync();

            var cudds = afterThirdSeed.Single(client => client.Id == ClientSeed.CuddsId);
            Assert.Equal("Bedding & Home Essentials", cudds.Industry);
            Assert.Equal(thirdTime, cudds.UpdatedAt);

            var unchanged = afterThirdSeed.Where(client => client.Id != ClientSeed.CuddsId).ToList();
            Assert.Equal(5, unchanged.Count);
            Assert.All(unchanged, client => Assert.Equal(initialTime, client.UpdatedAt));
        }
    }

    private sealed class MutableClock(DateTimeOffset initial) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = initial;
    }
}

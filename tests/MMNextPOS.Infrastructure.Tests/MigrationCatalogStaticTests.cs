using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using MMNextPOS.Infrastructure;

namespace MMNextPOS.Infrastructure.Tests
{
    public sealed class MigrationCatalogStaticTests
    {
        private const int ExpectedMigrationCount = 27;
        private const string MigrationResourcePrefix = "MMNextPOS.Infrastructure.Migrations.";

        [Fact]
        public void RegisteredMigrationChain_MatchesEmbeddedSqlResources()
        {
            var assembly = typeof(MigrationRunner).Assembly;
            var runner = new MigrationRunner(
                Mock.Of<IUnitOfWork>(),
                NullLogger<MigrationRunner>.Instance,
                Options.Create(new ConnectionStringOptions()));

            var migrationsField = typeof(MigrationRunner).GetField(
                "_migrations",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(migrationsField);
            var migrations = Assert.IsAssignableFrom<IReadOnlyList<MigrationInfo>>(
                migrationsField.GetValue(runner));

            var expectedVersions = Enumerable.Range(0, ExpectedMigrationCount)
                .Select(version => version.ToString("D3"))
                .ToArray();
            Assert.Equal(expectedVersions, migrations.Select(migration => migration.Version));
            Assert.Equal("026", migrations[^1].Version);

            var embeddedMigrationResources = assembly.GetManifestResourceNames()
                .Where(resourceName => resourceName.StartsWith(MigrationResourcePrefix, StringComparison.Ordinal)
                    && resourceName.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                .OrderBy(resourceName => resourceName, StringComparer.Ordinal)
                .ToArray();
            var registeredMigrationResources = migrations
                .Select(migration => migration.ResourceName)
                .OrderBy(resourceName => resourceName, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(embeddedMigrationResources, registeredMigrationResources);
            Assert.Equal(
                expectedVersions,
                embeddedMigrationResources.Select(resourceName =>
                    resourceName[MigrationResourcePrefix.Length..].Split('_', 2)[0]));
        }
    }
}

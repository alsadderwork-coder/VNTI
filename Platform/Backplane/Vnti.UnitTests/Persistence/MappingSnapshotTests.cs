using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.UnitTests.Persistence;

/// <summary>
/// ADR-010: the hbm XML that convention automapping generates is committed per store, so every
/// mapping change shows up in review. Set VNTI_UPDATE_MAPPING_SNAPSHOTS=1 to rewrite the snapshots.
/// </summary>
public sealed class MappingSnapshotTests
{
    [Theory]
    [InlineData(StoreKind.Home)]
    [InlineData(StoreKind.Vault)]
    [InlineData(StoreKind.Node)]
    [InlineData(StoreKind.Operator)]
    public void Generated_mapping_matches_committed_snapshot(StoreKind store)
    {
        var actual = Normalise(SessionFactoryBuilder.ExportMappingXml(store));
        var fileName = $"{store.ToString().ToLowerInvariant()}.hbm.xml";

        if (Environment.GetEnvironmentVariable("VNTI_UPDATE_MAPPING_SNAPSHOTS") == "1")
        {
            File.WriteAllText(Path.Combine(SourceSnapshotDirectory(), fileName), actual);
            return;
        }

        var expectedPath = Path.Combine(AppContext.BaseDirectory, "Persistence", "Snapshots", fileName);
        Assert.True(File.Exists(expectedPath), $"Missing snapshot {fileName}. Run the tests with VNTI_UPDATE_MAPPING_SNAPSHOTS=1 and commit the file.");
        Assert.Equal(Normalise(File.ReadAllText(expectedPath)), actual);
    }

    private static string Normalise(string xml) => xml.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private static string SourceSnapshotDirectory([System.Runtime.CompilerServices.CallerFilePath] string callerPath = "") =>
        Path.Combine(Path.GetDirectoryName(callerPath)!, "Snapshots");
}

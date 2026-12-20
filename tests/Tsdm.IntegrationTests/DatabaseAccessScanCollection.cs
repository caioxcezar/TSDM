using Xunit;
using Xunit.v3;

namespace Tsdm.IntegrationTests;

/// <summary>Queries that scan <c>sys.databases</c> with <c>HAS_DBACCESS(name)</c> (or read across every
/// accessible database) briefly acquire shared locks on each database. Parallel tests that run
/// <c>ALTER DATABASE ... SET SINGLE_USER/OFFLINE/READ_ONLY WITH ROLLBACK IMMEDIATE</c> kill those
/// active sessions with error 596 ("the session is in the kill state"), even when pooled idle
/// connections are cleared first. Isolating these test classes prevents concurrent
/// <c>WITH ROLLBACK IMMEDIATE</c> calls from killing active server-wide database scans.</summary>
[CollectionDefinition(nameof(DatabaseAccessScanCollection), DisableParallelization = true)]
public sealed class DatabaseAccessScanCollection;

/// <summary>Puts a test class in <see cref="DatabaseAccessScanCollection"/> and gives its tests the
/// <c>CiGroup=DatabaseScan</c> trait. Linux CI runs these tests last, in a process of their own, with
/// no other integration test running.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class DatabaseAccessScanAttribute : Attribute, ICollectionAttribute, ITraitAttribute
{
    public const string Trait = "DatabaseScan";

    public string Name => nameof(DatabaseAccessScanCollection);

    public Type? Type => null;

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new(CiGroupTests.TraitName, Trait)];
}

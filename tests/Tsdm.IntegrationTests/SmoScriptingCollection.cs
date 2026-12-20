using Xunit;
using Xunit.v3;

namespace Tsdm.IntegrationTests;

/// <summary>SMO's static <c>Microsoft.SqlServer.Management.Sdk.Sfc.Enumerator</c> query builder
/// is not thread-safe under concurrent calls in the same process (concurrent template expansion
/// can produce malformed SQL such as <c>Incorrect syntax near '&lt;'</c>). Sharing one xUnit
/// collection serializes SMO test classes against each other while still allowing non-SMO
/// integration tests to run in parallel.</summary>
[CollectionDefinition(nameof(SmoScriptingCollection))]
public sealed class SmoScriptingCollection;

/// <summary>Puts a test class in <see cref="SmoScriptingCollection"/> and gives its tests the
/// <c>CiGroup=Smo</c> trait. Linux CI runs these tests after the other integration tests, as one
/// process per SQL Server fixture, so each server still runs at most one SMO test at a time.
/// Every test takes the fixture port as its first argument (<c>int port</c>), which is how CI tells
/// the servers apart; <see cref="CiGroupTests"/> enforces both rules.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class SmoScriptingAttribute : Attribute, ICollectionAttribute, ITraitAttribute
{
    public const string Trait = "Smo";

    public string Name => nameof(SmoScriptingCollection);

    public Type? Type => null;

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new(CiGroupTests.TraitName, Trait)];
}

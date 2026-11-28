using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>SMO's static <c>Microsoft.SqlServer.Management.Sdk.Sfc.Enumerator</c> query builder
/// is not thread-safe under concurrent calls in the same process (concurrent template expansion
/// can produce malformed SQL such as <c>Incorrect syntax near '&lt;'</c>). Sharing one xUnit
/// collection serializes SMO test classes against each other while still allowing non-SMO
/// integration tests to run in parallel.</summary>
[CollectionDefinition(nameof(SmoScriptingCollection))]
public sealed class SmoScriptingCollection;

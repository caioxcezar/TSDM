using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>The SQL Server Agent tests create, read and drop jobs, operators, alerts and proxies in
/// <c>msdb</c> on the same fixture. Run in parallel with each other, the msdb stored procedures and
/// catalog reads deadlock ("chosen as the deadlock victim"), as seen in
/// <c>AgentProxyIntegrationTests</c> and <c>AgentOperatorIntegrationTests</c>. Sharing one collection
/// runs them one at a time; together they take about 13 seconds, still in parallel with other tests.</summary>
[CollectionDefinition(nameof(SqlAgentCollection))]
public sealed class SqlAgentCollection;

using System.Reflection;
using Xunit;
using Xunit.v3;

namespace Tsdm.IntegrationTests;

/// <summary>Keeps the integration tests sortable into the Linux CI groups in scripts/ci/verify.sh.
/// That script filters on the <see cref="TraitName"/> trait and on the <c>port: N</c> part of SMO test
/// display names, and checks before running that every test falls into exactly one group.</summary>
public sealed class CiGroupTests
{
    public const string TraitName = "CiGroup";

    /// <summary>The SQL Server fixtures CI runs SMO tests against, one process per port.</summary>
    public static readonly int[] SmoServerPorts = [15417, 15422, 15425];

    private static readonly Type[] TestClasses = typeof(CiGroupTests).Assembly.GetTypes()
        .Where(type => type.GetMethods().Any(method => method.GetCustomAttributes<FactAttribute>().Any()))
        .ToArray();

    [Fact]
    public void SmoAndScanCollections_AreJoinedOnlyThroughTheirTraitAttributes()
    {
        string[] isolated = [nameof(SmoScriptingCollection), nameof(DatabaseAccessScanCollection)];
        string[] bare = TestClasses
            .Where(type => type.GetCustomAttributes<CollectionAttribute>().Any(collection => isolated.Contains(collection.Name)))
            .Select(type => type.Name)
            .ToArray();
        Assert.Empty(bare);
    }

    [Fact]
    public void SmoTests_TakeAFixturePortAsTheirFirstArgument()
    {
        var problems = new List<string>();
        foreach (var type in TestClasses.Where(type => type.GetCustomAttribute<SmoScriptingAttribute>() is not null))
        {
            foreach (var method in type.GetMethods().Where(method => method.GetCustomAttributes<FactAttribute>().Any()))
            {
                string name = $"{type.Name}.{method.Name}";
                var parameters = method.GetParameters();
                if (parameters.Length == 0 || parameters[0].Name != "port" || parameters[0].ParameterType != typeof(int))
                {
                    problems.Add($"{name}: the first parameter must be 'int port'");
                    continue;
                }
                var rows = method.GetCustomAttributes<DataAttribute>().ToArray();
                if (rows.Length == 0)
                    problems.Add($"{name}: no data rows");
                foreach (var row in rows)
                {
                    if (row is not InlineDataAttribute inline)
                        problems.Add($"{name}: {row.GetType().Name} rows are not supported; use InlineData");
                    else if (inline.Data.Length == 0 || inline.Data[0] is not int port || !SmoServerPorts.Contains(port))
                        problems.Add($"{name}: InlineData must start with one of {string.Join(", ", SmoServerPorts)}");
                }
            }
        }
        Assert.Empty(problems);
    }
}

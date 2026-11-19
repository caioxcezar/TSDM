using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerIconTests
{
    [AvaloniaFact]
    public void OE003_EverySpecifiedKeyResolvesToBundledVectorArtwork()
    {
        using var reader = new StreamReader(typeof(ObjectExplorerIconTests).Assembly.GetManifestResourceStream("OE-003.md")!);
        var specified = Regex.Matches(reader.ReadToEnd(), @"^\| `([a-z.]+)` \|", RegexOptions.Multiline)
            .Select(match => match.Groups[1].Value).Append("object").Order();
        var kinds = Enum.GetValues<ObjectExplorerNodeKind>();
        Assert.Equal(specified, kinds.Select(ObjectExplorerIcons.KeyFor).Distinct().Order());

        foreach (var kind in kinds)
        {
            var uri = ObjectExplorerIconAssets.For(kind);
            using var stream = AssetLoader.Open(uri);
            var svg = XElement.Load(stream);
            Assert.Equal("0 0 16 16", (string?)svg.Attribute("viewBox"));
            Assert.Contains(svg.Descendants(svg.Name.Namespace + "path"), path => !string.IsNullOrEmpty((string?)path.Attribute("d")));
        }
    }

    [Theory]
    [InlineData(ObjectExplorerNodeKind.Folder, "folder")]
    [InlineData(ObjectExplorerNodeKind.FileTable, "table")]
    [InlineData(ObjectExplorerNodeKind.ReturnValue, "parameter.output")]
    [InlineData(ObjectExplorerNodeKind.PartitionScheme, "partition")]
    [InlineData(ObjectExplorerNodeKind.PartitionFunction, "partition")]
    [InlineData(ObjectExplorerNodeKind.AgentJob, "agent")]
    [InlineData((ObjectExplorerNodeKind)(-1), "object")]
    public void OE003_SharedNodeConceptsResolveToStableKeys(ObjectExplorerNodeKind kind, string expected) =>
        Assert.Equal(expected, ObjectExplorerIcons.KeyFor(kind));
}

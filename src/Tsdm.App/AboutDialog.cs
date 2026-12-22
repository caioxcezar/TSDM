using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class AboutDialog : Window
{
    public AboutDialog(Localizer language)
    {
        Bind(TitleProperty, LocExtension.Bind(language, "AboutTitle"));
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var components = new (string Name, string Version)[]
        {
            // F-31: Tsdm.App, Tsdm.Core, Tsdm.Data and Tsdm.Scripting share one product version.
            (language["ProductName"], ProductVersion),
            (language["AboutSqlClient"], PackageVersionOf(typeof(SqlConnection).Assembly)),
            (language["AboutDotNet"], RuntimeInformation.FrameworkDescription),
            (language["AboutOperatingSystem"], RuntimeInformation.OSDescription),
            (language["AboutKernel"], KernelRelease())
        };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,3*"),
            ColumnSpacing = 16,
            RowSpacing = 6
        };
        for (int row = 0; row <= components.Length; row++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var componentHeading = new TextBlock();
        componentHeading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AboutComponentName"));
        var versionHeading = new TextBlock();
        versionHeading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AboutVersion"));
        AddCell(componentHeading, 0, 0);
        AddCell(versionHeading, 0, 1);
        for (int index = 0; index < components.Length; index++)
        {
            var (name, version) = components[index];
            AddCell(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap }, index + 1, 0);
            AddCell(new TextBlock { Text = version, TextWrapping = TextWrapping.Wrap }, index + 1, 1);
        }

        var product = new TextBlock { FontWeight = FontWeight.Bold };
        product.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ProductName"));
        product.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("ProductBannerFontSize"));
        var caption = new TextBlock { TextWrapping = TextWrapping.Wrap };
        caption.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AboutCopyCaption"));
        var copy = new Button { Name = "CopyInfo" };
        copy.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AboutCopyInfo"));
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(string.Join(Environment.NewLine,
                    components.Select(component => $"{component.Name}\t{component.Version}")));
            }
        };

        // S-40: the product license, with the full text from the copy embedded in the app.
        var license = new TextBlock { Name = "AboutLicense", TextWrapping = TextWrapping.Wrap };
        license.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AboutLicense"));
        var viewLicense = new Button { Name = "ViewLicense" };
        viewLicense.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AboutViewLicense"));
        viewLicense.Click += async (_, _) => await new LicenseWindow(language).ShowDialog(this);

        var ok = new Button { Name = "AboutOk", IsDefault = true, IsCancel = true };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ErrorOk"));
        ok.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(20),
            Spacing = 12,
            Children =
            {
                product,
                new TextBlock { Text = components[0].Version },
                grid,
                caption,
                license,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { viewLicense, copy, ok }
                }
            }
        };

        void AddCell(TextBlock cell, int row, int column)
        {
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
    }

    private static string KernelRelease()
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var release = File.ReadAllText("/proc/sys/kernel/osrelease").Trim();
                if (release.Length > 0)
                    return release;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The proc filesystem may be unavailable in a restricted environment.
            }
        }

        return Environment.OSVersion.Version.ToString();
    }

    /// <summary>The TSDM release version (from the vX.Y.Z tag), without the commit after '+'.</summary>
    internal static string ProductVersion => PackageVersionOf(typeof(AboutDialog).Assembly);

    private static string PackageVersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? VersionOf(assembly);

    private static string VersionOf(Assembly assembly) =>
        assembly.GetName().Version?.ToString(3) ?? "";
}

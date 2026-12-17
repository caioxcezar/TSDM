using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

internal static class ObjectPermissionsUiChecks
{
    internal static ObjectPermissionSnapshot Sample(ObjectPermissionKind kind)
    {
        var target = kind switch
        {
            ObjectPermissionKind.Server => new ObjectPermissionTarget(kind),
            ObjectPermissionKind.Database => new ObjectPermissionTarget(kind, "Sales"),
            _ => new ObjectPermissionTarget(kind, "Sales", "dbo", "Customers")
        };
        var server = kind == ObjectPermissionKind.Server;
        var permission = kind switch
        {
            ObjectPermissionKind.Server => "VIEW SERVER STATE",
            ObjectPermissionKind.Database => "VIEW DEFINITION",
            _ => "SELECT"
        };
        return new(target,
            [new(1, server ? "analyst_login" : "analyst", server ? "SQL_LOGIN" : "SQL_USER"),
                new(2, server ? "reporting_logins" : "reporting", server ? "SERVER_ROLE" : "DATABASE_ROLE")],
            [permission, "CONTROL"],
            kind == ObjectPermissionKind.Table ? ["CustomerId", "Name"] : [],
            [new(1, new LoginPermission(permission, "dbo", LoginPermissionState.Grant))]);
    }

    internal static async Task SelectAsync(Window dialog, int page)
    {
        dialog.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "TaskPages").SelectedIndex = page;
        for (var index = 0; index < 6; index++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
        dialog.UpdateLayout();
    }

    internal static void Capture(Window dialog, string scope, bool dark)
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D40_DIR");
        if (string.IsNullOrWhiteSpace(output))
            return;

        Directory.CreateDirectory(output);
        dialog.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(dialog);
        bitmap.Save(Path.Combine(output, $"D-40-{scope}-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
    }

    internal static void VerifyExplicit(Window dialog, string permission)
    {
        var principals = dialog.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "ObjectPermissionPrincipals");
        Assert.Equal(2, principals.Items.Count);
        var rows = dialog.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "ObjectExplicitPermissions");
        Assert.Contains(rows.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == permission);
        Assert.Contains(rows.GetVisualDescendants().OfType<CheckBox>(), box => box.Name == "ObjectPermissionGrant" && box.IsChecked == true);
    }
}

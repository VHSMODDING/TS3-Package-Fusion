using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace TS3PackageFusion;

public sealed class AboutDialog : Window
{
    private AboutDialog()
    {
        Title = L.T("À propos", "About");
        Width = 500;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        RequestedThemeVariant = ThemeVariant.Light;
        Background = Brush.Parse("#D8ECFF");

        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 14 };
        panel.Children.Add(new TextBlock
        {
            Text = "TS3 Package Fusion",
            FontSize = 21,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#173A76")
        });
        var version = typeof(AboutDialog).Assembly.GetName().Version;
        panel.Children.Add(new TextBlock
        {
            Text = $"Version {version?.Major ?? 0}.{version?.Minor ?? 0}.{Math.Max(version?.Build ?? 0, 0)}",
            Foreground = Brush.Parse("#365B8F")
        });
        panel.Children.Add(new TextBlock
        {
            Text = L.T("TS3 Package Fusion est un petit outil pour fusionner vos mods et contenus personnalisés au format .package pour Les Sims 3.",
                       "TS3 Package Fusion is a small tool for merging your The Sims 3 mods and custom content in .package format."),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#173A76")
        });
        panel.Children.Add(new TextBlock
        {
            Text = L.T("Je vous conseille de conserver un dossier contenant tous vos mods au format .package. Cela facilite leur suppression et leur mise à jour : vous pourrez ensuite refaire la fusion à chaque changement.",
                       "I recommend keeping a folder containing all your original mods in .package format. This makes it easier to remove or update them, then merge them again whenever you make a change."),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#173A76")
        });
        var error = new TextBlock { Foreground = Brush.Parse("#735500"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var support = new Button
        {
            Content = L.T("Me soutenir", "Support me"), Padding = new Thickness(14, 8),
            Background = Brush.Parse("#78D9A3"), Foreground = Brush.Parse("#113D2A")
        };
        support.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("https://ko-fi.com/vhsmodding") { UseShellExecute = true }); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                error.Text = L.T("Impossible d’ouvrir Ko-fi dans le navigateur.", "Could not open Ko-fi in the browser.");
                error.IsVisible = true;
            }
        };
        buttons.Children.Add(support);
        var close = new Button
        {
            Content = L.T("Fermer", "Close"), Padding = new Thickness(14, 8),
            Background = Brush.Parse("#A8D1FF"), Foreground = Brush.Parse("#173A76")
        };
        close.Click += (_, _) => Close();
        buttons.Children.Add(close);
        panel.Children.Add(buttons);
        Content = panel;
    }

    public static Task ShowAboutAsync(Window owner) => new AboutDialog().ShowDialog(owner);
}

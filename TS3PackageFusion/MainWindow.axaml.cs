using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TS3PackageFusion;

public partial class MainWindow : Window
{
    private readonly List<PackageDocument> _packages = [];
    private readonly Dictionary<int, bool> _lastConflictChoices = [];
    private List<InitialConflict> _initialConflicts = [];
    private List<PackageUpdate> _updates = [];
    // paires déjà soumises à l'utilisateur : le dialogue ne se rouvre pas tout seul pour les mêmes
    private readonly HashSet<string> _answeredUpdates = [];

    // Dossier temporaire (propre à cette session) pour les packages extraits des Sims3Pack.
    // Il est supprimé à la fermeture : l'application ne crée rien dans Documents.
    private static readonly string ExtractionRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TS3PackageFusion", Guid.NewGuid().ToString("N"));

    public MainWindow()
    {
        InitializeComponent();
        Title = L.T("TS3 Package Fusion - Gestionnaire de packages", "TS3 Package Fusion - Package Manager");
        Localized1.Content = L.T("Ajouter des packages", "Add packages");
        Localized2.Content = L.T("Importer des Sims3Pack", "Import Sims3Packs");
        Localized3.Text = L.T("PACKAGES À FUSIONNER", "PACKAGES TO MERGE");
        Localized4.Text = L.T("Choisis les fichiers à fusionner", "Choose files to merge");
        MergeProgressText.Text = L.T("Fusion en préparation...", "Preparing merge...");
        Localized6.Content = L.T("Retirer la sélection", "Remove selected");
        Localized7.Text = L.T("1. Glisse ou ajoute tes packages et tes Sims3Pack", "1. Drop or add packages and Sims3Packs");
        Localized8.Text = L.T("2. Vérifie les conflits", "2. Review conflicts");
        Localized9.Text = L.T("3. Lance la fusion", "3. Start the merge");
        Localized10.Content = L.T("Fusionner et enregistrer", "Merge and save");
        Localized11.Text = L.T("Les fichiers originaux ne sont jamais modifiés.", "Original files are never modified.");
        Localized12.Text = L.T("Dépose tes fichiers ici", "Drop your files here");
        Localized13.Text = L.T(".package, .sims3pack ou dossiers", ".package, .sims3pack or folders");
        ViewMode.ItemsSource = new[] { L.T("Grandes icônes", "Large icons"), L.T("Petites icônes", "Small icons"), L.T("Liste", "List") };
        ViewMode.SelectedIndex = 0;
        CategoryFilter.ItemsSource = new[] { L.T("Toutes les catégories", "All categories") }.Concat(Enum.GetValues<PackageCategory>().Select(PackageDocument.CategoryLabel)).ToArray();
        CategoryFilter.SelectedIndex = 0;
        FilterHint.Text = L.T("Le filtre ne change pas les packages à fusionner.", "The filter does not change which packages are merged.");
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => DropOverlay.IsVisible = false);
        AddHandler(DragDrop.DropEvent, OnDrop);
        ToolTip.SetTip(CheckAppUpdateButton, L.T("Vérifier les mises à jour de l’application", "Check for app updates"));
        ToolTip.SetTip(AboutButton, L.T("À propos", "About"));
        Opened += async (_, _) => await CheckAppUpdateAsync(false);
        Closed += (_, _) => CleanupExtractedPackages();
    }

    private async void ShowAbout(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await AboutDialog.ShowAboutAsync(this);

    private async void CheckAppUpdate(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await CheckAppUpdateAsync(true);

    private async Task CheckAppUpdateAsync(bool manual)
    {
        if (!CheckAppUpdateButton.IsEnabled) return;
        CheckAppUpdateButton.IsEnabled = false;
        ToolTip.SetTip(CheckAppUpdateButton, L.T("Vérification en cours…", "Checking for updates…"));
        try
        {
            var version = await AppUpdateChecker.CheckAsync();
            AppUpdateLink.IsVisible = version is not null;
            if (version is not null)
            {
                AppUpdateLink.Content = L.T($"Version {version} disponible", $"Version {version} available");
                ToolTip.SetTip(CheckAppUpdateButton, L.T("Une mise à jour est disponible", "An update is available"));
            }
            else ToolTip.SetTip(CheckAppUpdateButton, L.T("Application à jour", "App is up to date"));
            if (manual) Status.Text = version is null ? L.T("L’application est à jour.", "The app is up to date.") : L.T($"Version {version} disponible.", $"Version {version} available.");
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or IOException)
        {
            ToolTip.SetTip(CheckAppUpdateButton, L.T("Vérification impossible", "Could not check for updates"));
            if (manual) Status.Text = L.T("Vérification des mises à jour impossible.", "Could not check for updates.");
        }
        finally { CheckAppUpdateButton.IsEnabled = true; }
    }

    private void OpenAppUpdate(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppUpdateChecker.ReleasesUrl) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Status.Text = L.T("Impossible d’ouvrir la page des versions.", "Could not open the releases page."); }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var accepted = e.DataTransfer.Contains(DataFormat.File);
        e.DragEffects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.IsVisible = accepted;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;
        e.Handled = true;
        var paths = e.DataTransfer.TryGetFiles()?.Select(item => item.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
        await AddPathsAsync(paths);
    }

    /// <summary>Ajoute des fichiers .package, .sims3pack ou des dossiers (parcourus récursivement).</summary>
    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                try { files.AddRange(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Where(IsSupportedFile).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)); }
                catch (Exception ex) { Status.Text = L.T($"Lecture du dossier impossible : {ex.Message}", $"Could not read folder: {ex.Message}"); }
            }
            else if (File.Exists(path) && IsSupportedFile(path)) files.Add(path);
        }
        if (files.Count == 0) { Status.Text = L.T("Aucun fichier .package ou .sims3pack trouvé.", "No .package or .sims3pack files found."); return; }

        var before = _packages.Count;
        foreach (var file in files)
        {
            if (file.EndsWith(".sims3pack", StringComparison.OrdinalIgnoreCase)) await ImportSims3Pack(file);
            else await AddPackage(file);
        }
        Refresh();
        await UpdateInitialConflictsAsync();
        await RefreshUpdatesAsync(offerToRemove: true);
        Status.Text = L.T($"{_packages.Count - before} package(s) ajouté(s). Total : {_packages.Count} package(s), {_packages.Sum(p => p.Entries.Count):N0} ressources", $"{_packages.Count - before} package(s) added. Total: {_packages.Count} package(s), {_packages.Sum(p => p.Entries.Count):N0} resources");
    }

    private static bool IsSupportedFile(string path) =>
        path.EndsWith(".package", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sims3pack", StringComparison.OrdinalIgnoreCase);

    private async Task<int> ImportSims3Pack(string path)
    {
        var imported = 0;
        try
        {
            Status.Text = L.T($"Extraction de {System.IO.Path.GetFileName(path)}…", $"Extracting {System.IO.Path.GetFileName(path)}…");
            var packages = await Task.Run(() => Sims3PackExtractor.ExtractPackages(path, ExtractionRoot));
            foreach (var package in packages) { await AddPackage(package); imported++; }
        }
        catch (Exception ex) { Status.Text = L.T($"Import Sims3Pack impossible : {ex.Message}", $"Could not import Sims3Pack: {ex.Message}"); }
        return imported;
    }

    private static void CleanupExtractedPackages()
    {
        try { if (Directory.Exists(ExtractionRoot)) Directory.Delete(ExtractionRoot, recursive: true); }
        catch { /* best effort : le système nettoiera le dossier temporaire */ }
    }

    private async void AddPackages(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Packages Sims 3") { Patterns = ["*.package"] }]
        });
        foreach (var file in files) await AddPackage(file.TryGetLocalPath());
        Refresh();
        await UpdateInitialConflictsAsync();
        await RefreshUpdatesAsync(offerToRemove: true);
    }

    private async Task AddPackage(string? path)
    {
        if (path is null || _packages.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            Status.Text = L.T($"Lecture de {System.IO.Path.GetFileName(path)}…", $"Reading {System.IO.Path.GetFileName(path)}…");
            var package = await Task.Run(() => { var result = PackageDocument.Read(path); PackagePreview.Inspect(result); return result; });
            if (package.PreviewData is { } preview)
            {
                try { package.Preview = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(preview)); }
                catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException) { }
                package.PreviewData = null;
            }
            _packages.Add(package);
            _lastConflictChoices.Clear();
        }
        catch (Exception ex) { Status.Text = L.T($"Impossible d’ouvrir {System.IO.Path.GetFileName(path)} : {ex.Message}", $"Could not open {System.IO.Path.GetFileName(path)}: {ex.Message}"); }
    }

    private async void ImportSims3Packs(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Sims3Pack") { Patterns = ["*.sims3pack"] }]
        });
        var imported = 0;
        foreach (var file in files)
        {
            var path = file.TryGetLocalPath();
            if (path is not null) imported += await ImportSims3Pack(path);
        }
        Refresh();
        await UpdateInitialConflictsAsync();
        await RefreshUpdatesAsync(offerToRemove: true);
        if (imported > 0) Status.Text = L.T($"{imported} package(s) extrait(s) et ajouté(s).", $"{imported} package(s) extracted and added.");
    }

    private async void RemoveSelected(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (PackageList.SelectedItem is PackageDocument package)
        {
            _packages.Remove(package);
            package.Preview?.Dispose();
            _lastConflictChoices.Clear();
        }
        Refresh();
        await UpdateInitialConflictsAsync();
        await RefreshUpdatesAsync(offerToRemove: false);
    }

    private async void MergePackages(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_packages.Count == 0) { Status.Text = L.T("Ajoutez au moins un package.", "Add at least one package."); return; }
        var choices = new Dictionary<int, ConflictAction>();
        var winners = new Dictionary<ResourceKey, (int Source, PackageEntry Entry)>();
        var id = 0;
        var ignoreAllFollowing = false;
        for (var source = 0; source < _packages.Count; source++)
        foreach (var entry in _packages[source].Entries)
        {
            var key = entry.Key;
            if (!winners.TryGetValue(key, out var previous)) { winners[key] = (source, entry); continue; }
            if (Dbpf.ResourcesEquivalent(_packages[previous.Source], previous.Entry, _packages[source], entry)) continue;
            ConflictDecision? decision = _lastConflictChoices.TryGetValue(id, out var saved)
                ? new ConflictDecision(saved ? ConflictAction.KeepNew : ConflictAction.KeepExisting, false)
                : ignoreAllFollowing
                    ? new ConflictDecision(ConflictAction.KeepExisting, false)
                    : await ConflictDialog.Show(this, _packages[previous.Source].Name, _packages[source].Name, key, id + 1);
            if (decision is null) { Status.Text = L.T("Fusion annulée.", "Merge cancelled."); return; }
            choices[id++] = decision.Action;
            if (decision.Action == ConflictAction.KeepNew) winners[key] = (source, entry);
            if (decision.IgnoreAllFollowing) ignoreAllFollowing = true;
        }
        var target = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "Merged.package",
            FileTypeChoices = [new FilePickerFileType("Package Sims 3") { Patterns = ["*.package"] }]
        });
        var output = target?.TryGetLocalPath();
        if (output is null) return;
        try
        {
            var split = await Task.Run(() => Dbpf.RequiresSplit(_packages, choices));
            if (split && !await SplitDialog.Ask(this)) { Status.Text = L.T("Fusion annulée.", "Merge cancelled."); return; }
            MergeProgressArea.IsVisible = true;
            MergeProgressBar.Value = 0;
            MergeProgressPercent.Text = "0 %";
            MergeProgressText.Text = L.T("Fusion en préparation...", "Preparing merge...");
            var progress = new Progress<MergeProgress>(UpdateMergeProgress);
            Status.Text = L.T("Fusion et vérification en cours...", "Merging and checking...");
            var result = await Task.Run(() => split
                ? Dbpf.MergeSplitAtomically(_packages, output, choices, progress)
                : Dbpf.MergeAtomically(_packages, output, choices, progress));
            _lastConflictChoices.Clear();
            foreach (var pair in choices) _lastConflictChoices[pair.Key] = pair.Value == ConflictAction.KeepNew;
            Status.Text = L.T($"Terminé : {result.Resources:N0} ressources, {result.Conflicts:N0} conflit(s), {result.Files} fichier(s).", $"Done: {result.Resources:N0} resources, {result.Conflicts:N0} conflict(s), {result.Files} file(s).");
            MergeProgressBar.Value = 100;
            MergeProgressPercent.Text = "100 %";
            MergeProgressText.Text = L.T("Fusion terminée.", "Merge complete.");
        }
        catch (Exception ex)
        {
            Status.Text = L.T($"Fusion impossible : {ex.Message}", $"Merge failed: {ex.Message}");
            MergeProgressArea.IsVisible = false;
        }
    }

    private void Refresh()
    {
        PackageList.ItemsSource = null;
        var selected = CategoryFilter.SelectedIndex;
        PackageList.ItemsSource = selected <= 0 ? _packages.ToArray() : _packages.Where(p => p.Categories.Contains((PackageCategory)(selected - 1))).ToArray();
        Status.Text = L.T($"{_packages.Count} package(s), {_packages.Sum(p => p.Entries.Count):N0} ressources", $"{_packages.Count} package(s), {_packages.Sum(p => p.Entries.Count):N0} resources");
    }

    private void ViewModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (PackageList is null || ViewMode is null) return;
        var mode = ViewMode.SelectedIndex;
        PackageList.ItemsPanel = (Avalonia.Controls.ITemplate<Panel?>)Resources[mode == 2 ? "ListPanel" : "GridPanel"]!;
        PackageList.ItemTemplate = (Avalonia.Controls.Templates.IDataTemplate)Resources[mode switch { 1 => "SmallItems", 2 => "ListItems", _ => "LargeItems" }]!;
    }

    private void FilterChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (PackageList is not null) Refresh();
    }

    private async Task UpdateInitialConflictsAsync()
    {
        var snapshot = _packages.ToArray();
        _initialConflicts = await Task.Run(() => FindInitialConflicts(snapshot));
        ConflictNotice.IsVisible = _initialConflicts.Count > 0;
        ConflictNoticeText.Text = L.T($"⚠ {_initialConflicts.Count:N0} conflit(s) potentiel(s) détecté(s). Cliquer pour afficher les packages concernés.", $"⚠ {_initialConflicts.Count:N0} potential conflict(s) detected. Click to view the packages.");
    }

    private static List<InitialConflict> FindInitialConflicts(IReadOnlyList<PackageDocument> packages)
    {
        var resources = new Dictionary<ResourceKey, List<(PackageDocument Document, PackageEntry Entry)>>();
        foreach (var package in packages)
        foreach (var entry in package.Entries)
        {
            if (!resources.TryGetValue(entry.Key, out var occurrences)) resources[entry.Key] = occurrences = [];
            occurrences.Add((package, entry));
        }
        return resources.Where(pair => pair.Value.Select(item => item.Document.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Where(pair => pair.Value.Skip(1).Any(item => !Dbpf.ResourcesEquivalent(pair.Value[0].Document, pair.Value[0].Entry, item.Document, item.Entry)))
            .Select(pair => new InitialConflict(pair.Key, pair.Value.Select(item => item.Document.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()))
            .OrderBy(conflict => conflict.Key.Type).ThenBy(conflict => conflict.Key.Group).ThenBy(conflict => conflict.Key.High).ThenBy(conflict => conflict.Key.Low)
            .ToList();
    }

    /// <summary>Cherche les packages qui semblent être d'anciennes versions, les signale, et propose de les retirer.</summary>
    private async Task RefreshUpdatesAsync(bool offerToRemove)
    {
        var snapshot = _packages.ToArray();
        _updates = await Task.Run(() => UpdateDetector.Find(snapshot));
        foreach (var package in _packages) package.Note = null;
        foreach (var update in _updates) update.Older.Note = L.T($"ancienne version de {update.Newer.Name}", $"older version of {update.Newer.Name}");
        Refresh();

        UpdateNotice.IsVisible = _updates.Count > 0;
        if (_updates.Count > 0)
        {
            UpdateNoticeText.Text = _updates.Count == 1
                ? L.T("🔄 1 package ressemble à une version plus ancienne d’un autre. Cliquer pour choisir.", "🔄 1 package appears to be an older version of another. Click to choose.")
                : L.T($"🔄 {_updates.Count:N0} packages semblent être d’anciennes versions. Cliquer pour vérifier.", $"🔄 {_updates.Count:N0} packages may be older versions. Click to review.");
        }

        var fresh = _updates.Where(update => !_answeredUpdates.Contains(Pair(update))).ToList();
        if (offerToRemove && fresh.Count > 0) await AskAboutUpdatesAsync();
    }

    private static string Pair(PackageUpdate update) => $"{update.Older.Path}\u0000{update.Newer.Path}";

    private async Task AskAboutUpdatesAsync()
    {
        if (_updates.Count == 0) return;
        var shown = _updates;
        var toRemove = await UpdatesDialog.Show(this, shown,
            _ => false);
        foreach (var update in shown) _answeredUpdates.Add(Pair(update));
        if (toRemove.Count == 0)
        {
            Status.Text = L.T($"{shown.Count} mise(s) à jour signalée(s), aucun package retiré.", $"{shown.Count} update(s) found; no packages removed.");
            return;
        }
        foreach (var update in toRemove) { _packages.Remove(update.Older); update.Older.Preview?.Dispose(); }
        _lastConflictChoices.Clear();
        Refresh();
        await UpdateInitialConflictsAsync();
        await RefreshUpdatesAsync(offerToRemove: false);
        Status.Text = L.T($"{toRemove.Count} ancienne(s) version(s) retirée(s). Total : {_packages.Count} package(s), {_packages.Sum(p => p.Entries.Count):N0} ressources", $"{toRemove.Count} older version(s) removed. Total: {_packages.Count} package(s), {_packages.Sum(p => p.Entries.Count):N0} resources");
    }

    private async void ShowUpdates(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await AskAboutUpdatesAsync();

    private async void ShowInitialConflicts(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_initialConflicts.Count > 0) await InitialConflictsDialog.Show(this, _initialConflicts);
    }

    private void UpdateMergeProgress(MergeProgress progress)
    {
        var percent = progress.TotalBytes == 0 ? 100 : (int)Math.Min(100, progress.CopiedBytes * 100 / progress.TotalBytes);
        MergeProgressBar.Value = percent;
        MergeProgressPercent.Text = $"{percent} %";
        MergeProgressText.Text = progress.TotalFiles > 1
            ? L.T($"Création du fichier {progress.CurrentFile} sur {progress.TotalFiles} : {FormatBytes(progress.CopiedBytes)} sur {FormatBytes(progress.TotalBytes)}", $"Creating file {progress.CurrentFile} of {progress.TotalFiles}: {FormatBytes(progress.CopiedBytes)} of {FormatBytes(progress.TotalBytes)}")
            : L.T($"Fusion : {FormatBytes(progress.CopiedBytes)} sur {FormatBytes(progress.TotalBytes)}", $"Merging: {FormatBytes(progress.CopiedBytes)} of {FormatBytes(progress.TotalBytes)}");
    }

    private static string FormatBytes(ulong value)
    {
        string[] units = L.IsFrench ? ["octets", "Ko", "Mo", "Go"] : ["bytes", "KB", "MB", "GB"];
        var amount = (double)value;
        var unit = 0;
        while (amount >= 1024 && unit < units.Length - 1) { amount /= 1024; unit++; }
        return unit == 0 ? $"{amount:N0} {units[unit]}" : $"{amount:N1} {units[unit]}";
    }

}

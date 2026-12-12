using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace RS2Monitor;

public sealed partial class SetupView : UserControl
{
    readonly WindowId owner;
    readonly Action<string> save;
    readonly ConsoleProbeManager manager = new();
    ProbeStatus? status;
    long inspection;
    internal bool IsApplying { get; private set; }

    internal void NotifyCloseDeferred()
    {
        OperationText.Text = "Console Probe setup is in progress. Wait for it to finish before closing the window.";
        OperationText.StartBringIntoView();
    }

    internal SetupView(WindowId owner, string? current, string message, Action<string> save)
    {
        this.owner = owner;
        this.save = save;
        InitializeComponent();
        FolderBox.Text = current ?? "";
        StatusText.Text = message;
        FolderBox.TextChanged += (_, _) => { OperationText.Text = ""; StatusText.Text = ""; RefreshProbe(); };
        Unloaded += (_, _) => ++inspection;
        RefreshProbe();
    }

    void RefreshClicked(object sender, RoutedEventArgs args) => RefreshProbe();

    async void RefreshProbe()
    {
        long request = ++inspection;
        var path = FolderBox.Text;
        status = null;
        GameText.Text = path.Trim().Length == 0 ? "" : "Checking game files…";
        InstallButton.IsEnabled = UpdateButton.IsEnabled = UninstallButton.IsEnabled = false;
        LoaderText.Text = path.Trim().Length == 0 ? "Select the game folder." : "Checking installation…";
        ProbeTextBlock.Text = "State unknown";
        LogText.Text = "Settings, log presence and active output unverified.";
        if (path.Trim().Length == 0) return;
        await Task.Delay(180);
        if (request != inspection) return;
        var result = await Task.Run(() => manager.Inspect(path));
        if (request != inspection) return;
        status = result;
        GameText.Text = result.GameFound ? "Game executable and Paks folder found." : "Game files unconfirmed.";
        LoaderText.Text = result.Environment is { } env ? $"{env.Layout}\n{env.Loader}" : "Installation unconfirmed.";
        ProbeTextBlock.Text = result.Detail;
        if (result.Environment is { } layout) LogText.Text = layout.LogStatus;
        InstallButton.IsEnabled = result.Allows(ProbeAction.Install);
        UpdateButton.IsEnabled = result.Allows(ProbeAction.Update);
        UninstallButton.IsEnabled = result.Allows(ProbeAction.Uninstall);
    }

    async void ManageClicked(object sender, RoutedEventArgs args)
    {
        if (!IsEnabled || sender is not Button button) return;
        ProbeAction action;
        if (ReferenceEquals(button, InstallButton)) action = ProbeAction.Install;
        else if (ReferenceEquals(button, UpdateButton)) action = ProbeAction.Update;
        else if (ReferenceEquals(button, UninstallButton)) action = ProbeAction.Uninstall;
        else return;
        if (status is not { Environment: { } env } confirmed || !confirmed.Allows(action)) return;
        IsEnabled = false;
        try
        {
            var description = action == ProbeAction.Uninstall
                ? "Remove the recognized scripts and the RS2ConsoleProbe entry from mods.txt."
                : "Copy missing or updated scripts and enable RS2ConsoleProbe in mods.txt.";
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = $"{action} Console Probe?",
                Content = $"{description}\n\n{env.Scripts}\n{string.Join("\n", ConsoleProbeManager.Names)}\n\n{env.Order}\n\nBackup folder\n{env.Backups}",
                PrimaryButtonText = action.ToString(), CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || status != confirmed) return;
            IsApplying = true;
            OperationText.Text = $"{action} in progress…";
            var backup = await Task.Run(() => manager.Apply(confirmed, action));
            OperationText.Text = $"{action} complete. Backup: {backup}";
        }
        catch (Exception e) { OperationText.Text = e.Message; }
        finally
        {
            IsApplying = false;
            IsEnabled = true;
            RefreshProbe();
        }
    }

    async void BrowseClicked(object sender, RoutedEventArgs args)
    {
        var button = (Button)sender;
        button.IsEnabled = false;
        try
        {
            var picker = new FolderPicker(owner) { Title = "Select the game installation folder" };
            if (Directory.Exists(FolderBox.Text)) picker.SuggestedFolder = Path.GetFullPath(FolderBox.Text);
            var selection = await picker.PickSingleFolderAsync();
            if (selection is not null) FolderBox.Text = selection.Path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { StatusText.Text = "Could not open the folder picker. Enter the game folder path."; }
        finally { button.IsEnabled = true; }
    }

    void FolderKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Enter) return;
        args.Handled = true;
        SaveFolder();
    }

    void SaveClicked(object sender, RoutedEventArgs args) => SaveFolder();

    void SaveFolder()
    {
        if (!Configuration.Validate(FolderBox.Text, out var root, out var error))
        {
            StatusText.Text = error;
            return;
        }
        try { save(root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { StatusText.Text = "Cannot save config.json. Place the monitor in a folder you can write to."; }
    }
}

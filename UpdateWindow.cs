using Microsoft.Win32;
using System.Diagnostics;

partial class Studio
{
    void ShowUpdates()
    {
        if (busy) return;
        if (updates != null) { InstalledUpdates(); return; }
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = new Window
        {
            Owner = this,
            Title = L("Обновления", "Updates") + "  ·  Contour CAD",
            Width = 540,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paper,
            Content = panel,
            FontFamily = FontFamily,
            FontSize = 13
        };
        StyleWindow(dialog);
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(header); header.Children.Add(Mark(36));
        var heading = Label(header, "Contour CAD   " + Release.Installed, true);
        heading.FontSize = 21; heading.Margin = new Thickness(10, 3, 0, 3);
        var info = Label(panel, ""); info.MinHeight = 62; info.MaxHeight = 135; info.TextWrapping = TextWrapping.Wrap;
        var progress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 5, Margin = new Thickness(6, 4, 6, 16) };
        panel.Children.Add(progress);
        var actions = new WrapPanel(); panel.Children.Add(actions);
        using var cancel = new CancellationTokenSource();
        Release available = null;
        string exe = null;
        bool running = false, closing = false;
        Button main = null, close = null;
        main = Btn(actions, "", Act, true);
        Btn(actions, L("Издания в GitHub", "GitHub releases"), () => Process.Start(new ProcessStartInfo(Release.Page) { UseShellExecute = true }));
        close = Btn(actions, L("Затвори", "Close"), () => dialog.Close());
        dialog.Closing += (_, e) => { if (running) { e.Cancel = true; closing = true; cancel.Cancel(); } };
        async void Act()
        {
            if (running) return;
            try
            {
                if (exe != null)
                {
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
                    dialog.Close(); return;
                }
                string parent = null;
                if (available != null)
                {
                    var pick = new OpenFolderDialog { Title = L("Изберете къде да се създаде ", "Choose where to create ") + available.Folder };
                    if (pick.ShowDialog(dialog) != true) return;
                    parent = pick.FolderName;
                }
                running = true; main.IsEnabled = false; progress.Value = 0;
                close.Content = L("Отказ", "Cancel");
                main.Content = L("Изчакайте…", "Please wait…");
                if (available == null)
                {
                    info.Text = L("Проверка за нова версия в GitHub…", "Checking GitHub for updates…");
                    progress.IsIndeterminate = true;
                    var release = await Release.Latest(cancel.Token);
                    if (release.Version <= Release.Installed)
                    {
                        info.Text = L("Използвате актуална версия. Последно издание в GitHub", "You are up to date. Latest release on GitHub") + "   " + release.Version;
                        main.Content = L("Провери пак", "Check again"); progress.Value = 100;
                    }
                    else
                    {
                        available = release;
                        info.Text = L("Налична версия ", "Available version ") + release.Version + $"   ·   {release.Bytes / 1048576d:0.0} MB\n" +
                            L("Изберете папка за новата версия. Текущата версия и отвореният проект ще се запазят.", "Choose a folder for the new version. Your current version and open project will stay in place.");
                        main.Content = L("Изтегли и инсталирай", "Download and install");
                    }
                }
                else
                {
                    info.Text = L("Изтегляне от GitHub…", "Downloading from GitHub…");
                    var meter = new Progress<int>(p =>
                    {
                        if (!running) return;
                        progress.Value = p;
                        info.Text = p < 90 ? L("Изтегляне", "Downloading") + $"   {p * 100 / 90}%" : L("Проверка на SHA-256 и разопаковане…", "Verifying SHA-256 and extracting…");
                    });
                    var release = available;
                    exe = await Task.Run(() => release.Install(parent, meter, cancel.Token));
                    progress.Value = 100;
                    info.Text = L("Версията е инсталирана. Можете да я отворите в нов прозорец.", "Installed. You can open the new version in a separate window.") + "\n" + exe;
                    main.Content = L("Стартирай ", "Start ") + release.Version;
                }
            }
            catch (Exception e)
            {
                info.Text = (e is OperationCanceledException ? L("Времето за връзка изтече.", "Connection timed out.") :
                    L("Обновяването не завърши. Проверете връзката или отворете GitHub.", "Update failed. Check your connection or open GitHub.") + "\n" + e.Message);
                main.Content = L("Опитай пак", "Retry");
            }
            finally
            {
                running = false; main.IsEnabled = true; progress.IsIndeterminate = false; close.Content = L("Затвори", "Close");
                if (closing) dialog.Close();
            }
        }
        dialog.Loaded += (_, _) => Act();
        dialog.ShowDialog();
    }
}

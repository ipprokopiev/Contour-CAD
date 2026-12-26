using System.Diagnostics;
partial class Studio
{
    AutomaticUpdates updates;
    Button updateButton;

    void StartUpdates()
    {
        updates.Changed += UpdateBadge;
        updates.CleanInstalledPackages();
        if (updates.Enabled) _ = updates.Check();
    }
    void UpdateBadge()
    {
        if (updates == null || updateButton == null) return;
        bool ready = updates.State == UpdateState.Ready;
        updateButton.Content = ready ? L("✓ При изход", "✓ On exit") : L("↓  Обновления", "↓  Updates");
        updateButton.Foreground = ready ? AccentInk : Ink;
        updateButton.ToolTip = ready ? L("Обновяване при изход до ", "Update on exit to ") + updates.Candidate.Version :
            L("Провери за нова версия в GitHub", "Check GitHub for a new version");
    }
    void InstalledUpdates()
    {
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = new Window
        {
            Owner = this,
            Title = L("Обновления", "Updates") + " · Contour CAD",
            Width = 530,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            Background = Paper,
            Content = panel,
            FontSize = 14
        };
        StyleWindow(dialog);
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(header); header.Children.Add(Mark(36));
        Label(header, "Contour CAD   " + Release.Installed, true).FontSize = 20;
        var auto = new CheckBox
        {
            Content = L("Автоматично обновяване", "Automatic updates"),
            IsChecked = updates.Enabled,
            Margin = new Thickness(10, 24, 0, 0),
            FontWeight = FontWeights.SemiBold
        };
        panel.Children.Add(auto);
        Label(panel, L("При стартиране програмата проверява GitHub и изтегля новата версия. Инсталира я, след като затворите всички прозорци на Contour CAD.",
            "On startup, Contour checks GitHub and downloads new releases. Installation starts after you close all Contour CAD windows.")).Foreground = Muted;
        var info = Label(panel, "", true); info.MinHeight = 48;
        var bar = new ProgressBar { Height = 5, Maximum = 100, Margin = new Thickness(10, 4, 10, 16) }; panel.Children.Add(bar);
        var row = new WrapPanel(); panel.Children.Add(row);
        var action = Btn(row, "", () =>
        {
            if (updates.Busy) updates.Stop();
            else _ = updates.Check(updates.State == UpdateState.Available);
        }, true);
        Btn(row, "GitHub", () => Process.Start(new ProcessStartInfo(Release.Page) { UseShellExecute = true }));
        Btn(row, L("Затвори", "Close"), dialog.Close);
        void Draw()
        {
            var state = updates.State;
            string version = updates.Candidate?.Version.ToString();
            bar.IsIndeterminate = state == UpdateState.Checking;
            bar.Value = state == UpdateState.Current ? 100 : updates.Percent;
            info.Text = state switch
            {
                UpdateState.Checking => L("Проверка за нова версия…", "Checking for updates…"),
                UpdateState.Current => L("Използвате актуалната версия.", "You’re up to date."),
                UpdateState.Available => L("Налична версия ", "Available version ") + version,
                UpdateState.Downloading => L("Изтегляне и проверка на ", "Downloading and verifying ") + version + " · " + updates.Percent + "%",
                UpdateState.Ready => L("Версия " + version + " е проверена и ще се инсталира при изход.", "Version " + version + " is verified and will install on exit."),
                UpdateState.Failed => L("Неуспешна връзка или непотвърден пакет. Опитайте пак или проверете изданието в GitHub.", "Connection failed or package not verified. Retry or check GitHub."),
                _ => L("Готовност за проверка.", "Ready to check.")
            };
            action.Visibility = state == UpdateState.Ready ? Visibility.Collapsed : Visibility.Visible;
            action.Content = updates.Busy ? L("Отказ", "Cancel") : state == UpdateState.Available ? L("Изтегли за инсталиране при изход", "Download for next exit") : L("Провери сега", "Check now");
            Accessible(action, action.Content.ToString());
        }
        auto.Click += (_, _) =>
        {
            try
            {
                updates.SetEnabled(auto.IsChecked == true);
                if (updates.Enabled) _ = updates.Check();
            }
            catch (Exception ex) { auto.IsChecked = updates.Enabled; info.Text = ex.Message; }
        };
        updates.Changed += Draw;
        dialog.Closed += (_, _) => updates.Changed -= Draw;
        Draw();
        if (updates.State is UpdateState.Idle or UpdateState.Failed) _ = updates.Check();
        dialog.ShowDialog();
    }
}

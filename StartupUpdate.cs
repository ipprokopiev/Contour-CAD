using System.Diagnostics;

partial class Studio
{
    internal static bool MayStart(Version local, Version published) => published != null && local >= published;

    internal static bool Offline(Exception error) =>
        error is OperationCanceledException or System.Net.Sockets.SocketException ||
        error is System.Net.Http.HttpRequestException { StatusCode: null };

    internal bool CheckBeforeStart(bool installed)
    {
        var panel=new StackPanel { Margin=new Thickness(24) };
        var dialog=new Window {
            Title="Contour CAD · "+L("Проверка за обновления","Update check"),
            Content=panel, Width=490, SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen, ResizeMode=ResizeMode.NoResize,
            FontFamily=FontFamily, FontSize=14, Background=Paper
        };
        StyleWindow(dialog);
        var header=new StackPanel { Orientation=Orientation.Horizontal };
        panel.Children.Add(header); header.Children.Add(Mark(36));
        Label(header,"Contour CAD   "+Release.Installed,true).FontSize=21;
        var info=Label(panel,"",true);
        info.TextWrapping=TextWrapping.Wrap;
        var bar=new ProgressBar { Height=5,Maximum=100,Margin=new Thickness(10,12,10,14) };
        panel.Children.Add(bar);
        var row=new WrapPanel();panel.Children.Add(row);
        using var cancel=new CancellationTokenSource();
        var token=cancel.Token;
        Release latest=null;
        Button action=null;
        action=Btn(row,L("Опитай отново","Retry"),()=>_=Check(),true);
        Btn(row,L("Изход","Exit"),dialog.Close);
        dialog.Closed+=(_,_)=>cancel.Cancel();
        async Task Check()
        {
            action.IsEnabled=false;
            bar.IsIndeterminate=true;
            bar.Value=0;
            try
            {
                if(latest==null)
                {
                    info.Text=L("Проверка за нова версия в GitHub…","Checking GitHub for updates…");
                    if(!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                    {
                        dialog.DialogResult=true;return;
                    }
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(6));
                    latest=await Release.Latest(timeout.Token,true);
                    if(token.IsCancellationRequested)return;
                    if(MayStart(Release.Installed,latest.Version)){dialog.DialogResult=true;return;}
                    if(!installed)
                    {
                        info.Text=L($"Нужна е версия {latest.Version}. Стартирайте инсталатора и след това отворете програмата от меню „Старт“.",$"Version {latest.Version} is required. Run Setup and then open the installed app from Start.");
                        action.Content=L("Изтегли и инсталирай","Download and install");
                        return;
                    }
                }
                info.Text=L($"Задължително обновяване до {latest.Version}. Изтегляне и проверка на подписа…",$"Required update to {latest.Version}. Downloading and verifying the signature…");
                var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ContourCAD","Updates");
                var progress=new Progress<int>(p=>{bar.IsIndeterminate=false;bar.Value=p;});
                var path=await Task.Run(()=>latest.StageInstaller(folder,progress,token),token);
                if(token.IsCancellationRequested)return;
                if(Mutex.TryOpenExisting(AutomaticUpdates.AppMutex,out var other))
                {
                    other.Dispose();
                    info.Text=L("Затворете другите прозорци на Contour CAD и опитайте отново.","Close other Contour CAD windows and retry.");
                    action.Content=L("Опитай отново","Retry");
                    return;
                }
                using var verified=latest.VerifiedFile(path);
                var setup=new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=folder};
                if(installed)
                    foreach(var option in new[]{"/SILENT","/NORESTART","/NOCLOSEAPPLICATIONS","/SP-","/UPDATE=1","/RELAUNCH=1",
                        "/DIR="+Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),"/LOG="+Path.Combine(folder,"install.log")})
                        setup.ArgumentList.Add(option);
                using var started=Process.Start(setup) ?? throw new IOException();
                dialog.Close();
            }
            catch(Exception ex)
            {
                if(token.IsCancellationRequested)return;
                if(latest==null && Offline(ex)){dialog.DialogResult=true;return;}
                info.Text=latest==null
                    ? L("Неуспешна проверка. Проверете връзката с GitHub и опитайте отново.","Update check failed. Check your connection to GitHub and retry.")
                    : L("Обновяването не завърши. Проверете връзката и свободното място и опитайте отново.","Update failed. Check your connection and free space, then retry.");
                latest=null;
                action.Content=L("Опитай отново","Retry");
            }
            finally { bar.IsIndeterminate=false; action.IsEnabled=true; }
        }
        dialog.ContentRendered+=async (_,_)=>await Check();
        return dialog.ShowDialog()==true;
    }
}

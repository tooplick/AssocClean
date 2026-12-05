using System;
using System.Windows;
using Wpf.Ui.Appearance;

namespace AssocClean
{
    public partial class App : Application
    {
        static readonly string CrashLog =
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AssocClean-crash.txt");

        protected override void OnStartup(StartupEventArgs e)
        {
            // 调试:记录未处理异常
            System.IO.File.Delete(CrashLog);
            DispatcherUnhandledException += (s, args) =>
            {
                System.IO.File.WriteAllText(CrashLog, args.Exception.ToString());
                Shutdown(-1);
            };
            System.AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                System.IO.File.WriteAllText(CrashLog,
                    "UNHANDLED\n" + args.ExceptionObject.ToString());
            };

            // 主题:默认跟随系统;ASSOCCLEAN_THEME=light|dark 可强制(用于预览/测试)
            string forced = Environment.GetEnvironmentVariable("ASSOCCLEAN_THEME");
            if (string.Equals(forced, "light", StringComparison.OrdinalIgnoreCase))
                ApplicationThemeManager.Apply(ApplicationTheme.Light);
            else if (string.Equals(forced, "dark", StringComparison.OrdinalIgnoreCase))
                ApplicationThemeManager.Apply(ApplicationTheme.Dark);
            else
                ApplicationThemeManager.ApplySystemTheme();

            // 无界面模式:供脚本 / 提权子进程使用
            if (e.Args.Length >= 2 && e.Args[0].Equals("/scan", StringComparison.OrdinalIgnoreCase))
            {
                Engine.ScanToFile(e.Args[1]);
                Shutdown(0);
                return;
            }
            if (e.Args.Length >= 2 && e.Args[0].Equals("/autoclean", StringComparison.OrdinalIgnoreCase))
            {
                Engine.AutoClean(e.Args[1]);
                Shutdown(0);
                return;
            }
            if (e.Args.Length >= 2 && e.Args[0].Equals("/autorestore", StringComparison.OrdinalIgnoreCase))
            {
                Engine.AutoRestore(e.Args[1]);
                Shutdown(0);
                return;
            }

            // 调试:离屏渲染主窗口为 PNG(UI 验收用);不调用 base.OnStartup,避免再建窗口
            if (e.Args.Length >= 2 && e.Args[0].Equals("/shot", StringComparison.OrdinalIgnoreCase))
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                string outPath = e.Args[1];
                var win = new MainWindow
                {
                    Width = 1120,
                    Height = 740,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -3000,
                    Top = -3000,
                    ShowInTaskbar = false
                };
                win.Show();
                // 离屏渲染无 Mica 背板,补一层实底背景以便验收
                var cur = Wpf.Ui.Appearance.ApplicationThemeManager.GetAppTheme();
                win.Background = new System.Windows.Media.SolidColorBrush(
                    cur == ApplicationTheme.Dark
                        ? System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20)
                        : System.Windows.Media.Color.FromRgb(0xF3, 0xF3, 0xF3));
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
                timer.Tick += (s, a) =>
                {
                    timer.Stop();
                    try
                    {
                        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                            (int)win.ActualWidth, (int)win.ActualHeight, 96, 96,
                            System.Windows.Media.PixelFormats.Pbgra32);
                        rtb.Render(win);
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                        using var fs = System.IO.File.Create(outPath);
                        enc.Save(fs);
                    }
                    catch (Exception ex)
                    {
                        System.IO.File.WriteAllText(outPath + ".err.txt", ex.ToString());
                    }
                    Shutdown(0);
                };
                timer.Start();
                return;
            }

            base.OnStartup(e);
        }
    }
}

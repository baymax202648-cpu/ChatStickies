using System;
using System.Threading;
using System.Windows;

namespace ChatStickies
{
    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "ChatStickies_SingleInstance_Mutex_V1", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("ChatStickies 已经在运行中啦！\n请查看屏幕上的贴纸或右下角系统托盘图标（双击可显示/隐藏）。", "ChatStickies", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            StickyAppController controller = new StickyAppController();
            app.Startup += delegate
            {
                controller.Start();
            };

            app.Run();
            GC.KeepAlive(_singleInstanceMutex);
        }
    }
}

using Avalonia;
using Tidy.Core;
using Tidy.Platform;
using Tidy.UI;

namespace Tidy.App;

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if PREVIEW
        return Preview.Run(args);
#else
        if (!Instance.Claim()) return 0;
        AppState.Current = new(Places.OnThisPc(), new WindowsBin(), new WindowsReader(), AppIndex.FromWindows);
        return AppBuilder.Configure<TidyApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
#endif
    }
}

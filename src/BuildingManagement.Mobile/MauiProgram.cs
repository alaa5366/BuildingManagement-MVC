using BuildingManagement.Mobile.Services;
using CommunityToolkit.Maui;
using Microsoft.Extensions.Logging;

namespace BuildingManagement.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        MobileLocalization.Initialize();
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: false);
        builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
        builder.Services.AddSingleton<MobileApiClient>();
        builder.Services.AddSingleton<MobileOfflineCache>();
        builder.Services.AddSingleton<MainPage>();
#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}

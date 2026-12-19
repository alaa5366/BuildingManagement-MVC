using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Mobile;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
    }

    // Resolve the root page after Application resources are loaded so pages can
    // safely use application-level StaticResource dictionaries (colors/styles).
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new NavigationPage(_services.GetRequiredService<MainPage>()));

    /// <summary>Returns to the sign-in page after the session was cleared.</summary>
    public void ResetToLogin()
    {
        if (Windows.FirstOrDefault() is not Window window) return;
        window.Page = new NavigationPage(_services.GetRequiredService<MainPage>());
    }
}

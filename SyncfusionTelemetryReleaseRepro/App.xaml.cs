using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using Syncfusion.Telemetry;

namespace SyncfusionTelemetryReleaseRepro;

public partial class App : Application
{
    private LoopbackProxyObserver? _proxy;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Install the loopback proxy before touching any Syncfusion assembly so every outbound
        // HTTP/HTTPS request from Syncfusion.Telemetry is captured locally and blocked.
        _proxy = new LoopbackProxyObserver();

        var disableRequested = e.Args.Any(arg =>
            string.Equals(arg, "--disable", StringComparison.OrdinalIgnoreCase));

        if (disableRequested)
        {
            Telemetry.Disable();
        }

        // Optional: avoids the trial license dialog without committing a license key.
        var licenseKey = Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY");
        if (!string.IsNullOrEmpty(licenseKey))
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(licenseKey);
        }

        var mainWindow = new MainWindow(_proxy, disableRequested);
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _proxy?.Dispose();
        base.OnExit(e);
    }

    internal static string BuildConfiguration =>
#if DEBUG
        "Debug";
#else
        "Release";
#endif

    internal static bool IsDebuggerAttached => Debugger.IsAttached;
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using Syncfusion.Telemetry;

namespace SyncfusionTelemetryReleaseRepro;

public partial class MainWindow : Window
{
    private static readonly string[] RelevantEnvironmentVariables =
    [
        "DOTNET_ENVIRONMENT",
        "ASPNETCORE_ENVIRONMENT",
        "CI",
        "CONTINUOUS_INTEGRATION",
        "BUILD_NUMBER",
        "RUN_ID",
        "TF_BUILD",
        "GITHUB_ACTIONS",
        "GITLAB_CI",
        "CIRCLECI",
        "JENKINS_URL",
        "TRAVIS",
        "APPVEYOR",
        "BUILDKITE",
        "RUNNING_TESTS",
        "AUTOMATED_TESTS",
        "TEST_MODE",
        "WEBSITE_INSTANCE_ID",
        "KUBERNETES_SERVICE_HOST",
        "DOCKER_HOST",
        "AWS_LAMBDA_FUNCTION_NAME"
    ];

    private int _observedRequests;

    public MainWindow(LoopbackProxyObserver proxy, bool disableRequested)
    {
        proxy.RequestObserved += OnRequestObserved;

        InitializeComponent();

        SampleSeries.ItemsSource = new[]
        {
            new DataPoint(0, 1),
            new DataPoint(1, 3),
            new DataPoint(2, 2),
            new DataPoint(3, 4)
        };

        BuildConfigText.Text = App.BuildConfiguration;
        DebuggerText.Text = App.IsDebuggerAttached.ToString();
        DisableFlagText.Text = disableRequested ? "Yes (--disable)" : "No (default)";
        TelemetryEnabledText.Text = Telemetry.IsTelemetryEnabled.ToString();
        DetectedEnvText.Text = GetDetectedTelemetryEnvironment();
        EnvVarsText.Text = FormatSetEnvironmentVariables();
        ProxyText.Text = $"http://127.0.0.1:{proxy.Port} (blocks all outbound tunnels with 502)";

        if (disableRequested)
        {
            StatusBanner.Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xF5, 0xE9));
            StatusBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
            StatusText.Text = "Telemetry.Disable() was called at startup (--disable). No outbound telemetry requests should appear below.";
        }
        else if (Telemetry.IsTelemetryEnabled &&
                 DetectedEnvText.Text.IndexOf("development", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            StatusBanner.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xEB, 0xEE));
            StatusBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
            StatusText.Text = "Syncfusion telemetry is ENABLED in this build and detected environment is 'Development'. Waiting for outbound connection attempt...";
        }
        else
        {
            StatusText.Text = $"Syncfusion telemetry detected environment '{DetectedEnvText.Text}'. Clear CI/cloud environment variables to simulate an end-user Windows PC.";
        }
    }

    private void OnRequestObserved(string requestLine)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _observedRequests++;
            RequestLogTextBox.AppendText($"[{timestamp}] {requestLine}{Environment.NewLine}");
            RequestLogTextBox.ScrollToEnd();

            StatusBanner.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xEB, 0xEE));
            StatusBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
            StatusText.Text = $"REPRODUCED ({App.BuildConfiguration}, Debugger={App.IsDebuggerAttached}): Syncfusion.Telemetry attempted {_observedRequests} outbound request(s)!";
        }));
    }

    private static string GetDetectedTelemetryEnvironment()
    {
        var detectorType = typeof(Telemetry).Assembly.GetType("Syncfusion.Telemetry.TelemetryEnvironmentDetector");
        var getEnv = detectorType?.GetMethod("GetEnvironment", BindingFlags.Static | BindingFlags.NonPublic);
        return getEnv?.Invoke(null, null) as string ?? "(unavailable)";
    }

    private static string FormatSetEnvironmentVariables()
    {
        var set = new List<string>();
        foreach (var name in RelevantEnvironmentVariables)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(value))
            {
                set.Add($"{name}={value}");
            }
        }

        return set.Count == 0 ? "(none — typical end-user Windows desktop)" : string.Join(", ", set);
    }

    private sealed class DataPoint(double x, double y)
    {
        public double X { get; } = x;
        public double Y { get; } = y;
    }
}

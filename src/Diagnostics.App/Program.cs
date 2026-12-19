// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Core.Platform.Linux;
using Core.UI.Hosting;

namespace Diagnostics.App;

internal static class Program
{
    internal const string ApplicationId = "diagnostics";

    internal const string Vendor = "benmoussa";

    internal const string Application = "diagnostics";

    public static string Version { get; } = ReadVersion();

    internal static CoreHost? Host { get; private set; }

    private static string ReadVersion()
    {
        var version = typeof(Program).Assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    [STAThread]
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (Has(args, "--self-test"))
        {
            return SelfTest.Run(Console.Out);
        }

        if (Has(args, "--help") || Has(args, "-h"))
        {
            PrintUsage();
            return 0;
        }

        if (Has(args, "--version"))
        {
            Console.WriteLine($"Diagnostics {Version}");
            Console.WriteLine("Copyright (C) 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>");
            Console.WriteLine("License GPL-3.0-or-later: GNU GPL v3 or later <https://www.gnu.org/licenses/gpl-3.0.html>.");
            Console.WriteLine("This is free software: you may change and redistribute it. There is NO WARRANTY.");
            return 0;
        }

        if (Has(args, "--diagnose"))
        {
            return RunDiagnose(args);
        }

        EnsureRuntimeDirectory();
        var created = CoreHost.Create(HostOptions(singleInstance: true));

        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"diagnostics: {hostError.Message}");
            return 1;
        }

        var host = created.Value;
        Host = host;

        try
        {
            if (!host.TryStart())
            {
                return 0;
            }

            StartDesktopLifetime(BuildAvaloniaApp(), args);
        }
        finally
        {
            Host = null;
            host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
        }

        return 0;
    }

    internal static string? EnsureRuntimeDirectory()
    {
        if (Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } existing)
        {
            return existing;
        }

        var stateHome = Environment.GetEnvironmentVariable("XDG_STATE_HOME");

        if (string.IsNullOrEmpty(stateHome))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            if (string.IsNullOrEmpty(home))
            {
                return null;
            }

            stateHome = Path.Combine(home, ".local", "state");
        }

        var directory = Path.Combine(stateHome, Vendor, Application, "run");
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(
            directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", directory);
        return directory;
    }

    internal static Action<AppBuilder, string[]> StartDesktopLifetime { get; set; } =
        static (builder, arguments) => builder.StartWithClassicDesktopLifetime(arguments);

    internal static WaylandPlatformOptions WaylandOptions() => new() { AppId = ApplicationId };

    public static AppBuilder BuildAvaloniaApp() =>
        CoreAppBuilder.Configure<App>(ApplicationId)
            .With(WaylandOptions())
            .LogToTrace();

    internal static void PrintUsage()
    {
        Console.WriteLine("Diagnostics");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  diagnostics                              start the GUI");
        Console.WriteLine("  diagnostics --diagnose [options]         run one headless diagnostic");
        Console.WriteLine("  diagnostics --self-test                  run the display-free self-test");
        Console.WriteLine("  diagnostics --version                    print the version");
        Console.WriteLine("  diagnostics --help                       print this text");
        Console.WriteLine();
        Console.WriteLine("Headless options:");
        Console.WriteLine("  --dns <host>         DNS name to resolve (default: stored setting)");
        Console.WriteLine("  --https <url>        HTTPS URL to contact (default: stored setting)");
        Console.WriteLine("  --export <path>      write the masked JSON report to <path>");
        Console.WriteLine("  --json               print the local JSON report to standard output");
    }

    private static bool Has(string[] args, string flag) =>
        args.Contains(flag, StringComparer.Ordinal);

    private static int RunDiagnose(string[] args)
    {
        var created = CoreHost.Create(HostOptions(singleInstance: false));

        if (created.TryGetError(out var hostError))
        {
            Console.Error.WriteLine($"diagnostics: {hostError.Message}");
            return 1;
        }

        var host = created.Value;

        try
        {
            return DiagnosticCommand.RunAsync(host, Version, args, Console.Out, Console.Error)
                .GetAwaiter()
                .GetResult();
        }
        finally
        {
            host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static CoreHostOptions HostOptions(bool singleInstance) => new(
        Vendor,
        Application,
        SingleInstance: singleInstance,
        Platform: LinuxPlatform.Create(new XdgPathResolver()),
        IncludeUserInSingleInstanceName: false);
}

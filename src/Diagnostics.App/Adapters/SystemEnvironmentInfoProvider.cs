// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Execution;
using Diagnostics.Core.Reports;

namespace Diagnostics.App.Adapters;

internal sealed class SystemEnvironmentInfoProvider : IEnvironmentInfoProvider
{
    public const string DefaultOsReleasePath = "/etc/os-release";

    public const string DefaultKernelReleasePath = "/proc/sys/kernel/osrelease";

    private readonly object _cacheGate = new();
    private readonly IProcessRunner _processes;
    private readonly string _osReleasePath;
    private readonly string _kernelReleasePath;
    private string? _cachedNetworkManagerVersion;
    private bool _networkManagerVersionCached;

    public SystemEnvironmentInfoProvider(
        IProcessRunner processes,
        string osReleasePath = DefaultOsReleasePath,
        string kernelReleasePath = DefaultKernelReleasePath)
    {
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentException.ThrowIfNullOrWhiteSpace(osReleasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(kernelReleasePath);

        _processes = processes;
        _osReleasePath = osReleasePath;
        _kernelReleasePath = kernelReleasePath;
    }

    public async Task<EnvironmentInfo> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var debian = ReadOsRelease();
        var kernel = ReadBounded(_kernelReleasePath, 512);
        var networkManager = await ReadCachedNetworkManagerVersionAsync(cancellationToken).ConfigureAwait(false);

        return new EnvironmentInfo(
            debian is { Length: > 0 } ? debian : null,
            kernel is { Length: > 0 } ? kernel : null,
            networkManager);
    }

    private string? ReadOsRelease()
    {
        var text = ReadBounded(_osReleasePath, 32_768);

        if (text is null)
        {
            return null;
        }

        string? pretty = null;
        string? versionId = null;

        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))
            {
                pretty = Unquote(trimmed["PRETTY_NAME=".Length..]);
            }
            else if (trimmed.StartsWith("VERSION_ID=", StringComparison.Ordinal))
            {
                versionId = Unquote(trimmed["VERSION_ID=".Length..]);
            }
        }

        var value = pretty ?? versionId;
        return value is { Length: > 200 } ? value[..200] : value;
    }

    private async Task<string?> ReadCachedNetworkManagerVersionAsync(CancellationToken cancellationToken)
    {
        lock (_cacheGate)
        {
            if (_networkManagerVersionCached)
            {
                return _cachedNetworkManagerVersion;
            }
        }

        var version = await ReadNetworkManagerVersionAsync(cancellationToken).ConfigureAwait(false);

        lock (_cacheGate)
        {
            _cachedNetworkManagerVersion = version;
            _networkManagerVersionCached = true;
        }

        return version;
    }

    private async Task<string?> ReadNetworkManagerVersionAsync(CancellationToken cancellationToken)
    {
        var request = new ProcessRequest(
            "nmcli",
            ["--version"],
            Timeout: TimeSpan.FromSeconds(2),
            MaxOutputBytes: 4_096);

        try
        {
            var run = await _processes.RunAsync(request, cancellationToken).ConfigureAwait(false);

            if (run.TryGetError(out _) ||
                run.Value.TimedOut ||
                run.Value.OutputTruncated ||
                run.Value.ExitCode != 0)
            {
                return null;
            }

            var line = run.Value.StandardOutput
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

            if (string.IsNullOrWhiteSpace(line))
            {
                return null;
            }

            var marker = line.IndexOf("version", StringComparison.OrdinalIgnoreCase);
            var version = marker >= 0 ? line[(marker + "version".Length)..].Trim() : line.Trim();
            return version is { Length: > 120 } ? version[..120] : version;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static string? ReadBounded(string path, int maxBytes)
    {
        try
        {
            var file = new FileInfo(path);

            if (!file.Exists || file.Length < 0 || file.Length > maxBytes)
            {
                return null;
            }

            var text = File.ReadAllText(path).Trim();
            return text.Length == 0 ? null : text;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private static string? Unquote(string value)
    {
        var trimmed = value.Trim();

        if (trimmed.Length >= 2 &&
            ((trimmed[0] == '"' && trimmed[^1] == '"') ||
             (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            trimmed = trimmed[1..^1];
        }

        return trimmed.Length == 0 ? null : trimmed;
    }
}

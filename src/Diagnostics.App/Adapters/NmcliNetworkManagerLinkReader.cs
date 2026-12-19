// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Execution;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Modules.Network;

namespace Diagnostics.App.Adapters;

internal sealed class NmcliNetworkManagerLinkReader : INetworkManagerLinkReader
{
    public const int MaxOutputBytes = 65_536;

    public const string NmcliExecutable = "nmcli";

    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan DetailCommandTimeout = TimeSpan.FromSeconds(1);

    private readonly IProcessRunner _processes;
    private readonly TimeSpan _commandTimeout;

    public NmcliNetworkManagerLinkReader(IProcessRunner processes, TimeSpan? commandTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(processes);

        _processes = processes;
        _commandTimeout = commandTimeout ?? DefaultCommandTimeout;
    }

    public async Task<Result<LinkObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        var request = new ProcessRequest(
            NmcliExecutable,
            ["-t", "-f", "DEVICE,TYPE,STATE,CONNECTION", "device", "status"],
            Timeout: _commandTimeout,
            MaxOutputBytes: MaxOutputBytes);
        var run = await _processes.RunAsync(request, cancellationToken).ConfigureAwait(false);

        if (run.TryGetError(out var processError))
        {
            return Result<LinkObservation>.Failure(MapProcessError(processError));
        }

        var result = run.Value;

        if (result.TimedOut)
        {
            return Result<LinkObservation>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolTimeout,
                "The nmcli command exceeded the maximum delay."));
        }

        if (result.OutputTruncated)
        {
            return Result<LinkObservation>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolOutputTruncated,
                "The nmcli output was truncated."));
        }

        if (result.ExitCode != 0)
        {
            return Result<LinkObservation>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolCommandFailed,
                $"The nmcli command failed with code {result.ExitCode}."));
        }

        var parsed = NmcliOutputParser.ParseDeviceStatus(result.StandardOutput);

        if (parsed.IsFailure)
        {
            return Result<LinkObservation>.Failure(parsed.Error);
        }

        var candidates = parsed.Value
            .Where(static row => IsEthernetOrWifi(row.Type))
            .ToArray();

        if (candidates.Length == 0)
        {
            return Result<LinkObservation>.Success(new LinkObservation(
                LinkState.Unavailable,
                null,
                null,
                null,
                null,
                null,
                [],
                "No Ethernet or Wi-Fi interface detected."));
        }

        var connected = candidates.FirstOrDefault(static row => IsConnected(row.State));
        var selected = connected ?? candidates[0];
        var state = connected is not null
            ? LinkState.Connected
            : IsTransition(selected.State)
                ? LinkState.Connecting
                : IsUnavailable(selected.State) ? LinkState.Unavailable : LinkState.Disconnected;

        if (state != LinkState.Connected)
        {
            return Result<LinkObservation>.Success(new LinkObservation(
                state,
                selected.Device,
                selected.Type,
                NullIfEmpty(selected.Connection),
                null,
                null,
                []));
        }

        var details = await ReadDetailsAsync(selected, cancellationToken).ConfigureAwait(false);
        var ssid = string.Equals(selected.Type, "wifi", StringComparison.OrdinalIgnoreCase)
            ? await ReadActiveSsidAsync(selected.Device, cancellationToken).ConfigureAwait(false)
            : null;

        return Result<LinkObservation>.Success(new LinkObservation(
            LinkState.Connected,
            selected.Device,
            selected.Type,
            NullIfEmpty(selected.Connection),
            ssid,
            details.MacAddress,
            details.DnsServers));
    }

    private async Task<DeviceDetails> ReadDetailsAsync(NmcliDeviceRow row, CancellationToken cancellationToken)
    {
        if (!DiagnosticTargetValidator.IsSafeInterfaceName(row.Device))
        {
            return new DeviceDetails(null, []);
        }

        var request = new ProcessRequest(
            NmcliExecutable,
            ["-t", "-f", "GENERAL.HWADDR,IP4.DNS,IP6.DNS", "device", "show", row.Device],
            Timeout: DetailCommandTimeout,
            MaxOutputBytes: 16_384);

        try
        {
            var run = await _processes.RunAsync(request, cancellationToken).ConfigureAwait(false);

            if (run.TryGetError(out _) ||
                run.Value.TimedOut ||
                run.Value.OutputTruncated ||
                run.Value.ExitCode != 0)
            {
                return new DeviceDetails(null, []);
            }

            var parsed = NmcliOutputParser.ParsePairs(run.Value.StandardOutput);

            if (parsed.IsFailure)
            {
                return new DeviceDetails(null, []);
            }

            string? mac = null;
            var dns = new List<string>();

            foreach (var pair in parsed.Value)
            {
                if (string.Equals(pair.Key, "GENERAL.HWADDR", StringComparison.Ordinal) && pair.Value.Length > 0)
                {
                    mac = pair.Value;
                }
                else if ((pair.Key.StartsWith("IP4.DNS", StringComparison.Ordinal) ||
                          pair.Key.StartsWith("IP6.DNS", StringComparison.Ordinal)) &&
                         pair.Value.Length > 0 &&
                         dns.Count < 16)
                {
                    dns.Add(pair.Value);
                }
            }

            return new DeviceDetails(mac, dns.Distinct(StringComparer.Ordinal).ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new DeviceDetails(null, []);
        }
    }

    private async Task<string?> ReadActiveSsidAsync(string device, CancellationToken cancellationToken)
    {
        if (!DiagnosticTargetValidator.IsSafeInterfaceName(device))
        {
            return null;
        }

        var request = new ProcessRequest(
            NmcliExecutable,
            ["-t", "-f", "IN-USE,SSID", "device", "wifi", "list", "--rescan", "no"],
            Timeout: DetailCommandTimeout,
            MaxOutputBytes: 32_768);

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

            var parsed = NmcliOutputParser.ParsePairs(run.Value.StandardOutput);

            if (parsed.IsFailure)
            {
                return null;
            }

            foreach (var pair in parsed.Value)
            {
                if (pair.Key == "*" && pair.Value.Length > 0)
                {
                    return pair.Value;
                }
            }

            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static CoreError MapProcessError(CoreError error)
    {
        if (error.Code is CoreErrorCodes.ExecutionNotFound or CoreErrorCodes.ExecutionStartFailed)
        {
            return new CoreError(
                DiagnosticErrorCodes.ToolUnavailable,
                "NetworkManager (nmcli) is unavailable on this system.");
        }

        return new CoreError(
            DiagnosticErrorCodes.ToolCommandFailed,
            "The nmcli command could not be executed.");
    }

    private static bool IsEthernetOrWifi(string type) =>
        string.Equals(type, "ethernet", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(type, "wifi", StringComparison.OrdinalIgnoreCase);

    private static bool IsConnected(string state) =>
        string.Equals(state, "connected", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(state, "connected (externally)", StringComparison.OrdinalIgnoreCase);

    private static bool IsTransition(string state) =>
        state.StartsWith("connected", StringComparison.OrdinalIgnoreCase) ||
        state.Contains("connecting", StringComparison.OrdinalIgnoreCase) ||
        state.Contains("deactivating", StringComparison.OrdinalIgnoreCase);

    private static bool IsUnavailable(string state) =>
        state.Contains("unavailable", StringComparison.OrdinalIgnoreCase);

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private readonly record struct DeviceDetails(string? MacAddress, IReadOnlyList<string> DnsServers);
}

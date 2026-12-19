// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Sockets;
using Core.Results;

namespace Diagnostics.Core.Contracts;

public static class DiagnosticTargetValidator
{
    public const int MaxHostLength = 253;

    public const int MaxUrlLength = 2_048;

    public static Result<string> ValidateDnsHost(string? value)
    {
        var host = value?.Trim() ?? string.Empty;

        if (host.Length == 0 || host.Length > MaxHostLength)
        {
            return InvalidHost("The DNS name must contain between 1 and 253 characters.");
        }

        if (host.StartsWith('.') || host.EndsWith('.') || host.Contains("..", StringComparison.Ordinal))
        {
            return InvalidHost("The DNS name contains an invalid dot.");
        }

        foreach (var label in host.Split('.'))
        {
            if (label.Length == 0 || label.Length > 63 ||
                label.StartsWith('-') || label.EndsWith('-') ||
                !label.All(IsHostCharacter))
            {
                return InvalidHost("The DNS name contains an invalid label.");
            }
        }

        return Result<string>.Success(host);
    }

    public static Result<Uri> ValidateHttpsUrl(string? value)
    {
        var text = value?.Trim() ?? string.Empty;

        if (text.Length == 0 || text.Length > MaxUrlLength)
        {
            return InvalidUrl("The HTTPS URL must contain between 1 and 2048 characters.");
        }

        foreach (var character in text)
        {
            if (char.IsControl(character) || char.IsWhiteSpace(character))
            {
                return InvalidUrl("The HTTPS URL contains a forbidden character.");
            }
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return InvalidUrl("The URL must be an absolute HTTPS URL.");
        }

        if (string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return InvalidUrl("The HTTPS URL must name a host without credentials.");
        }

        return Result<Uri>.Success(uri);
    }

    public static bool IsSafeInterfaceName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64)
        {
            return false;
        }

        return value.All(character =>
            char.IsAsciiLetterOrDigit(character) ||
            character is '.' or '_' or '-');
    }

    public static bool IsPublicAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal ||
                address.IsIPv6SiteLocal ||
                address.IsIPv6Multicast ||
                address.IsIPv6UniqueLocal ||
                address.Equals(IPAddress.IPv6Loopback) ||
                address.Equals(IPAddress.IPv6Any))
            {
                return false;
            }

            if (address.IsIPv4MappedToIPv6)
            {
                return IsPublicAddress(address.MapToIPv4());
            }

            return true;
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();

        if (bytes[0] == 0 ||
            bytes[0] == 10 ||
            bytes[0] == 127 ||
            (bytes[0] == 169 && bytes[1] == 254) ||
            (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168) ||
            (bytes[0] >= 224 && bytes[0] <= 239) ||
            bytes[0] >= 240)
        {
            return false;
        }

        return true;
    }

    private static bool IsHostCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_';

    private static Result<string> InvalidHost(string message) =>
        Result<string>.Failure(new CoreError(DiagnosticErrorCodes.TargetInvalid, message));

    private static Result<Uri> InvalidUrl(string message) =>
        Result<Uri>.Failure(new CoreError(DiagnosticErrorCodes.TargetInvalid, message));
}

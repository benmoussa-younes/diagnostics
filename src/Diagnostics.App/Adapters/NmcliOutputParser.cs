// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.App.Adapters;

internal sealed record NmcliDeviceRow(string Device, string Type, string State, string Connection);

internal sealed record NmcliPair(string Key, string Value);

internal static class NmcliOutputParser
{
    public const int MaxLines = 256;

    public const int MaxLineLength = 1_024;

    public const int MaxOutputCharacters = MaxLines * (MaxLineLength + 1);

    public static Result<IReadOnlyList<NmcliDeviceRow>> ParseDeviceStatus(string output)
    {
        var lines = SplitBounded(output);

        if (lines.IsFailure)
        {
            return Result<IReadOnlyList<NmcliDeviceRow>>.Failure(lines.Error);
        }

        var rows = new List<NmcliDeviceRow>(lines.Value.Count);

        foreach (var line in lines.Value)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var fields = SplitFields(line);

            if (fields.Count != 4)
            {
                return Result<IReadOnlyList<NmcliDeviceRow>>.Failure(new CoreError(
                    DiagnosticErrorCodes.ToolCommandFailed,
                    "The nmcli output does not have the expected format."));
            }

            rows.Add(new NmcliDeviceRow(fields[0], fields[1], fields[2], fields[3]));
        }

        return Result<IReadOnlyList<NmcliDeviceRow>>.Success(rows);
    }

    public static Result<IReadOnlyList<NmcliPair>> ParsePairs(string output)
    {
        var lines = SplitBounded(output);

        if (lines.IsFailure)
        {
            return Result<IReadOnlyList<NmcliPair>>.Failure(lines.Error);
        }

        var pairs = new List<NmcliPair>(lines.Value.Count);

        foreach (var line in lines.Value)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var pair = SplitPair(line);

            if (pair is not null)
            {
                pairs.Add(pair);
            }
        }

        return Result<IReadOnlyList<NmcliPair>>.Success(pairs);
    }

    private static NmcliPair? SplitPair(string line)
    {
        var key = new StringBuilder();
        var value = new StringBuilder();
        var inValue = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];

            if (character == '\\' && index + 1 < line.Length)
            {
                var next = line[index + 1];

                if (next is ':' or '\\')
                {
                    (inValue ? value : key).Append(next);
                    index++;
                    continue;
                }
            }

            if (character == ':' && !inValue)
            {
                inValue = true;
                continue;
            }

            (inValue ? value : key).Append(character);
        }

        return inValue ? new NmcliPair(key.ToString(), value.ToString()) : null;
    }

    private static Result<IReadOnlyList<string>> SplitBounded(string? output)
    {
        var text = output ?? string.Empty;

        if (text.Length > MaxOutputCharacters)
        {
            return Result<IReadOnlyList<string>>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolOutputExcessive,
                "The tool output exceeds the read limit."));
        }

        var lines = new List<string>();
        using var reader = new StringReader(text);
        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            if (lines.Count >= MaxLines)
            {
                return Result<IReadOnlyList<string>>.Failure(new CoreError(
                    DiagnosticErrorCodes.ToolOutputExcessive,
                    "The tool output contains too many lines."));
            }

            if (line.Length > MaxLineLength)
            {
                return Result<IReadOnlyList<string>>.Failure(new CoreError(
                    DiagnosticErrorCodes.ToolOutputExcessive,
                    "A line of the tool output exceeds the read limit."));
            }

            lines.Add(line);
        }

        return Result<IReadOnlyList<string>>.Success(lines);
    }

    private static List<string> SplitFields(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];

            if (character == '\\' && index + 1 < line.Length)
            {
                var next = line[index + 1];

                if (next is ':' or '\\')
                {
                    current.Append(next);
                    index++;
                    continue;
                }
            }

            if (character == ':')
            {
                fields.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        fields.Add(current.ToString());
        return fields;
    }
}

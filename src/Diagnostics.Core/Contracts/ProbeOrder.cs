// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Diagnostics.Core.Contracts;

public static class ProbeOrder
{
    public static Result<IReadOnlyList<ProbeDescriptor>> Sort(IReadOnlyList<ProbeDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);

        var byId = new Dictionary<string, ProbeDescriptor>(StringComparer.Ordinal);

        foreach (var descriptor in descriptors)
        {
            if (!byId.TryAdd(descriptor.Id, descriptor))
            {
                return Result<IReadOnlyList<ProbeDescriptor>>.Failure(new CoreError(
                    DiagnosticErrorCodes.ProbeDuplicate,
                    $"Probe '{descriptor.Id}' is declared more than once."));
            }
        }

        var result = new List<ProbeDescriptor>(descriptors.Count);
        var remaining = new HashSet<string>(byId.Keys, StringComparer.Ordinal);

        while (remaining.Count > 0)
        {
            var progressed = false;

            foreach (var descriptor in descriptors)
            {
                if (!remaining.Contains(descriptor.Id))
                {
                    continue;
                }

                var ready = true;

                foreach (var dependency in descriptor.Dependencies)
                {
                    if (!byId.ContainsKey(dependency))
                    {
                        return Result<IReadOnlyList<ProbeDescriptor>>.Failure(new CoreError(
                            DiagnosticErrorCodes.ProbeDependencyMissing,
                            $"Probe '{descriptor.Id}' depends on an unknown probe: '{dependency}'."));
                    }

                    if (remaining.Contains(dependency))
                    {
                        ready = false;
                        break;
                    }
                }

                if (!ready)
                {
                    continue;
                }

                remaining.Remove(descriptor.Id);
                result.Add(descriptor);
                progressed = true;
            }

            if (!progressed)
            {
                return Result<IReadOnlyList<ProbeDescriptor>>.Failure(new CoreError(
                    DiagnosticErrorCodes.ProbeDependencyCycle,
                    "Probe dependencies form a cycle."));
            }
        }

        return Result<IReadOnlyList<ProbeDescriptor>>.Success(result);
    }
}

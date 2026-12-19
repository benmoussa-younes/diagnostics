// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Models;
using Core.Results;

namespace Diagnostics.Core.Contracts;

public sealed class ModuleRegistry : IDiagnosticModuleRegistry
{
    private readonly object _gate = new();
    private readonly List<IDiagnosticModule> _modules = [];
    private readonly Dictionary<string, IDiagnosticModule> _modulesById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _probeOwners = new(StringComparer.Ordinal);

    public IReadOnlyList<IDiagnosticModule> Modules
    {
        get
        {
            lock (_gate)
            {
                return _modules.ToArray();
            }
        }
    }

    public Result<Unit> Register(IDiagnosticModule diagnosticModule)
    {
        ArgumentNullException.ThrowIfNull(diagnosticModule);

        var descriptor = diagnosticModule.Descriptor;

        if (descriptor is null)
        {
            return Invalid("The module descriptor is missing.");
        }

        if (string.IsNullOrWhiteSpace(descriptor.Id) ||
            string.IsNullOrWhiteSpace(descriptor.Version) ||
            string.IsNullOrWhiteSpace(descriptor.DisplayName))
        {
            return Invalid("The module descriptor must define an identifier, a version and a display name.");
        }

        if (descriptor.Dependencies is null ||
            descriptor.Permissions is null ||
            descriptor.SensitiveData is null ||
            descriptor.Probes is null ||
            diagnosticModule.Probes is null)
        {
            return Invalid($"The descriptor of module '{descriptor.Id}' contains a missing list.");
        }

        if (descriptor.Probes.Count == 0 || diagnosticModule.Probes.Count != descriptor.Probes.Count)
        {
            return Invalid($"Module '{descriptor.Id}' must declare exactly its probes.");
        }

        lock (_gate)
        {
            if (_modulesById.ContainsKey(descriptor.Id))
            {
                return Result<Unit>.Failure(new CoreError(
                    DiagnosticErrorCodes.ModuleDuplicate,
                    $"Module '{descriptor.Id}' is already registered."));
            }

            foreach (var dependency in descriptor.Dependencies)
            {
                if (string.IsNullOrWhiteSpace(dependency) ||
                    string.Equals(dependency, descriptor.Id, StringComparison.Ordinal) ||
                    !_modulesById.ContainsKey(dependency))
                {
                    return Result<Unit>.Failure(new CoreError(
                        DiagnosticErrorCodes.ModuleDependencyUnknown,
                        $"Module '{descriptor.Id}' depends on a missing module: '{dependency}'."));
                }
            }

            foreach (var declared in descriptor.Probes)
            {
                if (string.IsNullOrWhiteSpace(declared.Id))
                {
                    return Invalid($"Module '{descriptor.Id}' declares a probe without an identifier.");
                }

                if (string.IsNullOrWhiteSpace(declared.Version) ||
                    string.IsNullOrWhiteSpace(declared.Title) ||
                    declared.Dependencies is null ||
                    declared.Timeout <= TimeSpan.Zero ||
                    string.IsNullOrWhiteSpace(declared.ResultVersion))
                {
                    return Invalid($"Probe '{declared.Id}' has an incomplete descriptor.");
                }

                if (_probeOwners.ContainsKey(declared.Id))
                {
                    return Result<Unit>.Failure(new CoreError(
                        DiagnosticErrorCodes.ProbeDuplicate,
                        $"Probe '{declared.Id}' is already registered by another module."));
                }

                if (diagnosticModule.Probes.All(probe => !string.Equals(probe.Descriptor.Id, declared.Id, StringComparison.Ordinal)))
                {
                    return Invalid($"Declared probe '{declared.Id}' is not provided by module '{descriptor.Id}'.");
                }
            }

            var ordered = ProbeOrder.Sort(descriptor.Probes);

            if (ordered.IsFailure)
            {
                return Result<Unit>.Failure(ordered.Error);
            }

            _modulesById.Add(descriptor.Id, diagnosticModule);
            _modules.Add(diagnosticModule);

            foreach (var descriptorProbe in descriptor.Probes)
            {
                _probeOwners.Add(descriptorProbe.Id, descriptor.Id);
            }
        }

        return Result<Unit>.Success(Unit.Value);
    }

    public Result<IDiagnosticModule> FindModule(string moduleId)
    {
        if (string.IsNullOrWhiteSpace(moduleId))
        {
            return Result<IDiagnosticModule>.Failure(new CoreError(
                DiagnosticErrorCodes.ModuleUnknown,
                "No module is identified."));
        }

        lock (_gate)
        {
            return _modulesById.TryGetValue(moduleId, out var module)
                ? Result<IDiagnosticModule>.Success(module)
                : Result<IDiagnosticModule>.Failure(new CoreError(
                    DiagnosticErrorCodes.ModuleUnknown,
                    $"Module '{moduleId}' is not registered."));
        }
    }

    public Result<IDiagnosticProbe> FindProbe(string moduleId, string probeId)
    {
        if (string.IsNullOrWhiteSpace(probeId))
        {
            return Result<IDiagnosticProbe>.Failure(new CoreError(
                DiagnosticErrorCodes.ProbeUnknown,
                "No probe is identified."));
        }

        var module = FindModule(moduleId);

        if (module.IsFailure)
        {
            return Result<IDiagnosticProbe>.Failure(module.Error);
        }

        foreach (var probe in module.Value.Probes)
        {
            if (string.Equals(probe.Descriptor.Id, probeId, StringComparison.Ordinal))
            {
                return Result<IDiagnosticProbe>.Success(probe);
            }
        }

        return Result<IDiagnosticProbe>.Failure(new CoreError(
            DiagnosticErrorCodes.ProbeUnknown,
            $"Probe '{probeId}' does not belong to module '{moduleId}'."));
    }

    private static Result<Unit> Invalid(string message) =>
        Result<Unit>.Failure(new CoreError(DiagnosticErrorCodes.ModuleInvalid, message));
}

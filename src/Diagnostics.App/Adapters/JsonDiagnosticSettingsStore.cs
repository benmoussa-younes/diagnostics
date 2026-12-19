// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Models;
using Core.Mvp.Services;
using Core.Platform;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;

namespace Diagnostics.App.Adapters;

internal sealed class JsonDiagnosticSettingsStore : IDiagnosticSettingsStore
{
    private readonly JsonSettingsStore<DiagnosticTargets> _store;

    public JsonDiagnosticSettingsStore(
        string path,
        IAtomicFileWriterFactory atomicFiles,
        IFileSystem fileSystem)
    {
        _store = new JsonSettingsStore<DiagnosticTargets>(
            path,
            DiagnosticsJsonContext.Default.DiagnosticTargets,
            atomicFiles,
            fileSystem);
    }

    public DiagnosticTargets Load()
    {
        var loaded = _store.Load();

        if (loaded is null)
        {
            return DiagnosticTargets.Default;
        }

        var host = DiagnosticTargetValidator.ValidateDnsHost(loaded.DnsHost);
        var url = DiagnosticTargetValidator.ValidateHttpsUrl(loaded.HttpsUrl);

        if (host.IsFailure || url.IsFailure)
        {
            return DiagnosticTargets.Default;
        }

        return new DiagnosticTargets(host.Value, url.Value.AbsoluteUri);
    }

    public Result<Unit> Save(DiagnosticTargets targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        try
        {
            _store.Save(targets);
            return Result<Unit>.Success(Unit.Value);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Result<Unit>.Failure(new CoreError(
                DiagnosticErrorCodes.SettingsUnwritable,
                "The configured targets could not be saved."));
        }
    }
}

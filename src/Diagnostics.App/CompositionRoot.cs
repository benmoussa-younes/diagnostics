// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Execution;
using Core.Platform;
using Core.Platform.Linux;
using Core.UI.Hosting;
using Diagnostics.App.Adapters;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;

namespace Diagnostics.App;

internal sealed class CompositionRoot : IDisposable
{
    private readonly IDisposable? _disposableClient;

    public CompositionRoot(
        string configDirectory,
        string stateDirectory,
        IProcessRunner processes,
        IDnsResolver dnsResolver,
        IHttpsClient httpsClient,
        IDiagnosticsClock clock,
        IEnvironmentInfoProvider environment,
        IAtomicFileWriterFactory atomicFiles,
        IFileSystem fileSystem,
        string applicationVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDirectory);
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentNullException.ThrowIfNull(dnsResolver);
        ArgumentNullException.ThrowIfNull(httpsClient);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(atomicFiles);
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationVersion);

        _disposableClient = httpsClient as IDisposable;
        var registry = new ModuleRegistry();
        var network = new NetworkModule(
            new LinkProbe(new NmcliNetworkManagerLinkReader(processes)),
            new DnsProbe(dnsResolver),
            new HttpsProbe(httpsClient));
        var registered = registry.Register(network);

        if (registered.IsFailure)
        {
            throw new InvalidOperationException(registered.Error.Message);
        }

        Registry = registry;
        Clock = clock;
        Engine = new DiagnosticEngine(registry, clock);
        Masker = new ReportMasker();
        Session = new DiagnosticSession();
        ReportBuilder = new DiagnosticReportBuilder(environment, applicationVersion);
        ReportStore = new FileDiagnosticReportStore(stateDirectory, atomicFiles, clock);
        SettingsStore = new JsonDiagnosticSettingsStore(
            Path.Combine(configDirectory, "settings.json"),
            atomicFiles,
            fileSystem);
        ProcessRunner = processes;
    }

    public IDiagnosticModuleRegistry Registry { get; }

    public IDiagnosticEngine Engine { get; }

    public IDiagnosticsClock Clock { get; }

    public DiagnosticSession Session { get; }

    public IDiagnosticReportBuilder ReportBuilder { get; }

    public IReportStore ReportStore { get; }

    public IDiagnosticSettingsStore SettingsStore { get; }

    public IReportMasker Masker { get; }

    public IProcessRunner ProcessRunner { get; }

    public static CompositionRoot CreateProduction(CoreHost host, string applicationVersion)
    {
        ArgumentNullException.ThrowIfNull(host);

        return new CompositionRoot(
            host.Paths.ConfigDirectory,
            host.Paths.StateDirectory,
            host.Processes,
            new SystemDnsResolver(),
            new HttpClientHttpsClient(),
            new SystemDiagnosticsClock(),
            new SystemEnvironmentInfoProvider(host.Processes),
            new LinuxAtomicFileWriterFactory(),
            new LinuxFileSystemAdapter(),
            applicationVersion);
    }

    public void Dispose() => _disposableClient?.Dispose();
}

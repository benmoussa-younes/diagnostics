// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Engine;

namespace Diagnostics.Core.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void The_core_library_has_no_avalonia_or_platform_linux_reference()
    {
        var references = typeof(DiagnosticEngine).Assembly.GetReferencedAssemblies()
            .Select(assembly => assembly.Name ?? string.Empty)
            .ToArray();

        Assert.Contains("Core", references);
        Assert.Contains("Core.Mvp", references);
        Assert.DoesNotContain(references, name => name.Contains("Avalonia", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name is "Core.UI" or "Core.Platform.Linux");
    }

    [Fact]
    public void The_core_library_never_starts_a_process_or_requests_elevation()
    {
        var root = RepositoryRoot();
        var forbidden = new[] { "Process.Start", "UseShellExecute", "pkexec", "polkit", "/bin/sh", "/bin/bash" };
        var files = Directory
            .EnumerateFiles(Path.Combine(root, "src", "Diagnostics.Core"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                Assert.False(text.Contains(token, StringComparison.Ordinal), $"{file} contains {token}");
            }
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Diagnostics.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root could not be found.");
    }
}

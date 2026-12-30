using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ExperimentKit.AdminKit.Browser.Tests;

/// <summary>
/// Packs ExperimentKit and ExperimentKit.AdminKit once, then builds a host that references the packed
/// .nupkg files (never a project reference) from a local feed and a clean NuGet cache. AdminKit itself
/// comes from nuget.org.
/// </summary>
public sealed class PackedHost : IAsyncLifetime
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(8);

    // A version that no release has, so the host gets the packages of this build.
    private static readonly string TestVersion = "99.0.0-packagetest." + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

    private static readonly string[] Projects = ["ExperimentKit", "ExperimentKit.AdminKit"];

    private readonly string work = Path.Combine(Path.GetTempPath(), "experimentkit-package-test-" + Guid.NewGuid().ToString("N"));

    // The AdminKit version of the host. Default 2.0.0 from nuget.org (CI also runs the floor 1.2.0 and the newest 1.x). Set EXPERIMENTKIT_TEST_ADMINKIT_VERSION to
    // test another version of the supported range; set EXPERIMENTKIT_TEST_ADMINKIT_FEED to a folder with
    // locally packed AdminKit packages when that version is not on nuget.org yet. From 0.5 the database
    // provider is its own package, so the host also references AdminKit.PostgreSql.
    private static readonly string AdminKitVersion = Environment.GetEnvironmentVariable("EXPERIMENTKIT_TEST_ADMINKIT_VERSION") is { Length: > 0 } v ? v : "2.0.0";

    private static readonly string? AdminKitFeed = Environment.GetEnvironmentVariable("EXPERIMENTKIT_TEST_ADMINKIT_FEED") is { Length: > 0 } f ? f : null;

    private string Feed => Path.Combine(work, "feed");

    /// <summary>The folder of the built host, or <see langword="null"/> before <see cref="BuildAsync"/>.</summary>
    public string? HostDirectory { get; private set; }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Feed);
        // Pack a copy of the sources: it needs no earlier build, and its restore, bin and obj never touch
        // (or race) the other test assemblies.
        var copy = Path.Combine(work, "source");
        var root = FindRepositoryRoot();
        Directory.CreateDirectory(copy);
        foreach (var file in new[] { "Directory.Build.props", "Directory.Build.targets", "global.json", "README.md", ".editorconfig" })
        {
            File.Copy(Path.Combine(root, file), Path.Combine(copy, file));
        }

        foreach (var project in Projects)
        {
            CopySource(Path.Combine(root, "src", project), Path.Combine(copy, "src", project));
        }

        foreach (var project in Projects)
        {
            // The pack restores AdminKit too, so a local AdminKit feed is a restore source here as well.
            string[] packArgs = ["pack", Path.Join("src", project), "-c", "Release", "-nodeReuse:false", "--disable-build-servers", "-o", Feed, $"-p:Version={TestVersion}"];
            if (AdminKitFeed is not null)
            {
                packArgs = [.. packArgs, $"-p:RestoreAdditionalProjectSources={AdminKitFeed}"];
            }

            var pack = await RunAsync(copy, "dotnet", packArgs);
            Assert.True(pack.ExitCode == 0, pack.Output);
        }

        await BuildAsync();
    }

    public Task DisposeAsync()
    {
        try
        {
            Directory.Delete(work, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: the temp folder is not part of the result.
        }

        return Task.CompletedTask;
    }

    /// <summary>Runs <c>admin-kit &lt;args&gt;</c> on the built host and returns the exit code and the output.</summary>
    public async Task<(int ExitCode, string Output)> RunCommandAsync(string connectionString, IReadOnlyDictionary<string, string> environment, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet", ["exec", HostDll, "admin-kit", .. args])
        {
            WorkingDirectory = HostDirectory!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["ASPNETCORE_ENVIRONMENT"] = "Development", ["ConnectionStrings__AdminKit"] = connectionString },
        };
        foreach (var (key, value) in environment)
        {
            start.Environment[key] = value;
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(CommandTimeout);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await output + await error);
    }

    /// <summary>Starts the built host and runs <paramref name="use"/> with its origin (<c>http://127.0.0.1:port</c>).</summary>
    public async Task<T> RunHostAsync<T>(string connectionString, Func<string, Task<T>> use)
    {
        var port = FreePort();
        var start = new ProcessStartInfo("dotnet", ["exec", HostDll])
        {
            WorkingDirectory = HostDirectory!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}",
                ["ASPNETCORE_ENVIRONMENT"] = "Development",
                ["ConnectionStrings__AdminKit"] = connectionString,
            },
        };
        using var host = Process.Start(start)!;
        var log = new StringBuilder();
        host.OutputDataReceived += (_, e) => log.AppendLine(e.Data);
        host.ErrorDataReceived += (_, e) => log.AppendLine(e.Data);
        host.BeginOutputReadLine();
        host.BeginErrorReadLine();
        var origin = $"http://127.0.0.1:{port}";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var deadline = DateTime.UtcNow.AddSeconds(90);
            while (DateTime.UtcNow < deadline && !host.HasExited)
            {
                try
                {
                    using var response = await http.GetAsync(new Uri(origin + "/admin/login"));
                    return await use(origin);
                }
                catch (HttpRequestException)
                {
                    await Task.Delay(500);
                }
            }

            throw new InvalidOperationException("The host did not answer. Log:" + Environment.NewLine + log);
        }
        finally
        {
            host.Kill(entireProcessTree: true);
            await host.WaitForExitAsync();
        }
    }

    private string HostDll => Path.Combine(HostDirectory!, "bin", "Release", "net10.0", "Host.dll");

    private async Task BuildAsync()
    {
        var dir = Path.Combine(work, "host");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "nuget.config"), $"""
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="{Feed}" />
                {(AdminKitFeed is null ? string.Empty : $"<add key=\"adminkit\" value=\"{AdminKitFeed}\" />")}
                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="local"><package pattern="ExperimentKit*" /></packageSource>
                {(AdminKitFeed is null ? string.Empty : "<packageSource key=\"adminkit\"><package pattern=\"AdminKit*\" /></packageSource>")}
                <packageSource key="nuget.org"><package pattern="*" /></packageSource>
              </packageSourceMapping>
            </configuration>
            """);
        await File.WriteAllTextAsync(Path.Combine(dir, "Host.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="ExperimentKit.AdminKit" Version="{TestVersion}" />
                <PackageReference Include="AdminKit" Version="{AdminKitVersion}" />
                {(AdminKitVersion.StartsWith("0.4.", StringComparison.Ordinal) ? string.Empty : $"<PackageReference Include=\"AdminKit.PostgreSql\" Version=\"{AdminKitVersion}\" />")}
              </ItemGroup>
            </Project>
            """);
        // The template uses the 2.x call UsePostgreSql; AdminKit 1.x names it UseNpgsql.
        var program = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "HostProgram.cs.txt"));
        if (!AdminKitVersion.StartsWith("2.", StringComparison.Ordinal))
        {
            program = program.Replace("o.UsePostgreSql(", "o.UseNpgsql(", StringComparison.Ordinal);
        }

        await File.WriteAllTextAsync(Path.Combine(dir, "Program.cs"), program);
        var build = await RunAsync(dir, "dotnet", ["build", "-c", "Release", "-nodeReuse:false", "--disable-build-servers"]);
        Assert.True(build.ExitCode == 0, build.Output);
        HostDirectory = dir;
    }

    private async Task<(int ExitCode, string Output)> RunAsync(string workingDirectory, string file, string[] args)
    {
        using var process = Process.Start(new ProcessStartInfo(file, args)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                ["NUGET_PACKAGES"] = Path.Combine(work, "packages"),
                ["DOTNET_NOLOGO"] = "true",
                ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true",
            },
        })!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(CommandTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"'{file} {string.Join(' ', args)}' ran longer than {CommandTimeout}.");
        }

        return (process.ExitCode, await output + await error);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static void CopySource(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (var dir in Directory.GetDirectories(from))
        {
            var name = Path.GetFileName(dir);
            if (name is not ("bin" or "obj"))
            {
                CopySource(dir, Path.Combine(to, name));
            }
        }
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ExperimentKit.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"ExperimentKit.slnx not found above {AppContext.BaseDirectory}."));
    }
}

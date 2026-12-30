using System;
using System.Linq;
using Fallout.Common;
using Fallout.Common.CI.GitHubActions;
using Fallout.Common.IO;
using Fallout.Solutions;
using Fallout.Common.Tooling;
using Fallout.Common.Tools.Coverlet;
using Fallout.Common.Tools.DotNet;
using Fallout.Common.Tools.GitVersion;
using Fallout.Common.Tools.ReportGenerator;
using Fallout.Common.Tools.SonarScanner;
using Fallout.Common.Utilities;
using Fallout.Common.Utilities.Collections;
using static Fallout.Common.Tools.DotNet.DotNetTasks;
using static Fallout.Common.Tools.ReportGenerator.ReportGeneratorTasks;
using static Fallout.Common.Tools.SonarScanner.SonarScannerTasks;
using static Serilog.Log;

class Build : FalloutBuild
{
    public static int Main() => Execute<Build>(x => x.Default);

    [Parameter("Configuration to build - Default is 'Debug' (local) or 'Release' (server)")]
    readonly Configuration Configuration = IsLocalBuild ? Configuration.Debug : Configuration.Release;

    GitHubActions GitHubActions => GitHubActions.Instance;

    string BranchSpec => GitHubActions?.Ref;

    string BuildNumber => GitHubActions?.RunNumber.ToString();

    [Parameter(
        "Set the URI specifying the location of the NuGet artifacts API, which is used to publish packages generated during the build process.")]
    readonly string NugetArtifactsApiUri = "https://api.nuget.org/v3/index.json";

    [Parameter("The API key used to push to the NuGet artifacts API. For nuget.org in CI, this is the short-lived key from NuGet Trusted Publishing (NuGet/login), not a stored secret.")]
    [Secret]
    readonly string NugetArtifactsApiKey;

    [Parameter("The key to use for scanning packages on GitHub")]
    [Secret]
    readonly string GitHubApiKey;

    [Parameter("The token used to authenticate with SonarCloud. Leave empty to skip SonarCloud analysis entirely.")]
    [Secret]
    readonly string SonarToken;

    // Defaults to the GitHub repository owner and "owner_repo", so no extra
    // dotnet-new parameters are required to opt in to SonarCloud analysis.
    string SonarOrganization => GitHubActions?.RepositoryOwner;

    string SonarProjectKey => GitHubActions?.Repository.Replace('/', '_');

    [Parameter("The URL of the SonarQube/SonarCloud server to analyze against.")]
    readonly string SonarHostUrl = "https://sonarcloud.io";

    bool UseSonarCloud => !string.IsNullOrWhiteSpace(SonarToken);

    [Solution(GenerateProjects = true)]
    readonly Solution Solution;

    [GitVersion(Framework = "net10.0", NoFetch = true, NoCache = true)]
    readonly GitVersion GitVersion;

    AbsolutePath ArtifactsDirectory => RootDirectory / "Artifacts";

    AbsolutePath TestResultsDirectory => RootDirectory / "TestResults";

    AbsolutePath CoverageResultsFile => TestResultsDirectory / "Cobertura.xml";

    [NuGetPackage("PackageGuard", "PackageGuard.dll")]
    Tool PackageGuard;

    [NuGetPackage("JetBrains.ReSharper.GlobalTools", "inspectcode.exe")]
    Tool InspectCode;

    // The .exe only runs on Windows. The package ships a shell script as the cross-platform entry point.
    [NuGetPackage("JetBrains.ReSharper.GlobalTools", "inspectcode.sh")]
    Tool InspectCodeUnix;

    string SemVer;

    Target CalculateNugetVersion => _ => _
        .Executes(() =>
        {
            SemVer = GitVersion.SemVer;
            if (IsPullRequest)
            {
                Information(
                    "Branch spec {branchspec} is a pull request. Adding build number {buildnumber}",
                    BranchSpec, BuildNumber);

                SemVer = string.Join('.', GitVersion.SemVer.Split('.').Take(3).Union(new[]
                {
                    BuildNumber
                }));
            }

            Information("SemVer = {semver}", SemVer);
        });

    Target Restore => _ => _
        .Executes(() =>
        {
            DotNetRestore(s => s
                .SetProjectFile(Solution)
                .EnableNoCache());
        });

    Target SonarBegin => _ => _
        .DependsOn(Restore)
        .OnlyWhenDynamic(() => UseSonarCloud)
        .Executes(() =>
        {
            Information("Starting SonarCloud analysis for project {ProjectKey}", SonarProjectKey);

            SonarScannerBegin(s => s
                .SetProjectKey(SonarProjectKey)
                .SetOrganization(SonarOrganization)
                .SetServer(SonarHostUrl)
                .SetToken(SonarToken)
                .SetVersion(GitVersion.SemVer)
                .SetGenericCoveragePaths(TestResultsDirectory / "reports" / "SonarQube.xml"));
        });

    Target Compile => _ => _
        .DependsOn(CalculateNugetVersion)
        .DependsOn(Restore)
        .DependsOn(SonarBegin)
        .Executes(() =>
        {
            ReportSummary(s => s
                .WhenNotNull(SemVer, (summary, semVer) => summary
                    .AddPair("Version", semVer)));

            DotNetBuild(s => s
                .SetProjectFile(Solution)
                .SetConfiguration(Configuration)
                .EnableNoLogo()
                .EnableNoRestore()
				.SetVersion(SemVer)
                .SetAssemblyVersion(GitVersion.AssemblySemVer)
                .SetFileVersion(GitVersion.AssemblySemFileVer)
                .SetInformationalVersion(GitVersion.InformationalVersion) );
        });

    Target RunInspectCode => _ => _
        .DependsOn(Compile)
        .Executes(() =>
        {
            var arguments = $"Redactly.slnx -o={ArtifactsDirectory / "CodeIssues.sarif"} --no-build --dotnetcoresdk=10.0.100";

            if (OperatingSystem.IsWindows())
            {
                InspectCode(arguments);
            }
            else
            {
                InspectCodeUnix(arguments);
            }
        });

    Target RunTests => _ => _
        .DependsOn(Compile, RunInspectCode)
        .Executes(() =>
        {
            TestResultsDirectory.CreateOrCleanDirectory();
            var project = Solution.GetProject("Redactly.Specs");

            DotNetTest(s => s
                // We run tests in debug mode so that Fluent Assertions can show the names of variables
                .SetConfiguration(Configuration.Debug)
                // To prevent the machine language to affect tests sensitive to the current thread's culture
                .SetProcessEnvironmentVariable("DOTNET_CLI_UI_LANGUAGE", "en-US")
                .SetDataCollector("XPlat Code Coverage")
                .SetCollectCoverage(true)
                .SetCoverletOutputFormat(CoverletOutputFormat.cobertura)
                .SetResultsDirectory(TestResultsDirectory)
                .SetProjectFile(project)
                .CombineWith(project.GetTargetFrameworks(),
                    (ss, framework) => ss
                        .SetFramework(framework)
                        .AddLoggers($"trx;LogFileName={framework}.trx")
                ));
        });

    Target ApiChecks => _ => _
        .DependsOn(Compile)
        .Executes(() =>
        {
            var project = Solution.GetProject("Redactly.ApiVerificationTests");

            DotNetTest(s => s
                .SetConfiguration(Configuration)
                .SetProcessEnvironmentVariable("DOTNET_CLI_UI_LANGUAGE", "en-US")
                .SetResultsDirectory(TestResultsDirectory)
                .SetProjectFile(project)
                .AddLoggers($"trx;LogFileName={project!.Name}.trx"));
        });

//#if (benchmarks)
    [Parameter("The filter that selects the benchmarks to run - Default is '*' (all benchmarks)")]
    readonly string BenchmarkFilter = "*";

    AbsolutePath BenchmarkResultsDirectory => ArtifactsDirectory / "Benchmarks";

    // Not part of the Default target on purpose. Benchmarks are slow and their results are meaningless on shared CI agents.
    Target RunBenchmarks => _ => _
        .Executes(() =>
        {
            DotNetRun(s => s
                .SetProjectFile(Solution.GetProject("Redactly.Benchmarks"))
                // BenchmarkDotNet refuses to run on non-optimized builds
                .SetConfiguration(Configuration.Release)
                .SetApplicationArguments("--filter", BenchmarkFilter, "--artifacts", BenchmarkResultsDirectory));

            Information("Benchmark results: {directory}", BenchmarkResultsDirectory / "results");
        });

//#endif
    AbsolutePath MutationResultsDirectory => ArtifactsDirectory / "Mutation";

    // Not part of the Default target on purpose. Mutation testing takes many times longer than running the tests.
    // Thresholds and the target framework are configured in stryker-config.json.
    Target RunMutationTests => _ => _
        .Executes(() =>
        {
            DotNet("tool restore", workingDirectory: RootDirectory);
            DotNet($"dotnet-stryker --output {MutationResultsDirectory}", workingDirectory: RootDirectory);

            Information("Mutation report: {directory}", MutationResultsDirectory / "reports");
        });

    Target ScanPackages => _ => _
        .DependsOn(Compile)
        .Executes(() =>
        {
            Environment.SetEnvironmentVariable("GITHUB_API_KEY", GitHubApiKey);
            PackageGuard($"--config-path={RootDirectory / ".packageguard" / "config.json"} --use-caching " +
                $"--report-risk {ArtifactsDirectory / "PackageRisk.sarif"} " +
                $"--sbom cyclonedx --sbom-output {ArtifactsDirectory / "bom.json"} " +
                $"{RootDirectory}");
        });

    Target GenerateCodeCoverageReport => _ => _
        .DependsOn(RunTests)
        .Executes(() =>
        {
            ReportGenerator(s => s
				.AddReports(TestResultsDirectory / "**/coverage.cobertura.xml")
                .AddReportTypes(ReportTypes.lcov, ReportTypes.Html, ReportTypes.SonarQube)
                .SetTargetDirectory(TestResultsDirectory / "reports")
                .AddFileFilters("-*.g.cs")
                // Reflectify adds its source code to the project, but has its own specs
                .AddFileFilters("-*Reflectify*"));

            string link = TestResultsDirectory / "reports" / "index.html";
            Information($"Code coverage report: \x1b]8;;file://{link.Replace('\\', '/')}\x1b\\{link}\x1b]8;;\x1b\\");
        });


    Target PreparePackageReadme => _ => _
        .Executes(() =>
        {
            var content = (RootDirectory / "README.md").ReadAllText();
            var sections = content.Split(["\n## "], StringSplitOptions.RemoveEmptyEntries);

            string[] headersToExclude =
            [
                "Planned",
                "Building",
                "Contributing",
                "Support the project",
                "You may also like",
                "License"
            ];

            // The first section contains the title and the badges
            var readmeContent = "## " + string.Join("\n## ", sections.Skip(1)
                .Where(section => !headersToExclude.Any(header => section.StartsWith(header, StringComparison.OrdinalIgnoreCase))));

            (ArtifactsDirectory / "Readme.md").WriteAllText(readmeContent);
        });

    Target SonarEnd => _ => _
        .DependsOn(RunTests, GenerateCodeCoverageReport, ApiChecks)
        .OnlyWhenDynamic(() => UseSonarCloud)
        .Executes(() =>
        {
            SonarScannerEnd(s => s
                .SetToken(SonarToken));
        });

    Target Pack => _ => _
        .DependsOn(ScanPackages)
        .DependsOn(PreparePackageReadme)
        .DependsOn(CalculateNugetVersion)
        .DependsOn(ApiChecks)
        .DependsOn(GenerateCodeCoverageReport)
        .DependsOn(SonarEnd)
        .Executes(() =>
        {
            ReportSummary(s => s
                .WhenNotNull(SemVer, (c, semVer) => c
                    .AddPair("Packed version", semVer)));

            // Because of limitations in the template package that was used to create this build script,
            // we need to rename the nuspec files back to .nuspec files.
            RootDirectory.GlobFiles("**/nuspec").ForEach(p =>
            {
                p.Rename(".nuspec", ExistsPolicy.FileOverwrite);
            });

            DotNetPack(s => s
                .SetProject(Solution.GetProject("Redactly"))
                .SetOutputDirectory(ArtifactsDirectory)
                .SetConfiguration(Configuration)
                .EnableNoBuild()
                .EnableNoLogo()
                .EnableNoRestore()
                .EnableContinuousIntegrationBuild() // Necessary for deterministic builds
                .SetVersion(SemVer));
        });

    // Restores the packed package from a local feed into a consumer project that targets the same frameworks
    // as the package, so that a package that only works on some of them is caught before it is published.
    Target SmokeTestPackage => _ => _
        .DependsOn(Pack)
        .Executes(() =>
        {
            var smokeTestDirectory = ArtifactsDirectory / "SmokeTest";
            smokeTestDirectory.CreateOrCleanDirectory();

            // Keep the repository's Directory.Build.* files (analyzers, warnings as errors) out of the consumer
            (smokeTestDirectory / "Directory.Build.props").WriteAllText("<Project />");
            (smokeTestDirectory / "Directory.Build.targets").WriteAllText("<Project />");

            (smokeTestDirectory / "nuget.config").WriteAllText($"""
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="local" value="{ArtifactsDirectory}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """);

            var frameworks = string.Join(';', Solution.GetProject("Redactly").GetTargetFrameworks());

            (smokeTestDirectory / "SmokeTest.csproj").WriteAllText($"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFrameworks>{frameworks}</TargetFrameworks>
                    <!-- Otherwise, MSBuild resolves framework references from the packages folder below this project -->
                    <DefaultItemExcludes>$(DefaultItemExcludes);packages/**</DefaultItemExcludes>
                    <LangVersion>latest</LangVersion>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Redactly" Version="{SemVer}" />
                  </ItemGroup>
                </Project>
                """);

            (smokeTestDirectory / "Consumer.cs").WriteAllText("""
                public static class Consumer
                {
                    public static object Create() => new Redactly.LogRedactionOptions();
                }
                """);

            DotNetBuild(s => s
                .SetProjectFile(smokeTestDirectory / "SmokeTest.csproj")
                .SetConfiguration(Configuration)
                .EnableNoLogo()
                // Don't let a previously restored version of the package hide a broken one
                .SetProcessEnvironmentVariable("NUGET_PACKAGES", smokeTestDirectory / "packages"));
        });


    Target Push => _ => _
        .DependsOn(Pack)
        .DependsOn(SmokeTestPackage)
        .OnlyWhenDynamic(() => IsTag)
        .ProceedAfterFailure()
        .Executes(() =>
        {
            var packages = ArtifactsDirectory.GlobFiles("*.nupkg");

            Assert.NotEmpty(packages);

            DotNetNuGetPush(s => s
                .SetApiKey(NugetArtifactsApiKey)
                .EnableSkipDuplicate()
                .SetSource(NugetArtifactsApiUri)
                .EnableNoSymbols()
                .CombineWith(packages,
                    (v, path) => v.SetTargetPath(path)));
        });

    Target Default => _ => _
		.DependsOn(Pack)
		.DependsOn(SmokeTestPackage)
        .DependsOn(Push);

    bool IsPullRequest => GitHubActions?.IsPullRequest ?? false;

    bool IsTag => BranchSpec != null && BranchSpec.Contains("refs/tags", StringComparison.OrdinalIgnoreCase);
}

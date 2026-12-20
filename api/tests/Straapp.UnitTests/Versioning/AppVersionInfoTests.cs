using System.Reflection;
using Straapp.Application.Versioning;

namespace Straapp.UnitTests.Versioning;

public class AppVersionInfoTests
{
    [Fact]
    public void Splits_version_and_commit()
    {
        var info = AppVersionInfo.Parse("1.2.3+abc1234", null);

        Assert.Equal(new AppVersionInfo("1.2.3", "abc1234", null), info);
    }

    [Fact]
    public void Shortens_a_full_commit_hash()
    {
        var info = AppVersionInfo.Parse("0.4.0+3b5a2654f1e0c7d9a8b6c5d4e3f2a1b0c9d8e7f6", null);

        Assert.Equal("0.4.0", info.Version);
        Assert.Equal("3b5a265", info.Commit);
    }

    [Theory]
    [InlineData("1.2.3")]
    [InlineData("1.2.3+")]
    public void Has_no_commit_when_the_build_did_not_know_it(string informationalVersion)
    {
        var info = AppVersionInfo.Parse(informationalVersion, null);

        Assert.Equal("1.2.3", info.Version);
        Assert.Null(info.Commit);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("+abc1234")]
    public void Falls_back_to_the_default_version(string? informationalVersion)
    {
        Assert.Equal(AppVersionInfo.DefaultVersion, AppVersionInfo.Parse(informationalVersion, null).Version);
    }

    [Fact]
    public void Reads_the_build_time_as_utc()
    {
        var info = AppVersionInfo.Parse("1.0.0", "2026-12-20T10:15:30Z");

        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 15, 30, TimeSpan.Zero), info.BuiltAt);
    }

    [Fact]
    public void Reads_a_build_time_with_an_offset()
    {
        var info = AppVersionInfo.Parse("1.0.0", "2026-12-20T11:15:30+01:00");

        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 15, 30, TimeSpan.Zero), info.BuiltAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a date")]
    public void Has_no_build_time_when_it_is_missing_or_invalid(string? buildTimestamp)
    {
        Assert.Null(AppVersionInfo.Parse("1.0.0", buildTimestamp).BuiltAt);
    }

    [Fact]
    public void Reads_the_version_stamped_from_the_VERSION_file()
    {
        // The test project is built with the same Directory.Build.props as the API. The Docker build has
        // no VERSION file in its context and runs the tests without a version, so there it is 0.0.0.
        var versionFile = FindVersionFile();
        var expected = versionFile is null ? AppVersionInfo.DefaultVersion : File.ReadAllText(versionFile).Trim();

        var info = AppVersionInfo.FromAssembly(Assembly.GetExecutingAssembly());

        Assert.Equal(expected, info.Version);
    }

    /// <summary>The file Directory.Build.props reads: VERSION next to the api/ folder, if it is there.</summary>
    private static string? FindVersionFile()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
            {
                var file = Path.Combine(dir.FullName, "..", "VERSION");
                return File.Exists(file) ? file : null;
            }
        }

        return null;
    }
}

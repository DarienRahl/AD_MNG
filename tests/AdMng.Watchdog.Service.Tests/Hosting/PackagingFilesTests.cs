using System.Text.RegularExpressions;
using AdMng.Watchdog.Contracts.Api;
using AdMng.Watchdog.Core.Formatting;
using AdMng.Watchdog.Service.Hosting;
using AdMng.Watchdog.Service.Secrets;
using AdMng.Watchdog.Service.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace AdMng.Watchdog.Service.Tests.Hosting;

/// <summary>The shipped Linux package tree (packaging/admng-watchdog) agrees with the code and the design (stage B design
/// 11–14, 16): unit settings the service relies on, exit codes, paths, users, the shipped configuration.</summary>
public sealed partial class PackagingFilesTests
{
    private const string Package = "packaging/admng-watchdog/";
    private const string OpenWec = "packaging/admng-openwec/";

    [Fact]
    public void ShippedConfiguration_BindsToTheLinuxDefaults_AndFailsCheckConfigUntilTheSidsAreReplaced()
    {
        var options = Bind(RepositoryFiles.ReadAllText(Package + "etc/appsettings.json"));

        Assert.Equal(ServiceOptions.DefaultLinuxDataDirectory, options.DataDirectory);
        Assert.Equal(CertificateOptions.DefaultLinuxPath, options.Hosting.Certificate.Path);
        Assert.Equal(CertificateOptions.DefaultLinuxKeyPath, options.Hosting.Certificate.KeyPath);
        Assert.Equal("https://admng-wd.contoso.com:8443", options.Hosting.Urls);
        Assert.Equal(["10.0.20.0/24"], options.Hosting.AllowedRemoteSubnets);
        Assert.Equal(1095, options.Retention.MinEventsDays);
        Assert.Equal(KerberosBootstrapOptions.DefaultKeytabStatusFile, options.Kerberos.KeytabStatusFile);
        Assert.Equal("CONTOSO.COM", options.Kerberos.Realm);

        var issues = ServiceOptionsValidator.Validate(options, "Production");
        var placeholder = Assert.Single(issues, i => i.Code == "placeholderSid");
        Assert.Equal(IssueSeverity.Error, placeholder.Severity);
        Assert.StartsWith("Replace the role group SIDs", placeholder.Message, StringComparison.Ordinal);

        var replaced = Bind(RepositoryFiles.ReadAllText(Package + "etc/appsettings.json")
            .Replace(ServiceOptionsValidator.PlaceholderSid, "S-1-5-21-1004336348-1177238915-682003330-1105", StringComparison.Ordinal));
        Assert.DoesNotContain(ServiceOptionsValidator.Validate(replaced, "Production"), i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public void ServiceUnit_CarriesWhatTheServiceReliesOn()
    {
        var unit = Unit("admng-watchdog.service");

        Assert.Equal("notify", Single(unit, "Type"));
        Assert.Equal("main", Single(unit, "NotifyAccess"));
        Assert.Equal("120s", Single(unit, "WatchdogSec"));
        Assert.Equal("0", Single(unit, "StartLimitIntervalSec"));
        Assert.Equal("on-failure", Single(unit, "Restart"));
        Assert.Equal("0077", Single(unit, "UMask"));
        Assert.Equal("0", Single(unit, "LimitCORE"));
        Assert.Equal("admng-watchdog", Single(unit, "User"));
        Assert.Equal("admng-keytab", Single(unit, "SupplementaryGroups"));
        Assert.Equal("admng-watchdog-failed.service", Single(unit, "OnFailure"));
        Assert.Equal("/usr/lib/admng-watchdog/AdMng.Watchdog --contentRoot /usr/lib/admng-watchdog", Single(unit, "ExecStart"));
        Assert.Equal(DataProtectionMasterKey.CredentialName + ":/etc/admng-watchdog/credentials/dp-key.cred", Single(unit, "LoadCredentialEncrypted"));
        Assert.Equal("ConditionPathExists=" + KerberosBootstrapOptions.DefaultKeytabPath, unit.Single(l => l.StartsWith("ConditionPathExists=", StringComparison.Ordinal)));
        Assert.Contains("Environment=KRB5_KTNAME=FILE:" + KerberosBootstrapOptions.DefaultKeytabPath, unit);
        Assert.Contains("Environment=ASPNETCORE_ENVIRONMENT=Production", unit);
        Assert.Equal("admng-watchdog", Single(unit, "StateDirectory"));
        Assert.Equal(ServiceOptions.DefaultLinuxDataDirectory, "/var/lib/" + Single(unit, "StateDirectory"));
    }

    /// <summary>Every start-up exit code that needs a human (and systemd's 243/CREDENTIALS) stops the restarts.</summary>
    [Fact]
    public void ServiceUnit_StopsRestarting_OnExactlyTheHumanExitCodes()
    {
        int[] expected =
        [
            StartupExitCodes.InvalidSettings, StartupExitCodes.Migration, StartupExitCodes.Certificate, StartupExitCodes.DataDirectory,
            StartupExitCodes.BootstrapFile, StartupExitCodes.DevelopmentAuthentication, StartupExitCodes.PrivilegedServiceAccount,
            StartupExitCodes.MissingCredential, StartupExitCodes.Keytab, 243,
        ];

        var codes = Single(Unit("admng-watchdog.service"), "RestartPreventExitStatus").Split(' ').Select(int.Parse);

        Assert.Equal(expected, codes);
        Assert.DoesNotContain(StartupExitCodes.Fatal, codes);
    }

    [Fact]
    public void FailedUnit_LogsAtCrit()
    {
        var unit = Unit("admng-watchdog-failed.service");

        Assert.Equal("oneshot", Single(unit, "Type"));
        Assert.Contains("--priority=crit", Single(unit, "ExecStart"), StringComparison.Ordinal);
    }

    [Fact]
    public void SysusersAndTmpfiles_CreateTheUsersAndFoldersOfSection11()
    {
        var sysusers = Lines(Package + "sysusers.d/admng-watchdog.conf");
        var tmpfiles = Lines(Package + "tmpfiles.d/admng-watchdog.conf");

        Assert.Equal(
            ["u admng-watchdog - \"Sternik Watchdog\" /var/lib/admng-watchdog /usr/sbin/nologin", "g admng-keytab -", "m admng-watchdog admng-keytab", "m openwec admng-keytab"],
            sysusers);
        Assert.Contains("d " + ServiceOptions.DefaultLinuxDataDirectory + " 0700 admng-watchdog admng-watchdog -", tmpfiles);
        Assert.Contains("d /var/lib/admng-watchdog/keys 0700 admng-watchdog admng-watchdog -", tmpfiles);
        Assert.Contains("d /var/lib/admng-watchdog/backup 0700 admng-watchdog admng-watchdog -", tmpfiles);
        Assert.Contains("d /var/lib/admng-watchdog-keytab 0750 root admng-watchdog -", tmpfiles);
        Assert.Contains("z " + KerberosBootstrapOptions.DefaultKeytabPath + " 0640 root admng-keytab -", tmpfiles);
    }

    [Fact]
    public void MaintainerScripts_UseThePathsOfTheCode()
    {
        var functions = RepositoryFiles.ReadAllText(Package + "bin/admng-watchdog-functions");
        var postrm = RepositoryFiles.ReadAllText(Package + "debian/postrm");

        Assert.Contains("ADMNG_VARIANT=\"$ADMNG_ETC/dp-key.variant\"", functions, StringComparison.Ordinal);
        Assert.Equal("/etc/admng-watchdog/dp-key.variant", DataProtectionKeySource.DefaultVariantFile);
        Assert.Equal("/etc/admng-watchdog/appsettings.json", ConfigurationSetup.LinuxBootstrapFilePath);
        Assert.Contains("ADMNG_DEFAULT_CRT=\"$ADMNG_ETC/tls/admng-wd.crt\"", functions, StringComparison.Ordinal);
        Assert.Equal("/etc/admng-watchdog/tls/admng-wd.crt", CertificateOptions.DefaultLinuxPath);
        Assert.Contains("--with-key=host+tpm2 --tpm2-pcrs=", functions, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"systemd-creds encrypt[^\n]*--with-key=auto"), functions);
        Assert.Contains(HostCredentialKeys.Tpm2Host, functions, StringComparison.Ordinal);
        // Purge never deletes the history (ADR-0008).
        var purge = postrm[postrm.IndexOf("purge)", StringComparison.Ordinal)..];
        Assert.Contains("rm -rf /etc/admng-watchdog /var/lib/admng-watchdog-keytab /run/admng-watchdog", purge, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"rm -rf[^\n]*/var/lib/admng-watchdog(\s|$)"), purge);
    }

    /// <summary>
    /// The package and its units name the service "Sternik Watchdog" (docs/dev/rename-sternik-ad.md, RN-D12): what
    /// <c>apt show</c> and <c>systemctl status</c> print. The long description ends with where the service runs and keeps
    /// its history – the transition line of RN-D9 went before 1.0.0 (the owner's decision of 2026-12-08). The names stay:
    /// the package, the units, the user, the paths.
    /// </summary>
    [Fact]
    public void ThePackageAndItsUnits_NameTheService()
    {
        var control = RepositoryFiles.ReadAllText(Package + "debian/control.in").ReplaceLineEndings("\n");
        var description = control[control.IndexOf("Description: ", StringComparison.Ordinal)..].TrimEnd('\n').Split('\n');

        Assert.Contains("Package: admng-watchdog\n", control, StringComparison.Ordinal);
        Assert.Equal("Description: Sternik Watchdog - Active Directory change monitor", description[0]);
        Assert.Contains(" Microsoft Teams or webhook. The HTTPS + Kerberos API is used by Sternik AD.", description);
        Assert.Equal(" admng-watchdog; its history is kept in /var/lib/admng-watchdog.", description[^1]);
        Assert.Equal("Sternik Watchdog for Debian", Lines(Package + "debian/README.Debian")[0]);
        Assert.Contains("Upstream-Name: Sternik Watchdog", Lines(Package + "debian/copyright"));
        foreach (var (unit, what) in new[]
        {
            ("admng-watchdog.service", "Active Directory change monitor"),
            ("admng-watchdog-failed.service", "report that admng-watchdog.service has stopped"),
            ("admng-watchdog-keytab.service", "rotate the ADMNG-WD$ password and keytab (when older than 30 days)"),
            ("admng-wec-rotate.service", "rotate and clean up OpenWEC output files"),
        })
        {
            Assert.Equal("Sternik Watchdog - " + what, Single(Unit(unit), "Description"));
        }
    }

    /// <summary>
    /// RN-D11: the crit line of a stopped service names it – the same words as the planned stop e-mail of design 12.1
    /// (<c>Email.ServiceStopped</c>); the identifier and the priority monitoring matches on stay.
    /// </summary>
    [Fact]
    public void FailedUnit_LogsTheStopTextOfTheNotifications()
    {
        var execStart = Single(Unit("admng-watchdog-failed.service"), "ExecStart");

        Assert.Equal("Sternik Watchdog zatrzymany – sprawdź systemctl status admng-watchdog", NotificationText.Polish.Get("Email.ServiceStopped"));
        Assert.Equal(
            "/usr/bin/systemd-cat --identifier=admng-watchdog --priority=crit /usr/bin/echo \"" + NotificationText.Polish.Get("Email.ServiceStopped") + "\"",
            execStart);
    }

    /// <summary>
    /// The package <c>admng-openwec</c> and its unit name the service it collects events for, "Sternik Watchdog", like
    /// <see cref="ThePackageAndItsUnits_NameTheService"/> (the owner's decision of 2026-12-08: no packaging text of 1.0.0
    /// names the service by an earlier name). The names stay: the package, the unit <c>openwecd.service</c>, the user
    /// <c>openwec</c>, and the conffile <c>/etc/openwec.conf.toml</c> byte for byte (<see cref="TheConffiles_AreTheShippedOnes"/>).
    /// </summary>
    [Fact]
    public void TheOpenWecPackage_NamesTheServiceItCollectsFor()
    {
        var control = RepositoryFiles.ReadAllText(OpenWec + "debian/control.in").ReplaceLineEndings("\n");
        var description = control[control.IndexOf("Description: ", StringComparison.Ordinal)..].TrimEnd('\n').Split('\n');

        Assert.Contains("Package: admng-openwec\n", control, StringComparison.Ordinal);
        Assert.Equal("Description: OpenWEC Windows Event Collector for Sternik Watchdog", description[0]);
        Assert.Contains("Sternik Watchdog reads.", string.Join(' ', description.Select(l => l.Trim())), StringComparison.Ordinal);
        Assert.Equal("admng-openwec for Sternik Watchdog", Lines(OpenWec + "debian/README.Debian")[0]);
        Assert.Equal("OpenWEC Windows Event Collector for Sternik Watchdog", Single(Lines(OpenWec + "systemd/openwecd.service"), "Description"));
        Assert.StartsWith("# OpenWEC collector of Sternik Watchdog ", RepositoryFiles.ReadAllText(OpenWec + "systemd/openwecd.service"), StringComparison.Ordinal);
        Assert.StartsWith("# Example of the OpenWEC subscription of Sternik Watchdog ",
            RepositoryFiles.ReadAllText(OpenWec + "share/admng-dc-security.toml.example"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The texts of a package that changed name the service under a new Debian revision (docs/dev/rename-sternik-ad.md,
    /// RN-D12): one version is one package. The build script fills the newest changelog entry (<c>@VERSION@</c>) with its
    /// default revision, and every older entry keeps the revision it was built as, one entry per revision – so the shipped
    /// changelog, <c>apt changelog</c> and the download table of the release notes (tools/release/notes.py reads the same
    /// line of the script) agree.
    /// </summary>
    [Fact]
    public void TheOpenWecChangelog_EndsAtTheRevisionTheScriptBuilds()
    {
        var script = RepositoryFiles.ReadAllText("tools/packaging/build-openwec-deb.sh").ReplaceLineEndings("\n");
        var revision = int.Parse(Regex.Match(script, @"^revision=(\d+)$", RegexOptions.Multiline).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var headers = Lines(OpenWec + "debian/changelog").Where(l => l.StartsWith("admng-openwec (", StringComparison.Ordinal)).ToList();

        Assert.Equal("admng-openwec (@VERSION@) stable; urgency=medium", headers[0]);
        var older = headers.Skip(1)
            .Select(h => Regex.Match(h, @"^admng-openwec \(@VERSION_NOREV@-(\d+)@SUFFIX@\) stable; urgency=medium$"))
            .Select(m => m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1)
            .ToList();
        Assert.Equal(Enumerable.Range(1, revision - 1).Reverse(), older);
    }

    /// <summary>
    /// No text of either package names the service, or the program, by an old name (RN-D12; the owner's decision of
    /// 2026-12-08) – descriptions, units, the wrapper's messages, comments. Kept on purpose: the conffiles, byte for byte
    /// (<see cref="TheConffiles_AreTheShippedOnes"/>), the old changelog entries, and the repository named as the repository
    /// or the copyright holder (RN-Q4; the maintainer address is the owner's to change, RN-Q11). The changelog is not
    /// read here: the names check of tools/docs/check_docs.py holds its entries of 1.0.0 and later to the rule, keeps
    /// the older ones as history, and runs in release.sh before a release's entry is committed.
    /// </summary>
    [Theory]
    [InlineData(Package, 20)]
    [InlineData(OpenWec, 11)]
    public void NoTextOfThePackage_NamesAnOldName(string package, int atLeast)
    {
        var conffiles = ConffileSources().Values.ToHashSet(StringComparer.Ordinal);
        var root = RepositoryFiles.Path(package);
        var files = System.IO.Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => package + Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => file != package + "debian/changelog" && !conffiles.Contains(file))
            .ToList();

        var found = files
            .SelectMany(file => OldNamesIn(file)
                .Where(m => !KeptInThePackage(file, m.Name, m.Line))
                .Select(m => $"{file}: {m.Name}"))
            .ToList();

        Assert.True(files.Count >= atLeast, $"{files.Count} files");
        Assert.Equal([], found);
    }

    /// <summary>
    /// The exceptions of <see cref="NoTextOfThePackage_NamesAnOldName"/> hold only on their own lines: an old name added
    /// anywhere else in the same files – the long description, the README – is reported.
    /// </summary>
    [Theory]
    [InlineData("admng-watchdog/debian/control.in", " Formerly AdMng Watchdog.", false)]
    [InlineData("admng-watchdog/debian/control.in", "Maintainer: AD_MNG contributors <admng-watchdog@contoso.com>", true)]
    [InlineData("admng-watchdog/debian/copyright", "Source: https://github.com/DarienRahl/AD_MNG", true)]
    [InlineData("admng-watchdog/debian/copyright", "Copyright: 2025-2026 AD_MNG contributors", true)]
    [InlineData("admng-watchdog/debian/README.Debian", "instructions docs/WATCHDOG-LINUX.md of the AD_MNG repository (in Polish).", true)]
    [InlineData("admng-watchdog/debian/control.in", " AdMng Watchdog watches Active Directory changes.", false)]
    [InlineData("admng-watchdog/debian/control.in", " Formerly AdMng Watchdog, used by AD_MNG.", false)]
    [InlineData("admng-watchdog/debian/control.in", " The HTTPS + Kerberos API is used by AD_MNG.", false)]
    [InlineData("admng-watchdog/debian/control.in", " Written by AD_MNG contributors.", false)]
    [InlineData("admng-watchdog/debian/copyright", "Comment: packaged by AD_MNG contributors", false)]
    [InlineData("admng-watchdog/debian/README.Debian", "Formerly AdMng Watchdog.", false)]
    [InlineData("admng-watchdog/debian/copyright", "Upstream-Name: AD_MNG", false)]
    [InlineData("admng-watchdog/systemd/admng-watchdog.service", " Formerly AdMng Watchdog.", false)]
    [InlineData("admng-openwec/debian/control.in", "Maintainer: AD_MNG contributors <admng-watchdog@contoso.com>", true)]
    [InlineData("admng-openwec/debian/copyright", "Copyright: AD_MNG contributors", true)]
    [InlineData("admng-openwec/debian/copyright", " Complete corresponding source: the release of the AD_MNG repository that", true)]
    [InlineData("admng-openwec/debian/README.Debian", "Full instructions: docs/WATCHDOG-LINUX.md of the AD_MNG repository (chapter 4).", true)]
    [InlineData("admng-openwec/debian/control.in", "Description: OpenWEC Windows Event Collector for AdMng Watchdog", false)]
    [InlineData("admng-openwec/debian/README.Debian", "admng-openwec for AdMng Watchdog", false)]
    [InlineData("admng-openwec/debian/copyright", " process (openwecd) and is not linked into AdMng Watchdog.", false)]
    [InlineData("admng-openwec/debian/copyright", " Complete corresponding source: the release of AD_MNG that ships this package", false)]
    [InlineData("admng-openwec/systemd/openwecd.service", "# OpenWEC collector of AdMng Watchdog", false)]
    public void TheKeptOldNames_AreKeptOnlyOnTheirOwnLines(string file, string line, bool kept)
    {
        var names = OldName().Matches(line).Select(m => string.Join(' ', m.Value.Split())).ToList();

        Assert.NotEmpty(names);
        Assert.Equal(kept, names.All(name => KeptInThePackage("packaging/" + file, name, line)));
    }

    /// <summary>
    /// The conffiles are the shipped ones, byte for byte (docs/dev/rename-sternik-ad.md, RN-D12): an administrator edits them
    /// (<c>SASL_SECPROPS</c>, <c>MAX_UNCONSUMED_*</c>), and any change of a conffile they edited makes dpkg ask on upgrade – a
    /// non-interactive upgrade fails and <c>unattended-upgrades</c> skips the package. So their comments keep "AdMng Watchdog",
    /// and a change is always deliberate: update the hash here together with a line in the release notes.
    /// </summary>
    [Fact]
    public void TheConffiles_AreTheShippedOnes()
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["packaging/admng-watchdog/etc/appsettings.json"] = "e0ecea4905209f3845a60cd599a122eebba8fa1996b25e114a0632d44f61fd88",
            ["packaging/admng-watchdog/etc/krb5.conf"] = "4adda1ab9311f2bc97b3e57b0eb73ec245bc28a57867bcebbb952d176a7555be",
            ["packaging/admng-watchdog/etc/ldap.conf"] = "973dbf1c219deb894ac4a62bbedf43ea311b20bdb2a20ccc9d13fd27446079fd",
            ["packaging/admng-watchdog/etc/smb-client.conf"] = "ca6870ba8b43e02b700066273a61328ff88d1da1f12c8ee4be78ba00c161f512",
            ["packaging/admng-watchdog/default/admng-wec-rotate"] = "d47754e71c3bf2bd99b8cd628aada4fe7b4570de842797b414d44ec8ccd7d9e7",
            ["packaging/admng-openwec/etc/openwec.conf.toml"] = "fa80ad2bd55a57d433e4e07264990e0af159450f08f2928ea497750f59971c14",
        };

        var sources = ConffileSources();
        var actual = sources.Values.ToDictionary(
            file => file,
            file => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(RepositoryFiles.Path(file)))),
            StringComparer.Ordinal);

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        Assert.All(expected, e => Assert.True(actual[e.Key] == e.Value, $"{e.Key} changed: a conffile change makes dpkg ask on upgrade (RN-D12)"));
    }

    /// <summary>The source file of every conffile both packages list (<c>debian/conffiles</c>), as the build scripts install them.</summary>
    private static Dictionary<string, string> ConffileSources()
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (package, prefix) in new[] { ("packaging/admng-watchdog/", "/etc/admng-watchdog/"), ("packaging/admng-openwec/", "/etc/") })
        {
            foreach (var conffile in Lines(package + "debian/conffiles"))
            {
                sources[conffile] = conffile == "/etc/default/admng-wec-rotate"
                    ? package + "default/admng-wec-rotate"
                    : package + "etc/" + conffile[prefix.Length..];
            }
        }

        return sources;
    }

    /// <summary>
    /// The old names the packages keep, each on its own kind of line only: "AD_MNG" in the maintainer line (RN-Q11), in the
    /// source address and the copyright holder of <c>debian/copyright</c> and where <c>README.Debian</c> or the copyright
    /// comment of <c>admng-openwec</c> points to the repository (RN-Q4). The service's old name is no longer one of them:
    /// the transition line of RN-D9 went before 1.0.0, and <c>admng-openwec</c>'s texts were renamed in its revision 2.
    /// </summary>
    private static bool KeptInThePackage(string file, string name, string line) =>
        (name, file[(file.IndexOf('/', "packaging/".Length) + 1)..]) switch
        {
            ("AD_MNG", "debian/control.in") => line.StartsWith("Maintainer: AD_MNG contributors <", StringComparison.Ordinal),
            ("AD_MNG", "debian/copyright") => line == "Source: https://github.com/DarienRahl/AD_MNG"
                || (line.StartsWith("Copyright: ", StringComparison.Ordinal) && line.EndsWith(" AD_MNG contributors", StringComparison.Ordinal))
                || line.Contains(" of the AD_MNG repository", StringComparison.Ordinal),
            ("AD_MNG", "debian/README.Debian") => line.Contains(" of the AD_MNG repository", StringComparison.Ordinal),
            _ => false,
        };

    /// <summary>The old names in a file, each with the line it starts on.</summary>
    private static IEnumerable<(string Name, string Line)> OldNamesIn(string file)
    {
        var text = RepositoryFiles.ReadAllText(file).ReplaceLineEndings("\n");
        foreach (Match m in OldName().Matches(text))
        {
            var start = m.Index == 0 ? 0 : text.LastIndexOf('\n', m.Index - 1) + 1;
            var end = text.IndexOf('\n', m.Index);
            yield return (string.Join(' ', m.Value.Split()), text[start..(end < 0 ? text.Length : end)]);
        }
    }

    /// <summary>The example ruleset equals the instructions' (3.3) byte for byte (design 16).</summary>
    [Fact]
    public void NftablesExample_EqualsTheInstructions()
    {
        // Line endings normalised: a Windows checkout (core.autocrlf) converts both files alike.
        var instructions = RepositoryFiles.ReadAllText("docs/WATCHDOG-LINUX.md").ReplaceLineEndings("\n");
        var block = NftBlock().Match(instructions);

        Assert.True(block.Success);
        Assert.Equal(block.Groups[1].Value + "\n", RepositoryFiles.ReadAllText(Package + "nftables/admng-watchdog.nft").ReplaceLineEndings("\n"));
    }

    private static ServiceOptions Bind(string json)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        var configuration = new ConfigurationBuilder().AddJsonStream(stream).Build();
        return configuration.GetSection(ServiceOptions.SectionName).Get<ServiceOptions>()!;
    }

    private static List<string> Unit(string name) => Lines(Package + "systemd/" + name);

    private static List<string> Lines(string path) =>
        [.. RepositoryFiles.ReadAllText(path).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && !l.StartsWith('#'))];

    private static string Single(IEnumerable<string> unit, string key) =>
        unit.Single(l => l.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];

    [GeneratedRegex("cat > /etc/nftables.conf <<'EOF'\n(.*?)\nEOF\n", RegexOptions.Singleline)]
    private static partial Regex NftBlock();

    /// <summary>
    /// The old names as G1 of the rename note finds them (a name split by a line break and a comment marker too): "AD Manager"
    /// with its Polish endings, "AdMng Watchdog", "AD Watchdog", "ADManager" and "AD_MNG" – never the identifiers
    /// <c>admng-watchdog</c> or <c>ADMNG-WD$</c>.
    /// </summary>
    [GeneratedRegex(@"AD(?:[ \t]|\n[ \t]*(?:///?|#|>|\*|--)?[ \t]*)+Manager\w*|AdMng(?:[ \t]|\n[ \t]*(?:///?|#|>|\*|--)?[ \t]*)+Watchdog"
        + @"|AD(?:[ \t]|\n[ \t]*(?:///?|#|>|\*|--)?[ \t]*)+Watchdog|ADManager\b|\bAD_MNG\b", RegexOptions.CultureInvariant)]
    private static partial Regex OldName();
}

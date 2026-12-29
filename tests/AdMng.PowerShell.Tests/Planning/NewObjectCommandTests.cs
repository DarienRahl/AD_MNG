using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Model;
using AdMng.Core.PowerShell;
using AdMng.PowerShell.Tests.Reading;
using AdMng.Testing;

namespace AdMng.PowerShell.Tests.Planning;

/// <summary>
/// The commands that create objects and reset passwords through the pending plan (R2b, docs/dev/r2b-powershell-create.md 3)
/// over the fake directory: each adds its operations and writes nothing; a password is taken only as a SecureString and is
/// never written anywhere.
/// </summary>
public sealed class NewObjectCommandTests
{
    private const string Secret = "Zx9!TajneHaslo";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A SecureString of <see cref="Secret"/>, made without a literal in the line that uses it.</summary>
    private static string SecureLine(string variable = "p") =>
        $"${variable} = ConvertTo-SecureString -String '{Secret}' -AsPlainText -Force; ";

    private static void NoWrites(PlanHarness harness) => Assert.Empty(harness.Directory.Writes);

    private static NewObjectOperation Created(PlanHarness harness, string name) =>
        Assert.IsType<NewObjectOperation>(Assert.Single(harness.Changes.Snapshot().Single(c => c.Target.Name == name).Operations));

    private static PendingChange Entry(PlanHarness harness, string name) => harness.Changes.Snapshot().Single(c => c.Target.Name == name);

    private static string? Value(NewObjectOperation operation, string attribute) =>
        operation.Attributes.SingleOrDefault(a => a.Attribute == attribute)?.Values.Single();

    private static (string Change, string Before, string After)[] Rows(ScriptResult result) =>
        [.. result.Objects.Select(o => ((string)o.Properties["Change"].Value, (string)o.Properties["Before"].Value, (string)o.Properties["After"].Value))];

    /// <summary>The containers the new organizational units of these tests are created in have permissions to read.</summary>
    private static void Protectable(FakeDirectoryBuilder builder, SampleCompany company) =>
        builder.SetDefaultDacls(builder.DomainDn, company.CompanyOu, company.EmployeesOu, company.GroupsOu, company.ItOu);

    /// <summary>Every place a script can read back an error from: the streams and <c>$Error</c>.</summary>
    private static string ErrorDump =>
        "; $Error | ForEach-Object { $_.ToString(); $_.Exception.Message; $_.TargetObject; $_.CategoryInfo.ToString(); "
        + "($_ | Format-List * -Force | Out-String); ($_ | Out-String) }";

    // ------------------------------------------------------------------ New-AdmUser

    [Fact]
    public async Task A_new_user_gets_the_values_of_its_parameters_and_the_defaults()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;

        var result = await harness.RunAsync($$"""
            New-AdmUser -Name 'Jan Nowak' -SamAccountName jnowak -UserPrincipalName jnowak@contoso.test -GivenName Jan -Surname Nowak `
                -Initials JN -DisplayName 'Nowak Jan' -Description 'Praktykant' -EmailAddress jan.nowak@contoso.test -Title Technik `
                -Department IT -Company Contoso -Office 'B 2' -OfficePhone '22 100' -MobilePhone '600 100 200' -EmployeeID E7 -EmployeeNumber 7 `
                -Manager jan.kowalski -Path '{{company.ItOu}}' -OtherAttributes @{ wWWHomePage = 'https://contoso.test'; otherTelephone = '1', '2' }
            """);

        Assert.Equal(string.Empty, result.Errors);
        var entry = Entry(harness, "Jan Nowak");
        Assert.Equal($"CN=Jan Nowak,{company.ItOu}", entry.Target.DistinguishedName);
        Assert.Equal(ObjectKind.User, entry.Target.Kind);
        Assert.NotEqual(Guid.Empty, entry.Target.ObjectGuid);
        var user = Created(harness, "Jan Nowak");
        Assert.Equal("jnowak", Value(user, Attr.SamAccountName));
        Assert.Equal("jnowak@contoso.test", Value(user, Attr.UserPrincipalName));
        Assert.Equal("Nowak Jan", Value(user, Attr.DisplayName));
        Assert.Equal("B 2", Value(user, Attr.Office));
        Assert.Equal("22 100", Value(user, Attr.TelephoneNumber));
        Assert.Equal("E7", Value(user, Attr.EmployeeId));
        Assert.Equal(company.JanKowalski, Value(user, Attr.Manager), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["1", "2"], user.Attributes.Single(a => a.Attribute == "otherTelephone").Values);
        // No password: the account is created disabled.
        Assert.Equal(new NewAccountSettings(null, Enabled: false, ChangeAtLogon: false), user.Account);
        Assert.Equal(("New user", string.Empty, company.ItOu), Rows(result)[0]);
        Assert.Contains(("Account", string.Empty, "disabled"), Rows(result));
        Assert.Contains(("manager", string.Empty, company.JanKowalski), Rows(result));
        Assert.All(result.Texts("DistinguishedName"), dn => Assert.Equal(entry.Target.DistinguishedName, dn));
        NoWrites(harness);
    }

    [Fact]
    public async Task A_new_user_without_more_has_its_name_as_logon_name_in_the_Users_container()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("New-AdmUser jnowak");

        Assert.Equal(string.Empty, result.Errors);
        var entry = Entry(harness, "jnowak");
        Assert.Equal($"CN=jnowak,{harness.Builder.UsersDn}", entry.Target.DistinguishedName);
        var user = Created(harness, "jnowak");
        Assert.Equal([Attr.SamAccountName], user.Attributes.Select(a => a.Attribute));
        Assert.Equal("jnowak", Value(user, Attr.SamAccountName));
    }

    [Theory]
    [InlineData("-AccountPassword $p", 0, false, true)]
    [InlineData("-AccountPassword $p -Enabled $true -ChangePasswordAtLogon $false", 0, true, false)]
    [InlineData("-GeneratePassword", 16, false, true)]
    [InlineData("-GeneratePassword -PasswordLength 24 -Enabled $true", 24, true, true)]
    public async Task A_password_is_typed_or_generated_and_shown_only_as_such(string parameters, int length, bool enabled, bool change)
    {
        await using var harness = await PlanHarness.CreateAsync();
        var typed = length == 0;

        var items = await TestSessions.RunAsync(harness.Session, SecureLine() + $"New-AdmUser jnowak {parameters}");

        var account = Created(harness, "jnowak").Account!;
        Assert.Equal((enabled, change), (account.Enabled, account.ChangeAtLogon));
        Assert.Equal(!typed, account.Password!.IsGenerated);
        Assert.Equal(length, account.Password.Length);
        Assert.Equal(typed ? Secret : null, account.Password.Reveal());
        var text = TestSessions.Text(items);
        Assert.Contains(typed ? "typed" : "generated", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Zx9!", text, StringComparison.Ordinal);
        Assert.Equal(string.Empty, TestSessions.Text(items, PowerShellStream.Error));
        NoWrites(harness);
    }

    [Theory]
    [InlineData("New-AdmUser jnowak -AccountPassword 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("New-AdmUser jnowak -AccountPass 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("New-AdmUser jnowak -A 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -N 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("New-AdmUser jnowak -Password 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("New-AdmUser jnowak -AccountPassword:'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("New-AdmUser jnowak 'Zx9!TajneHaslo'", "no further positional argument")]
    [InlineData("New-AdmUser jnowak -GeneratePassword 'Zx9!TajneHaslo'", "no further positional argument")]
    [InlineData("'Name,AccountPassword', 'jnowak,Zx9!TajneHaslo' | ConvertFrom-Csv | New-AdmUser", "takes only a SecureString")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -NewPassword 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -Password 'Zx9!TajneHaslo'", "takes only a SecureString")]
    [InlineData("Set-AdmAccountPassword jan.kowalski 'Zx9!TajneHaslo'", "no further positional argument")]
    [InlineData("'jan.kowalski' | Set-AdmAccountPassword -NewPassword 'Zx9!TajneHaslo'", "takes only a SecureString")]
    public async Task A_plain_string_password_is_refused_and_appears_nowhere(string script, string message)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var items = await TestSessions.RunAsync(harness.Session, script + ErrorDump);
        var later = await TestSessions.RunAsync(harness.Session, "$Error[0]; $Error[0].Exception.Message");

        var everything = string.Concat(items.Concat(later).OfType<PowerShellTextItem>().Select(t => t.Text));
        Assert.DoesNotContain("Zx9!", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("TajneHaslo", everything, StringComparison.Ordinal);
        Assert.Contains(message, everything, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        Assert.Empty(harness.Host.Planned);
        NoWrites(harness);
    }

    [Fact]
    public async Task A_line_with_a_plain_string_password_is_neither_remembered_nor_echoed()
    {
        await using var harness = await PlanHarness.CreateAsync();

        foreach (var line in new[]
        {
            "New-AdmUser jnowak -AccountPassword 'Zx9!TajneHaslo'",
            "New-AdmUser jnowak -AccountPass 'Zx9!TajneHaslo'",
            "New-AdmUser jnowak -A 'Zx9!TajneHaslo'",
            "New-AdmUser jnowak 'Zx9!TajneHaslo'",
            "Set-AdmAccountPassword jan.kowalski -N 'Zx9!TajneHaslo'",
            "Set-AdmAccountPassword jan.kowalski -NewPassword 'Zx9!TajneHaslo'",
            "Set-AdmAccountPassword jan.kowalski 'Zx9!TajneHaslo'",
            "Set-AdmAccountPassword jan.kowalski -GeneratePassword 'Zx9!TajneHaslo'",
            "Set-AdmAccountPassword -Identity jan.kowalski -NewPassword $('Zx9!TajneHaslo')",
        })
        {
            Assert.False(harness.Session.ShouldRemember(line), line);
            Assert.DoesNotContain("Zx9!", harness.Session.HideSecrets(line), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("New-AdmUser jnowak -AccountPassword (Read-Host -AsSecureString 'Password')")]
    [InlineData("New-AdmUser jnowak -GeneratePassword -PasswordLength 24")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -GeneratePassword")]
    [InlineData("Set-AdmAccountPassword -GeneratePassword jan.kowalski")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -NewPassword $p -ChangePasswordAtLogon $false")]
    public async Task A_line_without_a_plain_password_is_remembered_and_echoed_as_typed(string line)
    {
        await using var harness = await PlanHarness.CreateAsync();

        Assert.True(harness.Session.ShouldRemember(line));
        Assert.Equal(line, harness.Session.HideSecrets(line));
    }

    [Theory]
    [InlineData("New-AdmUser jnowak -AccountPassword $p -GeneratePassword", "not both")]
    [InlineData("New-AdmUser jnowak -PasswordLength 20", "give -GeneratePassword")]
    [InlineData("New-AdmUser jnowak -GeneratePassword -PasswordLength 8", "12 to 256")]
    [InlineData("New-AdmUser jnowak -Enabled $true", "needs a password")]
    [InlineData("New-AdmUser jnowak -ChangePasswordAtLogon $true", "needs a password")]
    [InlineData("New-AdmUser jnowak -AccountPassword (New-Object System.Security.SecureString)", "empty password")]
    [InlineData("New-AdmUser ''", "name of the new object is empty")]
    [InlineData("New-AdmUser jnowak -Path 'Users'", "not a distinguished name")]
    [InlineData("New-AdmUser jnowak -Path 'OU=Brak,DC=contoso,DC=test'", "[TargetNotFound]")]
    [InlineData("New-AdmUser jnowak -Manager GG_IT", "cannot be a manager")]
    [InlineData("New-AdmUser jnowak -Manager nobody.here", "'nobody.here'")]
    [InlineData("New-AdmUser jnowak -SamAccountName jan.kowalski", "[DuplicateInDirectory]")]
    [InlineData("New-AdmUser 'Jan Kowalski' -SamAccountName jk2 -Path $it", "[DuplicateInDirectory]")]
    [InlineData("New-AdmUser 'Aleksandra Bardzo-Dluga-Nazwa' ", "[TooLong]")]
    [InlineData("New-AdmUser jnowak -SamAccountName 'j/nowak'", "[InvalidValue]")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ userAccountControl = 512 }", "cannot be set with -OtherAttributes")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ proxyAddresses = 'SMTP:a@contoso.test' }", "cannot be set with -OtherAttributes")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ unicodePwd = 'x' }", "holds secrets")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ sAMAccountName = 'x' }", "given twice")]
    [InlineData("New-AdmUser jnowak -Title x -OtherAttributes @{ title = 'y' }", "given twice")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ cn = 'y' }", "given twice")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ title = '' }", "leave the attribute out")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ otherTelephone = @() }", "leave the attribute out")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ otherTelephone = '1', '' }", "leave the attribute out")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ noSuchThing = 'y' }", "cannot be set with -OtherAttributes")]
    [InlineData("New-AdmUser jnowak -OtherAttributes @{ 'a b' = 'y' }", "not an attribute name")]
    public async Task A_new_user_that_cannot_be_is_refused(string script, string expected)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"$it = '{harness.Company.ItOu}'; " + SecureLine() + script);

        Assert.Contains(expected, result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task A_password_the_domain_would_refuse_is_refused()
    {
        await using var harness = await PlanHarness.CreateAsync((builder, _) =>
            builder.Session.SeedAttributes(builder.DomainDn, new Dictionary<string, object?> { ["minPwdLength"] = 20, ["pwdProperties"] = 1 }));

        var shortOne = await harness.RunAsync(SecureLine() + "New-AdmUser jnowak -AccountPassword $p");
        var generated = await harness.RunAsync("New-AdmUser jnowak -GeneratePassword -PasswordLength 16");

        Assert.Contains("[PasswordTooShortForDomain]", shortOne.Errors, StringComparison.Ordinal);
        Assert.Contains("[PasswordTooShortForDomain]", generated.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Fact]
    public async Task On_an_unencrypted_connection_no_password_is_planned()
    {
        await using var harness = await PlanHarness.CreateAsync((builder, _) => builder.Session.IsChannelEncrypted = false);

        var create = await harness.RunAsync("New-AdmUser jnowak -GeneratePassword");
        var reset = await harness.RunAsync("Set-AdmAccountPassword jan.kowalski -GeneratePassword");
        var without = await harness.RunAsync("New-AdmUser jnowak");

        Assert.Contains("[PasswordsNeedEncryptedChannel]", create.Errors, StringComparison.Ordinal);
        Assert.Contains("[PasswordsNeedEncryptedChannel]", reset.Errors, StringComparison.Ordinal);
        Assert.Equal(string.Empty, without.Errors);
        Assert.Equal(["jnowak"], harness.Names());
    }

    [Fact]
    public async Task The_rows_of_a_pipeline_add_one_user_each_and_a_refused_one_does_not_stop_the_others()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($$"""
            'Name,SamAccountName,Surname,Department,Path,Enabled
            Ola Zięba,ozieba,Zięba,IT,,
            Ewa Gwóźdź,jan.kowalski,Gwóźdź,IT,"{{harness.Company.ItOu}}",
            Piotr Lis,plis,Lis,,"{{harness.Company.SalesOu}}",' | ConvertFrom-Csv |
                Select-Object Name, SamAccountName, Surname, Department, Path | New-AdmUser -GeneratePassword
            """);

        Assert.Contains("'Ewa Gwóźdź' was not added: [DuplicateInDirectory]", result.Errors, StringComparison.Ordinal);
        Assert.Equal(["Ola Zięba", "Piotr Lis"], harness.Names());
        Assert.Equal($"CN=Ola Zięba,{harness.Builder.UsersDn}", Entry(harness, "Ola Zięba").Target.DistinguishedName);
        Assert.Equal($"CN=Piotr Lis,{harness.Company.SalesOu}", Entry(harness, "Piotr Lis").Target.DistinguishedName);
        Assert.Null(Value(Created(harness, "Piotr Lis"), Attr.Department));
        var first = Created(harness, "Ola Zięba").Account!.Password;
        var second = Created(harness, "Piotr Lis").Account!.Password;
        Assert.NotSame(first, second);
        NoWrites(harness);
    }

    [Fact]
    public async Task The_cells_of_a_CSV_file_are_read_as_values_of_the_typed_parameters()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("""
            'Name,Enabled,GeneratePassword,PasswordLength,ChangePasswordAtLogon',
                'a1,True,True,20,False', 'a2,1,1,,0', 'a3,false,FALSE,,' | ConvertFrom-Csv | New-AdmUser
            """);

        Assert.Equal(string.Empty, result.Errors);
        var first = Created(harness, "a1").Account!;
        Assert.Equal((true, false, 20), (first.Enabled, first.ChangeAtLogon, first.Password!.Length));
        var second = Created(harness, "a2").Account!;
        Assert.Equal((true, false, 16), (second.Enabled, second.ChangeAtLogon, second.Password!.Length));
        Assert.Equal(new NewAccountSettings(null, Enabled: false, ChangeAtLogon: false), Created(harness, "a3").Account);
    }

    [Theory]
    [InlineData("'Name,AccountPassword,Enabled,GeneratePassword,PasswordLength,ChangePasswordAtLogon,Path,OtherAttributes', 'e1,,,,,,,'")]
    [InlineData("'Name,Password,GeneratePassword', 'e1,,'")]
    [InlineData("'Name,Surname,GeneratePassword', 'e1,x,'")]
    public async Task An_empty_cell_of_a_typed_parameter_is_not_given(string rows)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"{rows} | ConvertFrom-Csv | New-AdmUser");

        Assert.Equal(string.Empty, result.Errors);
        Assert.Equal(new NewAccountSettings(null, Enabled: false, ChangeAtLogon: false), Created(harness, "e1").Account);
    }

    [Theory]
    [InlineData("New-AdmUser", "Enabled", "yes")]
    [InlineData("New-AdmUser", "ChangePasswordAtLogon", "tak")]
    [InlineData("New-AdmUser", "GeneratePassword", "x")]
    [InlineData("New-AdmUser", "PasswordLength", "Zx9!TajneHaslo")]
    [InlineData("New-AdmUser", "OtherAttributes", "title=x")]
    [InlineData("New-AdmGroup -GroupScope Global", "GroupCategory", "Dystrybucyjna")]
    [InlineData("New-AdmOrganizationalUnit", "ProtectedFromAccidentalDeletion", "no")]
    public async Task A_cell_that_is_no_value_of_its_parameter_is_an_error_and_the_other_rows_are_added(
        string command, string column, string value)
    {
        await using var harness = await PlanHarness.CreateAsync(Protectable);

        var result = await harness.RunAsync($"'Name,{column}', 'bad,{value}', 'good,' | ConvertFrom-Csv | {command}");

        Assert.Contains($"parameter '{column}'", result.Errors, StringComparison.Ordinal);
        Assert.DoesNotContain("Zx9!", result.Errors, StringComparison.Ordinal);
        Assert.Equal(["good"], harness.Names());
    }

    [Fact]
    public async Task A_CSV_file_sets_the_category_of_a_group_and_the_protection_of_an_OU()
    {
        await using var harness = await PlanHarness.CreateAsync(Protectable);

        var result = await harness.RunAsync("""
            'Name,GroupScope,GroupCategory', 'g1,Global,distribution', 'g2,Global,' | ConvertFrom-Csv | New-AdmGroup
            'Name,ProtectedFromAccidentalDeletion', 'Cicha,False', 'Głośna,', 'Chroniona,True' | ConvertFrom-Csv | New-AdmOrganizationalUnit
            """);

        Assert.Equal(string.Empty, result.Errors);
        Assert.Equal(["g1", "g2", "Cicha", "Głośna", "Chroniona"], harness.Names());
        Assert.False(Created(harness, "Cicha").ProtectFromDeletion);
        Assert.True(Created(harness, "Głośna").ProtectFromDeletion);
        Assert.True(Created(harness, "Chroniona").ProtectFromDeletion);
        Assert.Equal(GroupTypes.Compose(GroupScope.Global, false).ToString(CultureInfo.InvariantCulture), Value(Created(harness, "g1"), Attr.GroupType));
        Assert.Equal(GroupTypes.Compose(GroupScope.Global, true).ToString(CultureInfo.InvariantCulture), Value(Created(harness, "g2"), Attr.GroupType));
    }

    [Fact]
    public async Task Two_people_of_a_pipeline_with_the_same_name_get_a_warning_without_a_row_number()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync(
            "'Name,GivenName,Surname', 'jn1,Jan,Nowak', 'jn2,Jan,Nowak' | ConvertFrom-Csv | New-AdmUser");

        Assert.Contains("[PendingPlanSamePerson]", result.Warnings, StringComparison.Ordinal);
        Assert.DoesNotContain("[DuplicateSourceRow]", result.Warnings, StringComparison.Ordinal);
        Assert.Equal(2, harness.Changes.Count);
    }

    [Fact]
    public async Task ErrorAction_Stop_adds_nothing_of_a_command_that_creates()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("'Name', 'jnowak', 'jan.kowalski' | ConvertFrom-Csv | New-AdmUser -ErrorAction Stop");

        Assert.Contains("[DuplicateInDirectory]", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    // ------------------------------------------------------------------ groups, contacts, organizational units

    [Fact]
    public async Task A_new_group_has_its_scope_category_and_manager()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("""
            New-AdmGroup GG_Projekt Global -Description 'Projekt' -ManagedBy jan.kowalski
            New-AdmGroup -Name 'Lista IT' -GroupScope Universal -GroupCategory Distribution -SamAccountName lista.it
            """);

        Assert.Equal(string.Empty, result.Errors);
        var security = Created(harness, "GG_Projekt");
        Assert.Equal("GG_Projekt", Value(security, Attr.SamAccountName));
        Assert.Equal(GroupTypes.Compose(GroupScope.Global, true).ToString(CultureInfo.InvariantCulture), Value(security, Attr.GroupType));
        Assert.Equal(harness.Company.JanKowalski, Value(security, Attr.ManagedBy), StringComparer.OrdinalIgnoreCase);
        Assert.Null(security.Account);
        var list = Created(harness, "Lista IT");
        Assert.Equal("lista.it", Value(list, Attr.SamAccountName));
        Assert.Equal(GroupTypes.Compose(GroupScope.Universal, false).ToString(CultureInfo.InvariantCulture), Value(list, Attr.GroupType));
        Assert.Contains(("New group", string.Empty, harness.Builder.UsersDn), Rows(result));
        Assert.Contains(("Group type", string.Empty, "universal, distribution"), Rows(result));
        Assert.Contains(("Group type", string.Empty, "global, security"), Rows(result));
        NoWrites(harness);
    }

    [Fact]
    public async Task A_new_contact_goes_where_the_Users_go_and_has_no_logon_name()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("New-AdmContact 'Anna Zewnętrzna' -EmailAddress anna@contoso.test -Manager jan.kowalski@contoso.test");

        Assert.Equal(string.Empty, result.Errors);
        var contact = Created(harness, "Anna Zewnętrzna");
        Assert.Null(Value(contact, Attr.SamAccountName));
        Assert.Equal("anna@contoso.test", Value(contact, Attr.Mail));
        Assert.Equal($"CN=Anna Zewnętrzna,{harness.Builder.UsersDn}", Entry(harness, "Anna Zewnętrzna").Target.DistinguishedName);
        Assert.Contains("New contact", result.Texts("Change"));
    }

    [Fact]
    public async Task A_new_OU_is_protected_by_default_and_says_what_it_changes()
    {
        await using var harness = await PlanHarness.CreateAsync(Protectable);

        var plain = await harness.RunAsync("New-AdmOrganizationalUnit Projekty");
        var told = await harness.RunAsync(
            $"New-AdmOrganizationalUnit Kraków -Path '{harness.Company.CompanyOu}' -ProtectedFromAccidentalDeletion $false -ManagedBy jan.kowalski");

        Assert.Equal(string.Empty, plain.Errors + told.Errors);
        Assert.Equal(string.Empty, told.Warnings.Replace("[CheckedInDomainOnly]", string.Empty, StringComparison.Ordinal).Trim());
        Assert.True(Created(harness, "Projekty").ProtectFromDeletion);
        Assert.False(Created(harness, "Kraków").ProtectFromDeletion);
        Assert.Equal($"OU=Projekty,{harness.Builder.DomainDn}", Entry(harness, "Projekty").Target.DistinguishedName);
        Assert.Equal($"OU=Kraków,{harness.Company.CompanyOu}", Entry(harness, "Kraków").Target.DistinguishedName);
        Assert.Equal(["Projekty", "Kraków"], harness.Names());
        Assert.Contains(("New organizational unit", string.Empty, harness.Builder.DomainDn), Rows(plain));
        Assert.Contains(("Protection from accidental deletion", string.Empty, "on"), Rows(plain));
        Assert.Contains(("Deleting child objects", string.Empty, "denied"), Rows(plain));
        Assert.DoesNotContain("Protection from accidental deletion", told.Texts("Change"));
        NoWrites(harness);
    }

    [Fact]
    public async Task Show_AdmPlan_lists_the_entry_on_the_parent_of_a_protected_OU()
    {
        await using var harness = await PlanHarness.CreateAsync(Protectable);
        await harness.RunAsync($"New-AdmOrganizationalUnit Projekty -Path '{harness.Company.CompanyOu}'");

        var shown = await harness.RunAsync("Show-AdmPlan");

        Assert.Equal(string.Empty, shown.Errors);
        var rows = Rows(shown);
        Assert.Equal(("Deleting child objects", string.Empty, "denied"), rows[0]);
        Assert.Contains(("Protection from accidental deletion", string.Empty, "on"), rows);
        Assert.Contains(harness.Company.CompanyOu, shown.Texts("DistinguishedName"));
        NoWrites(harness);
    }

    [Fact]
    public async Task A_protected_OU_whose_parent_cannot_be_changed_is_refused_and_says_how_to_create_it()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var refused = await harness.RunAsync($"New-AdmOrganizationalUnit Chroniona -Path '{harness.Company.CompanyOu}'");
        var plain = await harness.RunAsync(
            $"New-AdmOrganizationalUnit Zwykła -Path '{harness.Company.CompanyOu}' -ProtectedFromAccidentalDeletion $false");

        Assert.Contains("[ParentSecurityNotReadable]", refused.Errors, StringComparison.Ordinal);
        Assert.Contains("-ProtectedFromAccidentalDeletion $false", refused.Errors, StringComparison.Ordinal);
        Assert.Equal(string.Empty, plain.Errors);
        Assert.Equal(["Zwykła"], harness.Names());
    }

    [Theory]
    [InlineData("New-AdmOrganizationalUnit IT -Path $employees", "[AlreadyExists]")]
    [InlineData("New-AdmOrganizationalUnit GG_IT -Path $groups", "[AlreadyExists]")]
    [InlineData("New-AdmGroup gg_it Global", "[DuplicateInDirectory]")]
    [InlineData("New-AdmOrganizationalUnit x -Path 'OU=Brak,DC=contoso,DC=test'", "[TargetNotFound]")]
    [InlineData("New-AdmGroup x Global -ManagedBy 'WAW-PC001$'", "cannot manage it")]
    [InlineData("New-AdmContact x -OtherAttributes @{ sAMAccountName = 'x' }", "cannot be set with -OtherAttributes")]
    public async Task A_new_group_contact_or_OU_that_cannot_be_is_refused(string script, string expected)
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;

        var result = await harness.RunAsync($"$employees = '{company.EmployeesOu}'; $groups = '{company.GroupsOu}'; {script}");

        Assert.Contains(expected, result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    // ------------------------------------------------------------------ the plan: duplicates, conflicts, WhatIf, Show

    [Theory]
    [InlineData("New-AdmUser jnowak; New-AdmUser jnowak", "'jnowak' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmUser jnowak; New-AdmGroup JNOWAK Global -Path $it", "'JNOWAK' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmUser jnowak; New-AdmUser Inny -SamAccountName jnowak", "'Inny' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmContact Ktoś -Path $it; New-AdmOrganizationalUnit Ktoś -Path $it", "'Ktoś' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmContact A -EmailAddress same@contoso.test; New-AdmUser u2 -EmailAddress SAME@contoso.test", "'u2' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmUser u2 -EmailAddress same@contoso.test; New-AdmUser u3 -GeneratePassword -EmailAddress same@contoso.test", "'u3' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmUser u2 -EmailAddress same@contoso.test; Set-AdmObject jan.kowalski -Replace @{ mail = 'same@contoso.test' }", "'Jan Kowalski' was not added: [PendingPlanDuplicate]")]
    [InlineData("Set-AdmObject jan.kowalski -Add @{ proxyAddresses = 'smtp:same@contoso.test' }; New-AdmUser u2 -EmailAddress same@contoso.test", "'u2' was not added: [PendingPlanDuplicate]")]
    [InlineData("New-AdmUser jnowak -Path $it; Rename-AdmObject jan.kowalski -NewName jnowak", "'Jan Kowalski' was not added: [PendingPlanDuplicate]")]
    [InlineData("Rename-AdmObject jan.kowalski -NewName jnowak; New-AdmUser jnowak -Path $it", "'jnowak' was not added: [PendingPlanDuplicate]")]
    [InlineData("Set-AdmObject jan.kowalski -Replace @{ sAMAccountName = 'jnowak' }; New-AdmUser jnowak", "'jnowak' was not added: [PendingPlanDuplicate]")]
    [InlineData("Rename-AdmObject $it -NewName Informatyka; New-AdmUser jnowak -Path $it", "'jnowak' was not added: [PendingPlanConflict]")]
    [InlineData("New-AdmUser jnowak -Path $it; Remove-AdmObject $it -Recursive", "'IT' was not added: [PendingPlanConflict]")]
    [InlineData("New-AdmUser jnowak -Manager jan.kowalski; Move-AdmObject jan.kowalski $sales", "'Jan Kowalski' was not added: [PendingPlanConflict]")]
    public async Task Duplicates_and_conflicts_of_the_plan_are_refused(string script, string expected)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"$it = '{harness.Company.ItOu}'; $sales = '{harness.Company.SalesOu}'; {script}");

        Assert.Contains(expected, result.Errors, StringComparison.Ordinal);
        Assert.Equal(1, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task WhatIf_adds_nothing_and_reads_no_password()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var items = await TestSessions.RunAsync(harness.Session,
            SecureLine() + "New-AdmUser jnowak -AccountPassword $p -WhatIf; Set-AdmAccountPassword jan.kowalski -GeneratePassword -WhatIf");

        Assert.Contains("Add to the pending plan (New-AdmUser)", TestSessions.Text(items), StringComparison.Ordinal);
        Assert.Contains("Add to the pending plan (Set-AdmAccountPassword)", TestSessions.Text(items), StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        Assert.Empty(harness.Host.Planned);
    }

    [Fact]
    public async Task Show_lists_new_objects_and_resets_without_a_password()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync(SecureLine() + "New-AdmUser jnowak -AccountPassword $p -Enabled $true; Set-AdmAccountPassword jan.kowalski -NewPassword $p");

        var items = await TestSessions.RunAsync(harness.Session, "Show-AdmPlan");

        var text = TestSessions.Text(items);
        Assert.Contains("New user", text, StringComparison.Ordinal);
        Assert.Contains("typed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Zx9!", text, StringComparison.Ordinal);
        Assert.Equal(2, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task In_a_Polish_window_the_rows_and_refusals_are_Polish()
    {
        await using var harness = await PlanHarness.CreateAsync(culture: CultureInfo.GetCultureInfo("pl-PL"));

        var rows = await harness.RunAsync("New-AdmGroup GG_Nowa Universal; Set-AdmAccountPassword jan.kowalski -GeneratePassword");
        var refused = await harness.RunAsync("New-AdmUser jnowak -AccountPassword 'x'");

        Assert.Contains(("Nowa grupa", string.Empty, harness.Builder.UsersDn), Rows(rows));
        Assert.Contains(("Typ grupy", string.Empty, "uniwersalna, zabezpieczeń"), Rows(rows));
        Assert.Contains(("Hasło", string.Empty, "generowane"), Rows(rows));
        Assert.Contains(("Zmiana hasła przy następnym logowaniu", string.Empty, "wymagana"), Rows(rows));
        Assert.Contains("przyjmuje tylko SecureString", refused.Errors, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ Set-AdmAccountPassword

    [Fact]
    public async Task A_reset_unlocks_and_asks_for_a_change_by_default()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("Set-AdmAccountPassword zaneta.szymanska -GeneratePassword -Reset");

        Assert.Equal(string.Empty, result.Errors);
        var reset = Assert.IsType<PendingPasswordResetOperation>(Assert.Single(harness.Operations(harness.Company.ZanetaSzymanska)));
        Assert.Equal((true, true), (reset.ChangeAtLogon, reset.Unlock));
        Assert.Equal(16, reset.Password.Length);
        Assert.Contains(("Password", string.Empty, "generated"), Rows(result));
        Assert.Contains(("Change password at next logon", string.Empty, "required"), Rows(result));
        Assert.Contains(("Unlock", "locked", "unlocked"), Rows(result));
        NoWrites(harness);
    }

    [Fact]
    public async Task A_typed_password_goes_to_every_user_as_its_own_copy_and_a_later_reset_replaces_it()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;

        var typed = await harness.RunAsync(SecureLine() +
            "'jan.kowalski', 'lukasz.wisniewski' | Set-AdmAccountPassword -NewPassword $p -ChangePasswordAtLogon $false -Unlock $false");

        Assert.Equal(string.Empty, typed.Errors);
        var first = Assert.IsType<PendingPasswordResetOperation>(Assert.Single(harness.Operations(company.JanKowalski)));
        var second = Assert.IsType<PendingPasswordResetOperation>(Assert.Single(harness.Operations(company.LukaszWisniewski)));
        Assert.NotSame(first.Password, second.Password);
        Assert.Equal((false, false, Secret), (first.ChangeAtLogon, first.Unlock, first.Password.Reveal()));

        await harness.RunAsync("Set-AdmAccountPassword jan.kowalski -GeneratePassword -PasswordLength 20");

        var later = Assert.IsType<PendingPasswordResetOperation>(Assert.Single(harness.Operations(company.JanKowalski)));
        Assert.Equal(20, later.Password.Length);
        Assert.Null(first.Password.Reveal());
        Assert.Equal(Secret, second.Password.Reveal());

        harness.Changes.Clear();

        Assert.Null(second.Password.Reveal());
    }

    [Theory]
    [InlineData("Set-AdmAccountPassword 'WAW-PC001$' -GeneratePassword", "is not a user")]
    [InlineData("Set-AdmAccountPassword GG_IT -GeneratePassword", "is not a user")]
    [InlineData("Set-AdmAccountPassword jan.kowalski", "Give the new password")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -NewPassword $p -GeneratePassword", "not both")]
    [InlineData("Set-AdmAccountPassword jan.kowalski -GeneratePassword -PasswordLength 300", "12 to 256")]
    [InlineData("Set-AdmAccountPassword nobody.here -GeneratePassword", "'nobody.here'")]
    public async Task A_reset_that_cannot_be_is_refused(string script, string expected)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync(SecureLine() + script);

        Assert.Contains(expected, result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Fact]
    public async Task A_delete_takes_no_password_and_a_reset_joins_other_changes()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("""
            Remove-AdmObject lukasz.wisniewski; Set-AdmAccountPassword lukasz.wisniewski -GeneratePassword
            Disable-AdmAccount jan.kowalski; Set-AdmAccountPassword jan.kowalski -GeneratePassword
            """);

        Assert.Contains("a delete cannot be combined", result.Errors, StringComparison.Ordinal);
        Assert.Equal(2, harness.Operations(harness.Company.JanKowalski).Count);
        Assert.IsType<DeleteOperation>(Assert.Single(harness.Operations(harness.Company.LukaszWisniewski)));
    }

    [Fact]
    public async Task Completion_offers_the_new_commands_and_containers_for_Path()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var command = await harness.Session.CompleteAsync("New-AdmOr", 9, Ct);
        const string line = "New-AdmUser x -Path DC=";
        var path = await harness.Session.CompleteAsync(line, line.Length, Ct);

        Assert.Contains(command.Matches, m => m.Text == "New-AdmOrganizationalUnit");
        Assert.Contains(path.Matches, m => m.ListText == "DC=contoso,DC=test");
    }
}

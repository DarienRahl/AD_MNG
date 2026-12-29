using AdMng.Core.Model;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// What the card window opens with (design note docs/dev/phase3-card-assignment.md D1, D3): the users and inetOrgPersons of
/// the selection in the order the list shows them, and how many selected objects of other kinds were left out.
/// </summary>
public sealed class CardAssignmentRequestTests
{
    private const string Jan = "CN=Jan Kowalski,OU=Pracownicy,DC=contoso,DC=test";
    private const string Anna = "CN=Anna Nowak,OU=Pracownicy,DC=contoso,DC=test";
    private const string Lukasz = "CN=Łukasz Żółć,OU=Pracownicy,DC=contoso,DC=test";

    [Fact]
    public void From_KeepsUsersAndInetOrgPersonsInListOrder_AndCountsTheOthers()
    {
        var request = CardAssignmentRequest.From(
        [
            (Anna, ObjectKind.User),
            ("CN=GG_Księgowość,OU=Grupy,DC=contoso,DC=test", ObjectKind.Group),
            (Lukasz, ObjectKind.InetOrgPerson),
            ("CN=Ewa Wiśniewska (kontakt),OU=Kontakty,DC=contoso,DC=test", ObjectKind.Contact),
            ("CN=PC-0042,OU=Komputery,DC=contoso,DC=test", ObjectKind.Computer),
            (Jan, ObjectKind.User),
        ]);

        Assert.Equal([Anna, Lukasz, Jan], request.DistinguishedNames);
        Assert.Equal(3, request.LeftOut);
        Assert.True(request.HasPeople);
    }

    [Fact]
    public void From_ADnSelectedTwice_IsOnePerson()
    {
        var request = CardAssignmentRequest.From([(Jan, ObjectKind.User), (Jan.ToUpperInvariant(), ObjectKind.User), (Anna, ObjectKind.User)]);

        Assert.Equal([Jan, Anna], request.DistinguishedNames);
        Assert.Equal(0, request.LeftOut);
    }

    [Fact]
    public void ASelectionWithoutUsers_HasNoPeople()
    {
        var request = CardAssignmentRequest.From([("CN=GG_Księgowość,OU=Grupy,DC=contoso,DC=test", ObjectKind.Group)]);

        Assert.Empty(request.DistinguishedNames);
        Assert.Equal(1, request.LeftOut);
        Assert.False(request.HasPeople);
    }

    [Theory]
    [InlineData(ObjectKind.User, true)]
    [InlineData(ObjectKind.InetOrgPerson, true)]
    [InlineData(ObjectKind.Contact, false)]
    [InlineData(ObjectKind.Computer, false)]
    [InlineData(ObjectKind.Group, false)]
    [InlineData(ObjectKind.Unknown, false)]
    public void IsCardKind_UsersAndInetOrgPersonsOnly(ObjectKind kind, bool expected) =>
        Assert.Equal(expected, CardAssignmentRequest.IsCardKind(kind));

    [Fact]
    public void ToString_NamesCountsOnly()
    {
        var request = new CardAssignmentRequest([Jan, Anna]) { LeftOut = 1 };

        Assert.Equal("CardAssignmentRequest { People = 2, LeftOut = 1, Reissue = False }", request.ToString());
        Assert.Equal("CardAssignmentRequest { People = 1, LeftOut = 0, Reissue = True }", new CardAssignmentRequest([Jan]) { Reissue = true }.ToString());
        Assert.DoesNotContain("Kowalski", request.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CardServices_HoldTheFeedback()
    {
        var feedback = new RecordingScanFeedback();

        var services = new CardServices(feedback);
        services.Feedback.Play(ScanTone.Attention);

        Assert.Same(feedback, services.Feedback);
        Assert.Equal([ScanTone.Attention], feedback.Tones);
        Assert.Throws<ArgumentNullException>(() => new CardServices(null!));
        SilentScanFeedback.Instance.Play(ScanTone.Rejected);
    }
}

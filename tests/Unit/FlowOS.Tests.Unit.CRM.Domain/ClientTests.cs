using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

public sealed class ClientTests
{
    private static readonly TenantId Tenant = TenantId.New();

    // --- Create ---

    [Fact]
    public void Create_ValidInput_RaisesClientCreatedEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", " Ana.Doe@example.com ", gdprConsentGiven: true);

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal(client.Id, evt.ClientId);
        Assert.Equal("ana.doe@example.com", evt.Email);
        Assert.Equal("Ana", evt.FirstName);
        Assert.Equal("Doe", evt.LastName);
    }

    [Fact]
    public void Create_NormalizesEmailToLowercase()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ANA@EXAMPLE.COM", gdprConsentGiven: true);

        Assert.Equal("ana@example.com", client.Email);
    }

    [Fact]
    public void Create_TrimsWhitespace()
    {
        var client = Client.Create(Tenant, "  Ana  ", "  Doe  ", "ana@example.com", "  +380501234567  ", gdprConsentGiven: true);

        Assert.Equal("Ana", client.FirstName);
        Assert.Equal("Doe", client.LastName);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void Create_LastNameOptional_AcceptsBlankLastName()
    {
        var client = Client.Create(Tenant, "Ana", "  ", phone: "+380501234567", gdprConsentGiven: true, lastNameOptional: true);

        Assert.Equal("Ana", client.FirstName);
        Assert.Equal(string.Empty, client.LastName);
    }

    [Fact]
    public void Create_LastNameOptional_StillRequiresFirstName()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, " ", "Doe", gdprConsentGiven: true, lastNameOptional: true));
        Assert.Equal("crm.client_name_required", ex.Message);
    }

    [Theory]
    [InlineData("", "Doe")]
    [InlineData("   ", "Doe")]
    [InlineData("Ana", "")]
    [InlineData("Ana", "   ")]
    public void Create_MissingName_Throws(string first, string last)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, first, last, "ana@example.com", gdprConsentGiven: true));
        Assert.Equal("crm.client_name_required", ex.Message);
    }

    // INV-CRM-003 (#6123, DEC-137): unlike UpdateProfile/CreateLinked, Create() does not require
    // email-or-phone — a blank email with no phone either is a valid, contact-less record.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_BlankEmailNoPhone_DoesNotThrow(string? email)
    {
        var client = Client.Create(Tenant, "Ana", "Doe", email, gdprConsentGiven: true);

        Assert.Null(client.Email);
        Assert.Null(client.Phone);
    }

    [Fact]
    public void Create_PhoneOnly_Succeeds()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", email: null, phone: "+380501234567", gdprConsentGiven: true);

        Assert.Null(client.Email);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void Create_NeitherEmailNorPhone_ProducesNamedContactlessClient()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", email: null, phone: null, gdprConsentGiven: true);

        Assert.Equal("Ana", client.FirstName);
        Assert.Equal("Doe", client.LastName);
        Assert.Null(client.Email);
        Assert.Null(client.Phone);

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Null(evt.Email);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("missing@")]
    [InlineData("Display Name <ana@example.com>")]
    public void Create_InvalidEmail_Throws(string email)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, "Ana", "Doe", email, gdprConsentGiven: true));
        Assert.Equal("crm.client_email_invalid", ex.Message);
    }

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("12345")]
    public void Create_InvalidPhone_Throws(string phone)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, "Ana", "Doe", "ana@example.com", phone, gdprConsentGiven: true));
        Assert.Equal("crm.client_phone_invalid", ex.Message);
    }

    [Fact]
    public void Create_DefaultStatus_IsActive()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        Assert.Equal(ClientStatus.Active, client.Status);
    }

    // --- Inactivate ---

    [Fact]
    public void Inactivate_ActiveClient_SetsInactiveAndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.Inactivate();

        Assert.Equal(ClientStatus.Inactive, client.Status);
        Assert.Single(client.DomainEvents.OfType<ClientInactivated>());
    }

    [Fact]
    public void Inactivate_AlreadyInactive_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Inactivate();

        client.Inactivate();

        Assert.Single(client.DomainEvents.OfType<ClientInactivated>());
    }

    [Fact]
    public void Inactivate_BlockedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(() => client.Inactivate());
        Assert.Equal("crm.client_blocked", ex.Message);
    }

    // --- Reactivate ---

    [Fact]
    public void Reactivate_InactiveClient_SetsActiveAndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Inactivate();

        client.Reactivate();

        Assert.Equal(ClientStatus.Active, client.Status);
        Assert.Single(client.DomainEvents.OfType<ClientReactivated>());
    }

    [Fact]
    public void Reactivate_AlreadyActive_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.Reactivate();

        Assert.Empty(client.DomainEvents.OfType<ClientReactivated>());
    }

    [Fact]
    public void Reactivate_BlockedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(() => client.Reactivate());
        Assert.Equal("crm.client_blocked", ex.Message);
        Assert.Equal(ClientStatus.Blocked, client.Status);
    }

    [Fact]
    public void Block_ActiveClient_SetsBlockedAndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.Block();

        Assert.Equal(ClientStatus.Blocked, client.Status);
        Assert.Single(client.DomainEvents.OfType<ClientBlocked>());
    }

    [Fact]
    public void Block_AlreadyBlocked_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        client.Block();

        Assert.Single(client.DomainEvents.OfType<ClientBlocked>());
    }

    [Fact]
    public void Unblock_BlockedClient_SetsActiveAndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        client.Unblock();

        Assert.Equal(ClientStatus.Active, client.Status);
        Assert.Single(client.DomainEvents.OfType<ClientUnblocked>());
    }

    [Fact]
    public void Unblock_NotBlocked_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Inactivate();

        client.Unblock();

        Assert.Equal(ClientStatus.Inactive, client.Status);
        Assert.Empty(client.DomainEvents.OfType<ClientUnblocked>());
    }

    [Fact]
    public void Reactivate_AfterUnblock_Works()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();
        client.Unblock();

        client.Inactivate();
        client.Reactivate();

        Assert.Equal(ClientStatus.Active, client.Status);
    }

    [Fact]
    public void Inactivate_AfterReactivate_RaisesASecondInactivation()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Inactivate();
        client.Reactivate();

        client.Inactivate();

        Assert.Equal(ClientStatus.Inactive, client.Status);
        Assert.Equal(2, client.DomainEvents.OfType<ClientInactivated>().Count());
    }

    // --- GDPR ---

    [Fact]
    public void Create_WithoutConsent_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: false));
        Assert.Equal("crm.gdpr_consent_required", ex.Message);
    }

    [Fact]
    public void Create_WithConsent_SetsConsentFields()
    {
        var before = DateTimeOffset.UtcNow;
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        Assert.True(client.GdprConsentGiven);
        Assert.NotNull(client.GdprConsentAt);
        Assert.True(client.GdprConsentAt >= before);
    }

    [Fact]
    public void Erase_AnonymisesPii_AndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", "+380501234567", gdprConsentGiven: true);

        client.Erase(DateTimeOffset.UtcNow);

        Assert.True(client.IsErased);
        Assert.Equal("[erased]", client.FirstName);
        Assert.Equal("[erased]", client.LastName);
        Assert.Equal($"erased+{client.Id.Value:N}@flowos.invalid", client.Email);
        Assert.Null(client.Phone);
        Assert.Single(client.DomainEvents.OfType<ClientDataErased>());
    }

    // #7481 — Erase clears the link, so the event must carry the actor it had: it is the only way a reader outside CRM finds its own rows.
    [Fact]
    public void Erase_CarriesTheActorTheClientWasLinkedTo_AndNoneForAnUnlinkedClient()
    {
        var actor = PlatformActorId.New();
        var linked = Client.CreateLinked(Tenant, actor, "student@example.com");
        var unlinked = Client.Create(Tenant, "Ana", "Doe", "ana2@example.com", gdprConsentGiven: true);

        linked.Erase(new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));
        unlinked.Erase(new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));

        Assert.Null(linked.LinkedActorId);
        Assert.Equal(actor, linked.DomainEvents.OfType<ClientDataErased>().Single().LinkedActorId);
        Assert.Null(unlinked.DomainEvents.OfType<ClientDataErased>().Single().LinkedActorId);
    }

    [Fact]
    public void Erase_GivesTwoClientsOfOneTenantDistinctEmails()
    {
        var first = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var second = Client.Create(Tenant, "Bob", "Roe", "bob@example.com", gdprConsentGiven: true);

        first.Erase(new DateTimeOffset(2026, 10, 26, 12, 0, 0, TimeSpan.Zero));
        second.Erase(new DateTimeOffset(2026, 10, 26, 12, 0, 0, TimeSpan.Zero));

        Assert.NotEqual(first.Email, second.Email);
    }

    [Fact]
    public void Erase_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        client.Erase(DateTimeOffset.UtcNow);

        Assert.Single(client.DomainEvents.OfType<ClientDataErased>());
    }

    // --- Tenant isolation ---

    [Fact]
    public void Create_TenantId_PropagatesIntoEvent()
    {
        var tenant = TenantId.New();
        var client = Client.Create(tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(tenant, evt.TenantId);
        Assert.Equal(tenant, client.TenantId);
    }

    [Fact]
    public void UpdateProfile_ChangesContactDetails()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.UpdateProfile("Olena", "Koval", "Olena@Example.COM", "+380501234567");

        Assert.Equal("Olena", client.FirstName);
        Assert.Equal("Koval", client.LastName);
        Assert.Equal("olena@example.com", client.Email);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void UpdateProfile_ErasedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            client.UpdateProfile("Olena", "Koval", "olena@example.com", null));
        Assert.Equal("crm.client_erased", ex.Message);
    }

    // --- CanonicalizePhone (#5795) ---

    [Fact]
    public void CanonicalizePhone_SetsTheGivenValue()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", "+380501234567", gdprConsentGiven: true);

        client.CanonicalizePhone("+380639559640");

        Assert.Equal("+380639559640", client.Phone);
    }

    [Fact]
    public void CanonicalizePhone_ErasedClient_IsNoOp()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", "+380501234567", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        client.CanonicalizePhone("+380639559640");

        Assert.Null(client.Phone);
    }

    [Fact]
    public void CanonicalizePhone_ClientWithNoPhone_IsNoOp()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.CanonicalizePhone("+380639559640");

        Assert.Null(client.Phone);
    }

    // --- CreateLinked (DEC-032) ---

    [Fact]
    public void CreateLinked_ValidInput_SetsLinkedActorIdAndRaisesEvent()
    {
        var actor = PlatformActorId.New();
        var client = Client.CreateLinked(Tenant, actor, "student@example.com");

        Assert.Equal(actor, client.LinkedActorId);
        Assert.Equal("student@example.com", client.Email);
        Assert.Equal("student", client.FirstName);
        Assert.True(client.GdprConsentGiven);
        Assert.NotNull(client.GdprConsentAt);
        Assert.Single(client.DomainEvents.OfType<ClientCreated>());
    }

    [Fact]
    public void CreateLinked_InvalidEmail_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.CreateLinked(Tenant, PlatformActorId.New(), "not-an-email"));
        Assert.Equal("crm.client_email_invalid", ex.Message);
    }

    // DEC-133 (#5894) — a phone-keyed account books without an email; before this, every such booking on
    // prod failed here because the caller handed the phone over as the email.
    [Fact]
    public void CreateLinked_NoEmailButAPhone_CreatesAClientReachableByPhone()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), email: null, "Олена Коваль", "+380501234567");

        Assert.Null(client.Email);
        Assert.Equal("+380501234567", client.Phone);
        Assert.Equal("Олена", client.FirstName);
        Assert.Null(Assert.Single(client.DomainEvents.OfType<ClientCreated>()).Email);
    }

    [Fact]
    public void CreateLinked_NoEmailNoNameButAPhone_IsNamedByThePhone()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), email: "  ", phone: "+380501234567");

        Assert.Null(client.Email);
        Assert.Equal("+380501234567", client.FirstName);
    }

    // DEC-432 (#12166) — a Telegram-keyed account has neither an e-mail nor a phone; its account reaches it, so it still gets a card.
    [Fact]
    public void CreateLinked_NeitherEmailNorPhone_ButANamedAccount_CreatesTheCard()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), email: null, "Олена Коваль");

        Assert.Null(client.Email);
        Assert.Null(client.Phone);
        Assert.Equal("Олена", client.FirstName);
        Assert.Equal("Коваль", client.LastName);
    }

    [Fact]
    public void CreateLinked_NoNameNoEmailNoPhone_IsRefusedForTheName()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.CreateLinked(Tenant, PlatformActorId.New(), email: null));
        Assert.Equal("crm.client_name_required", ex.Message);
    }

    // The exact prod shape: the phone number passed AS the email is still refused — the fix is at the
    // caller (which no longer does that), not a laxer email check.
    [Fact]
    public void CreateLinked_PhoneNumberPassedAsTheEmail_IsStillRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.CreateLinked(Tenant, PlatformActorId.New(), "+380501234567", phone: "+380501234567"));
        Assert.Equal("crm.client_email_invalid", ex.Message);
    }

    [Fact]
    public void UpdateProfile_ClientWithOnlyAPhone_CanBeRenamedWithoutInventingAnEmail()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), email: null, phone: "+380501234567");

        client.UpdateProfile("Olena", "Koval", email: "", phone: "+380501234567");

        Assert.Equal("Olena", client.FirstName);
        Assert.Null(client.Email);
    }

    // DEC-133 still holds for a card with no account: removing both would leave the space no way to reach the person.
    [Fact]
    public void UpdateProfile_OfAClientWithNoAccount_RemovingBothEmailAndPhone_Throws()
    {
        var client = Client.Create(Tenant, "Olena", "Koval", "student@example.com", phone: null, gdprConsentGiven: true);

        var ex = Assert.Throws<InvalidOperationException>(
            () => client.UpdateProfile("Olena", "Koval", email: null, phone: null));
        Assert.Equal("crm.client_email_required", ex.Message);
    }

    // DEC-432 — a linked client is reached through its account, so the space can correct its name without inventing a contact.
    [Fact]
    public void UpdateProfile_OfALinkedClient_WithNeitherEmailNorPhone_IsAccepted()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), email: null, "Олена");

        client.UpdateProfile("Olena", "Koval", email: null, phone: null);

        Assert.Equal("Koval", client.LastName);
        Assert.Null(client.Email);
    }

    // #5017 — a display name on file must win over the email-derived fallback, not just be accepted.
    [Fact]
    public void CreateLinked_WithDisplayName_SplitsFirstAndLastName()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com", "Марина Коваль");

        Assert.Equal("Марина", client.FirstName);
        Assert.Equal("Коваль", client.LastName);
    }

    [Fact]
    public void CreateLinked_WithSingleWordDisplayName_LeavesLastNameEmpty()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com", "Марина");

        Assert.Equal("Марина", client.FirstName);
        Assert.Equal(string.Empty, client.LastName);
    }

    [Fact]
    public void CreateLinked_NoDisplayName_FallsBackToEmailLocalPart()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com");

        Assert.Equal("student", client.FirstName);
        Assert.Equal(string.Empty, client.LastName);
    }

    [Fact]
    public void CreateLinked_WithPhone_SetsNormalizedPhone()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com", phone: "+380501234567");

        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void CreateLinked_NoPhone_LeavesPhoneNull()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com");

        Assert.Null(client.Phone);
    }

    // --- CreateAnonymousVisitor (DEC-057/#6365) ---

    [Fact]
    public void CreateAnonymousVisitor_WithNoLabel_DefaultsToGuestTag()
    {
        var client = Client.CreateAnonymousVisitor(Tenant);

        Assert.Equal("Гість", client.FirstName);
        Assert.Equal(string.Empty, client.LastName);
    }

    [Fact]
    public void CreateAnonymousVisitor_WithLabel_TrimsAndUsesIt()
    {
        var client = Client.CreateAnonymousVisitor(Tenant, "  Гість 1  ");

        Assert.Equal("Гість 1", client.FirstName);
    }

    [Fact]
    public void CreateAnonymousVisitor_StoresNoContactAndNoConsent()
    {
        var client = Client.CreateAnonymousVisitor(Tenant, "Гість 1");

        Assert.Null(client.Email);
        Assert.Null(client.Phone);
        Assert.Null(client.LinkedActorId);
        Assert.False(client.GdprConsentGiven);
        Assert.Null(client.GdprConsentAt);
    }

    [Fact]
    public void CreateAnonymousVisitor_RaisesClientCreatedEvent()
    {
        var client = Client.CreateAnonymousVisitor(Tenant, "Гість 1");

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal(client.Id, evt.ClientId);
        Assert.Equal("Гість 1", evt.FirstName);
    }

    // --- Link (DEC-032) ---

    [Fact]
    public void Link_UnlinkedClient_SetsLinkedActorId()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var actor = PlatformActorId.New();

        client.Link(actor);

        Assert.Equal(actor, client.LinkedActorId);
    }

    [Fact]
    public void Link_SameActor_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var actor = PlatformActorId.New();
        client.Link(actor);

        client.Link(actor);

        Assert.Equal(actor, client.LinkedActorId);
    }

    [Fact]
    public void Link_DifferentActor_WhenAlreadyLinked_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Link(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => client.Link(PlatformActorId.New()));
        Assert.Equal("crm.client_already_linked_to_different_actor", ex.Message);
    }

    [Fact]
    public void Link_ErasedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => client.Link(PlatformActorId.New()));
        Assert.Equal("crm.client_erased", ex.Message);
    }

    // #8596, INV-CRM-004 — a NEW link to a blocked client is refused in the aggregate, not only at invite time.
    [Fact]
    public void Link_BlockedUnlinkedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(() => client.Link(PlatformActorId.New()));

        Assert.Equal("crm.client_blocked", ex.Message);
        Assert.Null(client.LinkedActorId);
    }

    [Fact]
    public void Link_BlockedClientAlreadyLinkedToSameActor_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var actor = PlatformActorId.New();
        client.Link(actor);
        client.Block();

        client.Link(actor, "+380501234567");

        Assert.Equal(actor, client.LinkedActorId);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void Link_BlockedClientLinkedToAnotherActor_KeepsTheAntiCaptureKey()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Link(PlatformActorId.New());
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(() => client.Link(PlatformActorId.New()));

        Assert.Equal("crm.client_already_linked_to_different_actor", ex.Message);
    }

    [Fact]
    public void Link_UnblockedClient_LinksAgain()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();
        client.Unblock();
        var actor = PlatformActorId.New();

        client.Link(actor);

        Assert.Equal(actor, client.LinkedActorId);
    }

    // --- EnsureCanBeInvitedAsStudent (#8596): the invite eligibility rules live in the aggregate ---

    [Fact]
    public void EnsureCanBeInvitedAsStudent_ActiveUnlinkedClient_DoesNotThrow()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.EnsureCanBeInvitedAsStudent();
    }

    [Fact]
    public void EnsureCanBeInvitedAsStudent_ErasedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));

        var ex = Assert.Throws<InvalidOperationException>(client.EnsureCanBeInvitedAsStudent);

        Assert.Equal("crm.client_erased", ex.Message);
    }

    [Fact]
    public void EnsureCanBeInvitedAsStudent_BlockedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(client.EnsureCanBeInvitedAsStudent);

        Assert.Equal("crm.client_blocked", ex.Message);
    }

    [Fact]
    public void EnsureCanBeInvitedAsStudent_LinkedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Link(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(client.EnsureCanBeInvitedAsStudent);

        Assert.Equal("crm.client_already_linked", ex.Message);
    }

    // #5503 — a self-registered client links to an account that already has a confirmed phone,
    // while the CRM record itself (studio never typed one in) has none. A test that sets
    // Client.Phone directly passes today and proves nothing about this case.
    [Fact]
    public void Link_ClientWithNoPhone_BackfillsFromActor()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.Link(PlatformActorId.New(), "+380501234567");

        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void Link_ClientWithOwnPhone_DoesNotOverwriteIt()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", "+380501111111", gdprConsentGiven: true);

        client.Link(PlatformActorId.New(), "+380502222222");

        Assert.Equal("+380501111111", client.Phone);
    }

    [Fact]
    public void Link_NoActorPhone_LeavesClientPhoneNull()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.Link(PlatformActorId.New());

        Assert.Null(client.Phone);
    }

    // #5608 — a client linked before #5503's copy-on-link fix (or before the actor's phone was
    // confirmed) stays phone-less forever unless something re-invokes Link on the existing link.
    // BackfillClientPhoneCommand does exactly that lazily from the card read path — this asserts the
    // domain method it relies on actually backfills on a SECOND Link call to the same actor, not only
    // on the first.
    [Fact]
    public void Link_AlreadyLinkedClientWithNoPhone_BackfillsOnRelinkToSameActor()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var actor = PlatformActorId.New();
        client.Link(actor);

        client.Link(actor, "+380501234567");

        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void Erase_ClearsLinkedActorId()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com");

        client.Erase(DateTimeOffset.UtcNow);

        Assert.Null(client.LinkedActorId);
    }

    [Fact]
    public void Erase_ClearsPrivateNote()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.SetNote("Prefers morning classes.");

        client.Erase(new DateTimeOffset(2026, 10, 26, 12, 0, 0, TimeSpan.Zero));

        Assert.Null(client.PrivateNote);
    }

    // --- SetNote ---

    [Fact]
    public void SetNote_ValidText_StoresNote()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.SetNote("Prefers morning classes.");

        Assert.Equal("Prefers morning classes.", client.PrivateNote);
    }

    [Fact]
    public void SetNote_TrimsWhitespace()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.SetNote("  some note  ");

        Assert.Equal("some note", client.PrivateNote);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetNote_NullOrBlank_ClearsNote(string? note)
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.SetNote("initial");

        client.SetNote(note);

        Assert.Null(client.PrivateNote);
    }

    [Fact]
    public void SetNote_OnErasedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => client.SetNote("note"));
        Assert.Equal("crm.client_erased", ex.Message);
    }

    [Fact]
    public void Client_IsTenantOwned()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        var owned = Assert.IsAssignableFrom<ITenantOwned>(client);
        Assert.Equal(Tenant, owned.TenantId);
    }

    // #2542 — A CLIENT NOW HAS A BEGINNING.
    //
    // FlowOS is a platform about earned relationships and could not say when a single one started. Every
    // sibling aggregate carries its moment; the person the whole trust economy is about carried none —
    // which is why the CRM roster had no axis to project onto (#2540) and why «new student» had to be
    // inferred from other modules' events instead of read off the person.
    [Fact]
    public void Create_StampsWhenTheRelationshipBegan()
    {
        var before = DateTimeOffset.UtcNow;

        var client = Client.Create(TenantId.New(), "Ніна", "Дорош", "nina@example.com", gdprConsentGiven: true);

        Assert.InRange(client.RelationshipStartedAt, before, DateTimeOffset.UtcNow);
    }

    // The other way in — a platform actor's own booking creates the client (DEC-032). It is still the
    // start of a relationship, and was just as timeless before.
    [Fact]
    public void CreateLinked_StampsWhenTheRelationshipBegan()
    {
        var before = DateTimeOffset.UtcNow;

        var client = Client.CreateLinked(TenantId.New(), new PlatformActorId(Guid.NewGuid()), "nina@example.com");

        Assert.InRange(client.RelationshipStartedAt, before, DateTimeOffset.UtcNow);
    }

    // The start is a FACT ABOUT THE PAST — editing the person's profile does not restart their history
    // with the studio.
    [Fact]
    public void UpdateProfile_DoesNotMoveTheBeginning()
    {
        var client = Client.Create(TenantId.New(), "Ніна", "Дорош", "nina@example.com", gdprConsentGiven: true);
        var started = client.RelationshipStartedAt;

        client.UpdateProfile("Ніна", "Коваль", "nina.koval@example.com", null);

        Assert.Equal(started, client.RelationshipStartedAt);
    }
}

using System.Data;
using System.Text.Json;
using Dapper;
using Lodge.Application.Abstractions.App;
using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Notifications;
using Lodge.Contracts.Users.Export;
using Lodge.Domain.Bookings;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;
using Microsoft.Extensions.Options;

namespace Lodge.Application.Users.Export;

/// <summary>
/// Reads the export in one round trip (read-only, Dapper). Other people appear only by first name (or "Deleted
/// user"), and reviews about the user are included once they are published.
/// </summary>
internal sealed class ExportPersonalDataQueryHandler(
    IDbConnectionFactory factory,
    IUserIdentifierProvider userIdentifierProvider,
    INotificationPreferencesProvider preferencesProvider,
    IDateTimeProvider dateTimeProvider,
    IOptions<AppOptions> appOptions) : IQueryHandler<ExportPersonalDataQuery, DataExportResponse>
{
    private const string StayKind = "stay";
    private const string GuestKind = "guest";
    private const string ExperienceKind = "experience";

    private static readonly string Sql =
        $"""
        SELECT u.id AS Id, u.email AS Email, u.first_name AS FirstName, u.last_name AS LastName, u.bio AS Bio,
               u.role AS Role, u.created_on_utc AS CreatedOnUtc, u.email_verified_on_utc AS EmailVerifiedOnUtc,
               COALESCE(u.password_hash, '') <> '' AS HasPassword,
               u.two_factor_enabled_on_utc IS NOT NULL AS TwoFactorEnabled,
               u.is_superhost AS IsSuperhost, u.image_id AS ImageId
        FROM users u
        WHERE u.id = @UserId AND u.deleted = FALSE;

        SELECT el.provider AS Provider, el.created_on_utc AS CreatedOnUtc
        FROM external_logins el
        WHERE el.user_id = @UserId
        ORDER BY el.created_on_utc;

        SELECT s.id AS Id, s.user_agent AS UserAgent, s.ip_address AS IpAddress, s.created_on_utc AS CreatedOnUtc,
               s.last_used_on_utc AS LastUsedOnUtc, s.expires_on_utc AS ExpiresOnUtc, s.revoked_on_utc AS RevokedOnUtc
        FROM user_sessions s
        WHERE s.user_id = @UserId
        ORDER BY s.created_on_utc DESC;

        SELECT b.id AS Id, b.apartment_id AS ApartmentId, a.name AS ListingName,
               b.duration_start AS StartDate, b.duration_end AS EndDate, b.guest_count AS GuestCount,
               b.status AS Status, b.total_price_amount AS TotalPrice, b.total_price_currency AS Currency,
               b.cancellation_policy AS CancellationPolicy, b.message_to_host AS MessageToHost,
               b.created_on_utc AS CreatedOnUtc, b.cancelled_on_utc AS CancelledOnUtc,
               b.completed_on_utc AS CompletedOnUtc, b.amount_paid AS AmountPaid, b.paid_on_utc AS PaidOnUtc,
               b.payment_intent_id AS PaymentReference, b.refund_amount AS RefundAmount,
               b.refund_status AS RefundStatus, b.refunded_on_utc AS RefundedOnUtc
        FROM bookings b
        INNER JOIN apartments a ON a.id = b.apartment_id
        WHERE b.user_id = @UserId
        ORDER BY b.duration_start DESC, b.id;

        SELECT eb.id AS Id, eb.experience_id AS ExperienceId, e.title AS ExperienceTitle,
               eb.session_starts_at_utc AS SessionStartsAtUtc, eb.guest_count AS GuestCount, eb.status AS Status,
               eb.total_price AS TotalPrice, eb.currency AS Currency, eb.created_on_utc AS CreatedOnUtc,
               eb.cancelled_on_utc AS CancelledOnUtc, eb.completed_on_utc AS CompletedOnUtc,
               eb.amount_paid AS AmountPaid, eb.paid_on_utc AS PaidOnUtc, eb.payment_intent_id AS PaymentReference,
               eb.refund_amount AS RefundAmount, eb.refund_status AS RefundStatus, eb.refunded_on_utc AS RefundedOnUtc
        FROM experience_bookings eb
        INNER JOIN experiences e ON e.id = eb.experience_id
        WHERE eb.guest_id = @UserId
        ORDER BY eb.session_starts_at_utc DESC, eb.id;

        SELECT * FROM (
            SELECT r.id AS Id, '{StayKind}' AS Kind, a.name AS Subject, @MyName AS AuthorName, r.rating AS Rating,
                   r.comment AS Comment, r.is_published AS IsPublished, r.created_on_utc AS CreatedOnUtc,
                   r.host_reply AS HostReply
            FROM reviews r
            INNER JOIN apartments a ON a.id = r.apartment_id
            WHERE r.user_id = @UserId
            UNION ALL
            SELECT g.id, '{GuestKind}', {DisplayName("gu")}, @MyName, g.rating, g.comment, g.is_published,
                   g.created_on_utc, NULL
            FROM guest_reviews g
            INNER JOIN users gu ON gu.id = g.guest_id
            WHERE g.host_id = @UserId
            UNION ALL
            SELECT er.id, '{ExperienceKind}', e.title, @MyName, er.rating, er.comment, TRUE, er.created_on_utc, NULL
            FROM experience_reviews er
            INNER JOIN experiences e ON e.id = er.experience_id
            WHERE er.guest_id = @UserId
        ) written
        ORDER BY CreatedOnUtc DESC, Id;

        SELECT * FROM (
            SELECT g.id AS Id, '{GuestKind}' AS Kind, @MyName AS Subject, {DisplayName("h")} AS AuthorName,
                   g.rating AS Rating, g.comment AS Comment, g.is_published AS IsPublished,
                   g.created_on_utc AS CreatedOnUtc, NULL AS HostReply
            FROM guest_reviews g
            INNER JOIN users h ON h.id = g.host_id
            WHERE g.guest_id = @UserId AND g.is_published
            UNION ALL
            SELECT r.id, '{StayKind}', a.name, {DisplayName("ru")}, r.rating, r.comment, r.is_published,
                   r.created_on_utc, r.host_reply
            FROM reviews r
            INNER JOIN apartments a ON a.id = r.apartment_id
            INNER JOIN users ru ON ru.id = r.user_id
            WHERE a.owner_id = @UserId AND r.is_published
            UNION ALL
            SELECT er.id, '{ExperienceKind}', e.title, {DisplayName("eu")}, er.rating, er.comment, TRUE,
                   er.created_on_utc, NULL
            FROM experience_reviews er
            INNER JOIN experiences e ON e.id = er.experience_id
            INNER JOIN users eu ON eu.id = er.guest_id
            WHERE e.host_id = @UserId
        ) received
        ORDER BY CreatedOnUtc DESC, Id;

        SELECT w.id AS Id, w.name AS Name, w.created_on_utc AS CreatedOnUtc
        FROM wishlists w
        WHERE w.user_id = @UserId
        ORDER BY w.created_on_utc, w.id;

        SELECT wi.wishlist_id AS WishlistId, wi.apartment_id AS ApartmentId, a.name AS ListingName,
               wi.added_on_utc AS AddedOnUtc
        FROM wishlist_items wi
        INNER JOIN wishlists w ON w.id = wi.wishlist_id
        INNER JOIN apartments a ON a.id = wi.apartment_id
        WHERE w.user_id = @UserId
        ORDER BY wi.added_on_utc;

        SELECT c.id AS Id, c.apartment_id AS ApartmentId, a.name AS ListingName,
               CASE WHEN c.guest_id = @UserId THEN '{GuestKind}' ELSE 'host' END AS Role,
               {DisplayName("o")} AS OtherParticipantName, c.created_on_utc AS CreatedOnUtc
        FROM conversations c
        INNER JOIN apartments a ON a.id = c.apartment_id
        INNER JOIN users o ON o.id = CASE WHEN c.guest_id = @UserId THEN c.host_id ELSE c.guest_id END
        WHERE c.guest_id = @UserId OR c.host_id = @UserId
        ORDER BY c.created_on_utc, c.id;

        SELECT m.id AS Id, m.conversation_id AS ConversationId, m.sender_id = @UserId AS SentByMe, m.type AS Type,
               m.body AS Body, m.system_event AS SystemEvent, m.sent_on_utc AS SentOnUtc
        FROM messages m
        INNER JOIN conversations c ON c.id = m.conversation_id
        WHERE c.guest_id = @UserId OR c.host_id = @UserId
        ORDER BY m.sent_on_utc, m.id;

        SELECT n.id AS Id, n.type AS Type, n.data::text AS Data, n.link AS Link, n.created_on_utc AS CreatedOnUtc,
               n.read_on_utc AS ReadOnUtc
        FROM notifications n
        WHERE n.user_id = @UserId
        ORDER BY n.created_on_utc DESC, n.id;

        SELECT a.id AS Id, a.name AS Name, a.address_city AS City, a.address_country AS Country,
               a.price_amount AS Price, a.price_currency AS Currency, a.is_listed AS IsListed, a.deleted AS Deleted,
               a.created_on_utc AS CreatedOnUtc
        FROM apartments a
        WHERE a.owner_id = @UserId
        ORDER BY a.created_on_utc, a.id;

        SELECT e.id AS Id, e.title AS Title, e.city AS City, e.country AS Country,
               e.price_per_guest AS PricePerGuest, e.currency AS Currency, e.is_listed AS IsListed,
               e.deleted AS Deleted, e.created_on_utc AS CreatedOnUtc
        FROM experiences e
        WHERE e.host_id = @UserId
        ORDER BY e.created_on_utc, e.id;

        SELECT p.id AS Id, p.booking_id AS BookingId, p.experience_booking_id AS ExperienceBookingId,
               p.amount_amount AS Amount, p.amount_currency AS Currency, p.status AS Status,
               p.scheduled_for AS ScheduledFor, p.paid_on_utc AS PaidOnUtc, p.created_on_utc AS CreatedOnUtc
        FROM payouts p
        WHERE p.host_id = @UserId
        ORDER BY p.scheduled_for DESC, p.id;

        SELECT pa.status AS Status, pa.payouts_enabled AS PayoutsEnabled, pa.created_on_utc AS CreatedOnUtc
        FROM payout_accounts pa
        WHERE pa.user_id = @UserId;
        """;

    public async Task<Result<DataExportResponse>> Handle(
        ExportPersonalDataQuery request,
        CancellationToken cancellationToken)
    {
        Guid userId = userIdentifierProvider.UserId;

        using IDbConnection connection = await factory.GetOpenConnectionAsync(cancellationToken);

        string? myName = await connection.QueryFirstOrDefaultAsync<string>(
            "SELECT first_name || ' ' || last_name FROM users WHERE id = @UserId AND deleted = FALSE",
            new { UserId = userId });

        if (myName is null)
        {
            return Result.Failure<DataExportResponse>(UserErrors.NotFound(userId));
        }

        using SqlMapper.GridReader grid = await connection.QueryMultipleAsync(Sql, new { UserId = userId, MyName = myName });

        ProfileRow profile = await grid.ReadSingleAsync<ProfileRow>();
        List<DataExportExternalLogin> externalLogins = [.. (await grid.ReadAsync<ExternalLoginRow>())
            .Select(row => new DataExportExternalLogin(row.Provider, row.CreatedOnUtc))];
        List<DataExportSession> sessions = [.. (await grid.ReadAsync<SessionRow>()).Select(row => row.ToExport())];
        List<StayRow> stays = [.. await grid.ReadAsync<StayRow>()];
        List<ExperienceBookingRow> experienceBookings = [.. await grid.ReadAsync<ExperienceBookingRow>()];
        List<DataExportReview> reviewsWritten = [.. (await grid.ReadAsync<ReviewRow>()).Select(row => row.ToExport())];
        List<DataExportReview> reviewsReceived = [.. (await grid.ReadAsync<ReviewRow>()).Select(row => row.ToExport())];
        List<WishlistRow> wishlists = [.. await grid.ReadAsync<WishlistRow>()];
        List<WishlistItemRow> wishlistItems = [.. await grid.ReadAsync<WishlistItemRow>()];
        List<ConversationRow> conversations = [.. await grid.ReadAsync<ConversationRow>()];
        List<MessageRow> messages = [.. await grid.ReadAsync<MessageRow>()];
        List<DataExportNotification> notifications = [.. (await grid.ReadAsync<NotificationRow>()).Select(row => row.ToExport())];
        List<DataExportListing> listings = [.. (await grid.ReadAsync<ListingRow>()).Select(row => row.ToExport())];
        List<DataExportExperience> experiences = [.. (await grid.ReadAsync<ExperienceRow>()).Select(row => row.ToExport())];
        List<DataExportPayout> payouts = [.. (await grid.ReadAsync<PayoutRow>()).Select(row => row.ToExport())];
        PayoutAccountRow? payoutAccount = await grid.ReadFirstOrDefaultAsync<PayoutAccountRow>();

        ILookup<Guid, WishlistItemRow> itemsByWishlist = wishlistItems.ToLookup(item => item.WishlistId);
        ILookup<Guid, MessageRow> messagesByConversation = messages.ToLookup(message => message.ConversationId);

        return new DataExportResponse(
            dateTimeProvider.UtcNow,
            profile.ToExport(appOptions.Value, externalLogins),
            sessions,
            [.. stays.Select(row => row.ToExport())],
            [.. experienceBookings.Select(row => row.ToExport())],
            [
                .. stays.Where(row => row.AmountPaid is not null).Select(row => row.ToPayment(StayKind)),
                .. experienceBookings.Where(row => row.AmountPaid is not null).Select(row => row.ToPayment(ExperienceKind)),
            ],
            reviewsWritten,
            reviewsReceived,
            [.. wishlists.Select(wishlist => new DataExportWishlist(
                wishlist.Id,
                wishlist.Name,
                wishlist.CreatedOnUtc,
                [.. itemsByWishlist[wishlist.Id].Select(item => new DataExportWishlistItem(
                    item.ApartmentId,
                    item.ListingName,
                    item.AddedOnUtc))]))],
            [.. conversations.Select(conversation => new DataExportConversation(
                conversation.Id,
                conversation.ApartmentId,
                conversation.ListingName,
                conversation.Role,
                conversation.OtherParticipantName,
                conversation.CreatedOnUtc,
                [.. messagesByConversation[conversation.Id].Select(message => message.ToExport())]))],
            notifications,
            NotificationPreferencesMapper.ToDto(await preferencesProvider.GetAsync(userId, cancellationToken)),
            listings,
            experiences,
            payouts,
            payoutAccount is null
                ? null
                : new DataExportPayoutAccount(payoutAccount.Status, payoutAccount.PayoutsEnabled, payoutAccount.CreatedOnUtc));
    }

    // Other people are shown by first name only; deleted users as "Deleted user".
    private static string DisplayName(string alias) =>
        $"CASE WHEN {alias}.deleted THEN '{User.DeletedDisplayName}' ELSE {alias}.first_name END";

    private sealed class ProfileRow
    {
        public Guid Id { get; init; }

        public string Email { get; init; } = string.Empty;

        public string FirstName { get; init; } = string.Empty;

        public string LastName { get; init; } = string.Empty;

        public string? Bio { get; init; }

        public string Role { get; init; } = string.Empty;

        public DateTime CreatedOnUtc { get; init; }

        public DateTime? EmailVerifiedOnUtc { get; init; }

        public bool HasPassword { get; init; }

        public bool TwoFactorEnabled { get; init; }

        public bool IsSuperhost { get; init; }

        public Guid? ImageId { get; init; }

        public DataExportProfile ToExport(AppOptions options, List<DataExportExternalLogin> externalLogins) => new(
            Id,
            Email,
            FirstName,
            LastName,
            Bio,
            Role,
            CreatedOnUtc,
            EmailVerifiedOnUtc,
            HasPassword,
            TwoFactorEnabled,
            IsSuperhost,
            ImageId is Guid imageId ? options.FileUrl(imageId) : null,
            externalLogins);
    }

    private sealed class ExternalLoginRow
    {
        public string Provider { get; init; } = string.Empty;

        public DateTime CreatedOnUtc { get; init; }
    }

    private sealed class SessionRow
    {
        public Guid Id { get; init; }

        public string? UserAgent { get; init; }

        public string? IpAddress { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public DateTime LastUsedOnUtc { get; init; }

        public DateTime ExpiresOnUtc { get; init; }

        public DateTime? RevokedOnUtc { get; init; }

        public DataExportSession ToExport() =>
            new(Id, UserAgent, IpAddress, CreatedOnUtc, LastUsedOnUtc, ExpiresOnUtc, RevokedOnUtc);
    }

    private sealed class StayRow
    {
        public Guid Id { get; init; }

        public Guid ApartmentId { get; init; }

        public string ListingName { get; init; } = string.Empty;

        public DateTime StartDate { get; init; }

        public DateTime EndDate { get; init; }

        public int GuestCount { get; init; }

        public int Status { get; init; }

        public decimal TotalPrice { get; init; }

        public string Currency { get; init; } = string.Empty;

        public string CancellationPolicy { get; init; } = string.Empty;

        public string? MessageToHost { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public DateTime? CancelledOnUtc { get; init; }

        public DateTime? CompletedOnUtc { get; init; }

        public decimal? AmountPaid { get; init; }

        public DateTime? PaidOnUtc { get; init; }

        public string? PaymentReference { get; init; }

        public decimal? RefundAmount { get; init; }

        public string RefundStatus { get; init; } = string.Empty;

        public DateTime? RefundedOnUtc { get; init; }

        public DataExportStay ToExport() => new(
            Id,
            ApartmentId,
            ListingName,
            DateOnly.FromDateTime(StartDate),
            DateOnly.FromDateTime(EndDate),
            GuestCount,
            Enum.IsDefined((BookingStatus)Status) ? ((BookingStatus)Status).ToString() : Status.ToString(System.Globalization.CultureInfo.InvariantCulture),
            TotalPrice,
            Currency,
            CancellationPolicy,
            MessageToHost,
            CreatedOnUtc,
            CancelledOnUtc,
            CompletedOnUtc);

        public DataExportPayment ToPayment(string kind) => new(
            kind,
            Id,
            AmountPaid ?? 0,
            Currency,
            PaidOnUtc,
            PaymentReference,
            RefundAmount,
            RefundStatus,
            RefundedOnUtc);
    }

    private sealed class ExperienceBookingRow
    {
        public Guid Id { get; init; }

        public Guid ExperienceId { get; init; }

        public string ExperienceTitle { get; init; } = string.Empty;

        public DateTime SessionStartsAtUtc { get; init; }

        public int GuestCount { get; init; }

        public string Status { get; init; } = string.Empty;

        public decimal TotalPrice { get; init; }

        public string Currency { get; init; } = string.Empty;

        public DateTime CreatedOnUtc { get; init; }

        public DateTime? CancelledOnUtc { get; init; }

        public DateTime? CompletedOnUtc { get; init; }

        public decimal? AmountPaid { get; init; }

        public DateTime? PaidOnUtc { get; init; }

        public string? PaymentReference { get; init; }

        public decimal? RefundAmount { get; init; }

        public string RefundStatus { get; init; } = string.Empty;

        public DateTime? RefundedOnUtc { get; init; }

        public DataExportExperienceBooking ToExport() => new(
            Id,
            ExperienceId,
            ExperienceTitle,
            SessionStartsAtUtc,
            GuestCount,
            Status,
            TotalPrice,
            Currency,
            CreatedOnUtc,
            CancelledOnUtc,
            CompletedOnUtc);

        public DataExportPayment ToPayment(string kind) => new(
            kind,
            Id,
            AmountPaid ?? 0,
            Currency,
            PaidOnUtc,
            PaymentReference,
            RefundAmount,
            RefundStatus,
            RefundedOnUtc);
    }

    private sealed class ReviewRow
    {
        public Guid Id { get; init; }

        public string Kind { get; init; } = string.Empty;

        public string Subject { get; init; } = string.Empty;

        public string AuthorName { get; init; } = string.Empty;

        public int Rating { get; init; }

        public string Comment { get; init; } = string.Empty;

        public bool IsPublished { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public string? HostReply { get; init; }

        public DataExportReview ToExport() =>
            new(Id, Kind, Subject, AuthorName, Rating, Comment, IsPublished, CreatedOnUtc, HostReply);
    }

    private sealed class WishlistRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public DateTime CreatedOnUtc { get; init; }
    }

    private sealed class WishlistItemRow
    {
        public Guid WishlistId { get; init; }

        public Guid ApartmentId { get; init; }

        public string ListingName { get; init; } = string.Empty;

        public DateTime AddedOnUtc { get; init; }
    }

    private sealed class ConversationRow
    {
        public Guid Id { get; init; }

        public Guid ApartmentId { get; init; }

        public string ListingName { get; init; } = string.Empty;

        public string Role { get; init; } = string.Empty;

        public string OtherParticipantName { get; init; } = string.Empty;

        public DateTime CreatedOnUtc { get; init; }
    }

    private sealed class MessageRow
    {
        public Guid Id { get; init; }

        public Guid ConversationId { get; init; }

        public bool SentByMe { get; init; }

        public string Type { get; init; } = string.Empty;

        public string Body { get; init; } = string.Empty;

        public string? SystemEvent { get; init; }

        public DateTime SentOnUtc { get; init; }

        public DataExportMessage ToExport() => new(Id, SentByMe, Type, Body, SystemEvent, SentOnUtc);
    }

    private sealed class NotificationRow
    {
        public Guid Id { get; init; }

        public string Type { get; init; } = string.Empty;

        public string Data { get; init; } = "{}";

        public string Link { get; init; } = string.Empty;

        public DateTime CreatedOnUtc { get; init; }

        public DateTime? ReadOnUtc { get; init; }

        public DataExportNotification ToExport()
        {
            using var document = JsonDocument.Parse(Data);

            return new DataExportNotification(Id, Type, document.RootElement.Clone(), Link, CreatedOnUtc, ReadOnUtc);
        }
    }

    private sealed class ListingRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public string City { get; init; } = string.Empty;

        public string Country { get; init; } = string.Empty;

        public decimal Price { get; init; }

        public string Currency { get; init; } = string.Empty;

        public bool IsListed { get; init; }

        public bool Deleted { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public DataExportListing ToExport() =>
            new(Id, Name, City, Country, Price, Currency, IsListed, Deleted, CreatedOnUtc);
    }

    private sealed class ExperienceRow
    {
        public Guid Id { get; init; }

        public string Title { get; init; } = string.Empty;

        public string City { get; init; } = string.Empty;

        public string Country { get; init; } = string.Empty;

        public decimal PricePerGuest { get; init; }

        public string Currency { get; init; } = string.Empty;

        public bool IsListed { get; init; }

        public bool Deleted { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public DataExportExperience ToExport() =>
            new(Id, Title, City, Country, PricePerGuest, Currency, IsListed, Deleted, CreatedOnUtc);
    }

    private sealed class PayoutRow
    {
        public Guid Id { get; init; }

        public Guid? BookingId { get; init; }

        public Guid? ExperienceBookingId { get; init; }

        public decimal Amount { get; init; }

        public string Currency { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public DateTime ScheduledFor { get; init; }

        public DateTime? PaidOnUtc { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public DataExportPayout ToExport() => new(
            Id,
            BookingId,
            ExperienceBookingId,
            Amount,
            Currency,
            Status,
            DateOnly.FromDateTime(ScheduledFor),
            PaidOnUtc,
            CreatedOnUtc);
    }

    private sealed class PayoutAccountRow
    {
        public string Status { get; init; } = string.Empty;

        public bool PayoutsEnabled { get; init; }

        public DateTime CreatedOnUtc { get; init; }
    }
}

namespace FlowOS.BuildingBlocks.Application.Errors;

/// <summary>
/// Canonical dot-namespaced domain error codes raised by InvalidOperationException.
/// </summary>
public static class DomainErrorCodes
{
    public static class Tenant
    {
        public const string Suspended = "tenant.suspended";
        public const string ContextRequired = "tenant.context_required";
    }

    public static class Schedule
    {
        public const string SlotInvalidTimeRange = "schedule.slot_invalid_time_range";
        public const string CapacityInvalid = "schedule.capacity_invalid";
        public const string ClassCancelled = "schedule.class_cancelled";
        public const string SlotNotFound = "schedule.slot_not_found";
    }

    public static class Booking
    {
        public const string ClassIsFull = "booking.class_is_full";
        public const string DuplicateActiveBooking = "booking.duplicate_active_booking";
        public const string InvalidTransition = "booking.invalid_transition";
        public const string CancellationWindowExpired = "booking.cancellation_window_expired";
        public const string NotFound = "booking.not_found";
    }

    public static class Crm
    {
        public const string ClientNameRequired = "crm.client_name_required";
        public const string ClientEmailRequired = "crm.client_email_required";
        public const string ClientBlocked = "crm.client_blocked";
        public const string ClientNotFound = "crm.client_not_found";
    }

    public static class Attendance
    {
        public const string InvalidStateTransition = "attendance.invalid_state_transition";
    }

    public static class Notification
    {
        public const string ChannelNotConfigured = "notification.channel_not_configured";
        public const string DuplicateRequest = "notification.duplicate_request";
    }

    public static class Shop
    {
        public const string ProductPriceInvalid = "shop.product_price_invalid";
        public const string ProductStockInvalid = "shop.product_stock_invalid";
        public const string ProductUnavailable = "shop.product_unavailable";
        public const string ProductOutOfStock = "shop.product_out_of_stock";
        public const string ProductNotFound = "shop.product_not_found";
        public const string OrderEmpty = "shop.order_empty";
        public const string OrderNotFound = "shop.order_not_found";
        public const string OrderNotCancellable = "shop.order_not_cancellable";
        public const string OrderQtyInvalid = "shop.order_qty_invalid";
    }

    public static class Payment
    {
        public const string AmountInvalid = "payment.amount_invalid";
        public const string InvalidSignature = "payment.invalid_signature";
        public const string OrderIdExists = "payment.order_id_exists";
        public const string NotFound = "payment.not_found";
        public const string InvalidTransition = "payment.invalid_transition";
        public const string RefundRequiresCompleted = "payment.refund_requires_completed";
    }

    public static class Membership
    {
        public const string VisitsInvalid = "membership.visits_invalid";
        public const string InvalidValidityPeriod = "membership.invalid_validity_period";
        public const string VisitsExhausted = "membership.visits_exhausted";
        public const string Expired = "membership.expired";
        public const string Inactive = "membership.inactive";
        public const string AlreadyExpired = "membership.already_expired";
        public const string NotFound = "membership.not_found";
    }
}

using GoCardless;
using GoCardless.Exceptions;
using GoCardless.Resources;
using GoCardless.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

public class GoCardlessOptions
{
    /// <summary>"Sandbox" or "Live".</summary>
    public string Environment { get; set; } = "Sandbox";
    /// <summary>API access token. Keep it in user-secrets (or the server's secret store), never in appsettings.</summary>
    public string AccessToken { get; set; } = "";
    /// <summary>The secret of the webhook endpoint set up in the GoCardless dashboard. Also a secret.</summary>
    public string WebhookSecret { get; set; } = "";
}

/// <summary>
/// One-off online payments for invoices through GoCardless Instant Bank Pay: a billing request with a payment request, paid
/// on GoCardless's hosted pages. Nothing is marked paid when the member comes back; the invoice is only paid when a webhook
/// says the money was collected (payments "confirmed").
/// </summary>
public class GoCardlessService(IOptions<GoCardlessOptions> options, IHttpClientFactory http, ClubDbContext db, ILogger<GoCardlessService> log)
{
    private readonly GoCardlessOptions o = options.Value;
    private GoCardlessClient? client;

    // Stored in the GoCardless metadata so a payment can be traced back to our row and invoice.
    private const string RowKey = "club_payment_id";
    private const string InvoiceKey = "invoice_id";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.AccessToken) && !string.IsNullOrWhiteSpace(o.WebhookSecret);
    public string WebhookSecret => o.WebhookSecret;

    private GoCardlessClient Client => client ??= GoCardlessClient.Create(o.AccessToken,
        string.Equals(o.Environment, "Live", StringComparison.OrdinalIgnoreCase) ? GoCardlessClient.Environment.LIVE : GoCardlessClient.Environment.SANDBOX,
        http.CreateClient("GoCardless"));

    /// <summary>GoCardless refused the request (an API error) or could not be reached (network failure or timeout).</summary>
    public static bool IsGoCardlessFailure(Exception ex) => ex is ApiException or HttpRequestException or TaskCanceledException;

    /// <summary>
    /// Starts paying the invoice's balance and returns the GoCardless page to send the member to. The caller checks the
    /// invoice can be paid and that nothing is already in flight. Throws an exception matching <see cref="IsGoCardlessFailure"/>
    /// if GoCardless refuses or cannot be reached.
    /// </summary>
    public async Task<string> StartAsync(Invoice invoice, string baseUrl)
    {
        // Earlier attempts the member walked away from: cancel them so they cannot be completed later and pay twice.
        var stale = await db.GoCardlessPayments
            .Where(p => p.InvoiceId == invoice.InvoiceId && p.Status == GoCardlessPaymentStatus.Started).ToListAsync();
        foreach (var s in stale)
        {
            if (s.BillingRequestId is not null)
            {
                try { await Client.BillingRequests.CancelAsync(s.BillingRequestId); }
                catch (Exception ex) when (IsGoCardlessFailure(ex)) { log.LogWarning(ex, "Could not cancel stale billing request {BillingRequestId}", s.BillingRequestId); }
            }
            s.Status = GoCardlessPaymentStatus.Cancelled;
            s.UpdatedAt = DateTime.UtcNow;
        }

        var pence = (int)Math.Round(invoice.Balance * 100, MidpointRounding.AwayFromZero);
        var row = new GoCardlessPayment
        {
            InvoiceId = invoice.InvoiceId, Amount = pence / 100m, Status = GoCardlessPaymentStatus.Started,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.GoCardlessPayments.Add(row);
        await db.SaveChangesAsync();   // need the row ID for the metadata and idempotency key

        try
        {
            var metadata = new Dictionary<string, string>
            {
                [RowKey] = row.GoCardlessPaymentId.ToString(),
                [InvoiceKey] = invoice.InvoiceId.ToString()
            };
            var request = (await Client.BillingRequests.CreateAsync(new BillingRequestCreateRequest
            {
                PaymentRequest = new BillingRequestCreateRequest.BillingRequestPaymentRequest
                {
                    Amount = pence,
                    Currency = "GBP",
                    Description = $"Combs Sailing Club invoice {invoice.InvoiceId}",
                    Metadata = metadata
                },
                Metadata = metadata,
                IdempotencyKey = $"club-invoice-{invoice.InvoiceId}-{row.GoCardlessPaymentId}"
            })).BillingRequest;
            row.BillingRequestId = request.Id;

            var flow = (await Client.BillingRequestFlows.CreateAsync(new BillingRequestFlowCreateRequest
            {
                Links = new BillingRequestFlowCreateRequest.BillingRequestFlowLinks { BillingRequest = request.Id },
                // The query string sits before the # so the SPA's hash routing is untouched; the invoices view reads it.
                RedirectUri = $"{baseUrl}/?paid={invoice.InvoiceId}#/me/invoices",
                ExitUri = $"{baseUrl}/#/me/invoices",
                PrefilledCustomer = new BillingRequestFlowCreateRequest.BillingRequestFlowPrefilledCustomer
                {
                    GivenName = invoice.Member.FirstName,
                    FamilyName = invoice.Member.LastName,
                    Email = invoice.Member.Email
                }
            })).BillingRequestFlow;

            row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            log.LogInformation("Started GoCardless payment {RowId} ({BillingRequestId}) for invoice {InvoiceId}, £{Amount}",
                row.GoCardlessPaymentId, request.Id, invoice.InvoiceId, row.Amount);
            return flow.AuthorisationUrl;
        }
        catch (Exception ex) when (IsGoCardlessFailure(ex))
        {
            // Do not leave a Started row behind: it would block paying until InvoiceRules.OnlineStartWindow had passed.
            row.Status = GoCardlessPaymentStatus.Cancelled;
            row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            throw;
        }
    }

    /// <summary>
    /// Refunds part (or all) of a collected GoCardless payment: a key's deposit. Returns the refund ID ("RF..."). GoCardless
    /// only allows it when refunds are switched on for the account and the club's GoCardless balance covers it. Throws an
    /// exception matching <see cref="IsGoCardlessFailure"/> if GoCardless refuses or cannot be reached; nothing is saved here.
    /// </summary>
    public async Task<string> RefundAsync(string paymentId, decimal amount, KeyRequest key)
    {
        var payment = (await Client.Payments.GetAsync(paymentId)).Payment;
        var pence = (int)Math.Round(amount * 100, MidpointRounding.AwayFromZero);
        var already = payment.AmountRefunded ?? 0;
        if ((payment.Amount ?? 0) - already < pence)
            throw new InvalidOperationException($"Only £{((payment.Amount ?? 0) - already) / 100m:0.00} of GoCardless payment {paymentId} is left to refund.");

        key.RefundAttempts++;   // a new attempt after a failed refund must not reuse the old idempotency key
        var refund = (await Client.Refunds.CreateAsync(new RefundCreateRequest
        {
            Amount = pence,
            TotalAmountConfirmation = already + pence,   // GoCardless checks this against its own total, so a refund is never doubled
            Links = new RefundCreateRequest.RefundLinks { Payment = paymentId },
            Metadata = new Dictionary<string, string> { [KeyRefundKey] = key.KeyRequestId.ToString() },
            IdempotencyKey = $"club-key-refund-{key.KeyRequestId}-{key.RefundAttempts}"
        })).Refund;
        log.LogInformation("GoCardless refund {RefundId} of £{Amount} on payment {PaymentId} for key {KeyRequestId}",
            refund.Id, amount, paymentId, key.KeyRequestId);
        return refund.Id;
    }

    private const string KeyRefundKey = "key_request_id";

    /// <summary>
    /// Applies one webhook event, at most once. Throws if it cannot be applied, so the webhook answers 500 and GoCardless retries.
    /// </summary>
    public async Task HandleAsync(Event e)
    {
        if (await db.ProcessedWebhookEvents.AnyAsync(x => x.EventId == e.Id)) return;

        switch (e.ResourceType)
        {
            case EventResourceType.BillingRequests: await OnBillingRequestAsync(e); break;
            case EventResourceType.Payments: await OnPaymentAsync(e); break;
            case EventResourceType.Refunds: await OnRefundAsync(e); break;
        }

        db.ProcessedWebhookEvents.Add(new ProcessedWebhookEvent
        {
            EventId = e.Id, ResourceType = e.ResourceType?.ToString() ?? "", Action = e.Action ?? "", ProcessedAt = DateTime.UtcNow
        });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            // The same event delivered twice at once: the other delivery won (the unique keys on the event and on
            // Payment.ExternalId stop a double record). Anything else is a real failure.
            db.ChangeTracker.Clear();
            if (!await db.ProcessedWebhookEvents.AnyAsync(x => x.EventId == e.Id)) throw;
        }
    }

    private async Task OnBillingRequestAsync(Event e)
    {
        var billingRequestId = e.Links.BillingRequest;
        // Without an ID the lookup would match an attempt whose billing request was never created (BillingRequestId IS NULL).
        if (string.IsNullOrEmpty(billingRequestId)) { log.LogInformation("Ignoring {Action} billing request event {EventId} with no ID", e.Action, e.Id); return; }
        var row = await db.GoCardlessPayments.FirstOrDefaultAsync(p => p.BillingRequestId == billingRequestId);
        if (row is null) { log.LogInformation("Ignoring {Action} for unknown billing request {Id}", e.Action, billingRequestId); return; }

        switch (e.Action)
        {
            case "fulfilled":
                // The member approved it and a payment now exists. Trust this even over a local Cancelled.
                row.PaymentId ??= e.Links.PaymentRequestPayment;
                if (row.Status is GoCardlessPaymentStatus.Started or GoCardlessPaymentStatus.Cancelled)
                    row.Status = GoCardlessPaymentStatus.Submitted;
                break;
            case "cancelled":
            case "failed":
                if (row.Status == GoCardlessPaymentStatus.Started) row.Status = GoCardlessPaymentStatus.Cancelled;
                break;
            default:
                return;
        }
        row.UpdatedAt = DateTime.UtcNow;
    }

    private async Task OnPaymentAsync(Event e)
    {
        var paymentId = e.Links.Payment;
        // Without an ID the lookup below would match any attempt that has no payment yet (PaymentId IS NULL).
        if (string.IsNullOrEmpty(paymentId)) { log.LogInformation("Ignoring {Action} payment event {EventId} with no payment ID", e.Action, e.Id); return; }
        var row = await db.GoCardlessPayments.FirstOrDefaultAsync(p => p.PaymentId == paymentId);
        if (row is null)
        {
            // A payment event arrived before (or without) the billing request's "fulfilled": find our row from the payment's metadata.
            GoCardless.Resources.Payment payment;
            try { payment = (await Client.Payments.GetAsync(paymentId)).Payment; }
            catch (ApiException ex) when (ex.Code == 404)
            {
                // GoCardless does not know it: a dashboard "Send test webhook" (made-up IDs) or another account's payment.
                // Answering 500 would make GoCardless retry it for days, so it is ignored instead. Other errors (network,
                // GoCardless down) still throw, so the event is retried.
                log.LogInformation("Ignoring {Action} for payment {PaymentId}: GoCardless does not know it", e.Action, paymentId);
                return;
            }
            if (payment.Metadata is not null && payment.Metadata.TryGetValue(RowKey, out var s) && int.TryParse(s, out var rowId))
                row = await db.GoCardlessPayments.FirstOrDefaultAsync(p => p.GoCardlessPaymentId == rowId);
            if (row is null) { log.LogInformation("Ignoring {Action} for payment {PaymentId}, not one of ours", e.Action, paymentId); return; }
            row.PaymentId ??= paymentId;
        }

        switch (e.Action)
        {
            case "confirmed":
            case "paid_out":
                await RecordAsync(row, paymentId);
                break;
            case "failed":
            case "cancelled":
            case "customer_approval_denied":
                if (row.Status == GoCardlessPaymentStatus.Collected) await ReverseAsync(row, paymentId, e.Action);
                else row.Status = e.Action == "failed" ? GoCardlessPaymentStatus.Failed : GoCardlessPaymentStatus.Cancelled;
                break;
            case "charged_back":
                await ReverseAsync(row, paymentId, e.Action);
                row.Status = GoCardlessPaymentStatus.ChargedBack;
                break;
            default:
                return;   // created, submitted, etc.: nothing to do
        }
        row.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// A key deposit refund that did not reach the member (failed, cancelled, bounced, or the money came back): the key goes
    /// back to Returned, so the deposit can be refunded again or by hand. Other refund events need nothing.
    /// </summary>
    private async Task OnRefundAsync(Event e)
    {
        if (e.Action is not ("failed" or "cancelled" or "bounced" or "funds_returned")) return;
        var refundId = e.Links.Refund;
        if (string.IsNullOrEmpty(refundId)) return;
        var key = await db.KeyRequests.FirstOrDefaultAsync(k => k.GoCardlessRefundId == refundId);
        if (key is null) { log.LogInformation("Ignoring {Action} for refund {RefundId}, not a key deposit", e.Action, refundId); return; }
        if (key.Status != KeyStatus.Refunded) return;

        key.Status = KeyStatus.Returned;
        key.RefundedOn = null; key.RefundMethod = null; key.RefundReference = null; key.GoCardlessRefundId = null;
        key.Notes = $"GoCardless refund {refundId} {(e.Action ?? "").Replace('_', ' ')} on {DateTime.Today:d MMM yyyy}. Refund the deposit again, or by hand.";
        log.LogWarning("GoCardless refund {RefundId} for key {KeyRequestId} {Action}; the deposit is owed again", refundId, key.KeyRequestId, e.Action);
    }

    private Task<Invoice> LoadInvoiceAsync(int id) =>
        db.Invoices.Include(x => x.Lines).Include(x => x.Payments).FirstAsync(x => x.InvoiceId == id);

    private async Task RecordAsync(GoCardlessPayment row, string paymentId)
    {
        row.Status = GoCardlessPaymentStatus.Collected;
        var invoice = await LoadInvoiceAsync(row.InvoiceId);
        if (invoice.Payments.Any(p => p.ExternalId == paymentId)) return;   // already recorded (e.g. confirmed, then paid_out)

        // The money has arrived, so it is always recorded. Should not happen, because the invoice is locked while a payment
        // is in flight, but say so if it would leave the invoice overpaid or is on a void invoice.
        if (invoice.Status == InvoiceStatus.Void || row.Amount > invoice.Balance)
            log.LogWarning("GoCardless payment {PaymentId} of £{Amount} on invoice {InvoiceId} ({Status}, balance £{Balance}) needs the treasurer to check it",
                paymentId, row.Amount, invoice.InvoiceId, invoice.Status, invoice.Balance);

        invoice.Payments.Add(new SailingClub.Domain.Payment
        {
            PaidOn = DateOnly.FromDateTime(DateTime.Today), Amount = row.Amount, Method = PaymentMethod.GoCardless,
            Reference = paymentId, ExternalId = paymentId
        });
        InvoiceRules.Refresh(invoice);
        await InvoiceRules.ActivateIfPaidAsync(db, invoice);
        log.LogInformation("GoCardless payment {PaymentId} of £{Amount} recorded on invoice {InvoiceId}", paymentId, row.Amount, invoice.InvoiceId);
    }

    /// <summary>The money came back out (a chargeback or a late failure): remove the payment and put the invoice back to owing.</summary>
    private async Task ReverseAsync(GoCardlessPayment row, string paymentId, string why)
    {
        row.Status = GoCardlessPaymentStatus.Failed;
        var invoice = await LoadInvoiceAsync(row.InvoiceId);
        var payment = invoice.Payments.FirstOrDefault(p => p.ExternalId == paymentId);
        if (payment is null) return;

        invoice.Payments.Remove(payment);
        db.Payments.Remove(payment);
        InvoiceRules.Refresh(invoice);
        await InvoiceRules.DeactivateIfUnpaidAsync(db, invoice);
        log.LogWarning("GoCardless payment {PaymentId} of £{Amount} on invoice {InvoiceId} was reversed ({Why}); the invoice is {Status} again",
            paymentId, payment.Amount, invoice.InvoiceId, why, invoice.Status);
    }
}
